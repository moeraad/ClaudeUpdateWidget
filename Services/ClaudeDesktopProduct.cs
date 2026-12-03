using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Windows.Management.Deployment;

namespace ClaudeUpdateWidget.Services;

/// <summary>MSIX-packaged Claude Desktop.</summary>
public sealed class ClaudeDesktopProduct(HttpClient http, Settings settings) : Product(http, settings)
{
    private const string FamilyName = "Claude_pzs8sxrjxfjjc";

    private static readonly string Arch =
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    private Uri? _packageUrl;

    /// <summary>Package that failed to install without elevation, waiting for the user's click.</summary>
    private (Version Version, string File)? _needsAdmin;

    public override string Name => "Claude Desktop";

    protected override bool IsStaged(Version target) => Settings.StagedDesktopVersion == target.ToString();

    protected override Task<Version?> GetInstalledAsync(CancellationToken ct) => Task.Run<Version?>(() =>
    {
        var package = new PackageManager().FindPackagesForUser("", FamilyName).FirstOrDefault();
        if (package is null) return null;
        var v = package.Id.Version;
        return new Version(v.Major, v.Minor, v.Build);
    }, ct);

    protected override async Task<Version> GetLatestAsync(CancellationToken ct)
    {
        // The endpoint rejects HEAD, so GET it and read the redirect without following it.
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        using var response = await client.GetAsync(
            $"https://api.anthropic.com/api/desktop/win32/{Arch}/msix/latest/redirect",
            HttpCompletionOption.ResponseHeadersRead, ct);

        var location = response.Headers.Location;
        var match = location is null ? null : Regex.Match(location.AbsolutePath, @"/(\d+\.\d+\.\d+)/[^/]+\.msix$");
        if (location is not { Scheme: "https", Host: "downloads.claude.ai" } || match is not { Success: true })
            throw new InvalidOperationException($"Unexpected response from the update server ({(int)response.StatusCode}).");

        _packageUrl = location;
        return Version.Parse(match.Groups[1].Value);
    }

    protected override async Task UpdateAsync(Version target, CancellationToken ct)
    {
        if (_needsAdmin is { } pending && pending.Version == target && File.Exists(pending.File))
        {
            // Never raise a UAC prompt on our own: elevate only after a button click.
            if (_adminApproved) { await InstallElevatedAsync(target, pending.File, ct); return; }
            OfferAdminInstall();
            return;
        }

        var file = Path.Combine(Settings.DataDir, "downloads", $"Claude-{target}-{Arch}.msix");
        await Downloader.DownloadAsync(Http, _packageUrl!, file, DownloadReporter(), ct);

        ShowPhase("Checking package…");
        VerifyIdentity(file, target);

        ShowPhase("Installing…", 0);
        var options = new AddPackageOptions
        {
            // Never close a running Claude Desktop: Windows applies the update when it next exits.
            DeferRegistrationWhenPackagesAreInUse = true,
        };
        var operation = new PackageManager().AddPackageByUriAsync(new Uri(file), options);
        operation.Progress = (_, p) => ShowPhase($"Installing {p.percentage}%", p.percentage);

        try
        {
            var result = await operation.AsTask(ct);
            Finish(target, file, result.IsRegistered);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Claude Desktop ships a system service, which Windows may only install with admin rights.
            _needsAdmin = (target, file);
            _installError = e.Message.Trim();
            OfferAdminInstall();
        }
    }

    private string? _installError;
    private bool _adminApproved;

    /// <summary>Called by the widget when the user clicks the row's button.</summary>
    public void ApproveAdmin() => _adminApproved = _needsAdmin is not null;

    private void OfferAdminInstall()
    {
        ShowPhase($"Downloaded. Install needs admin: {_installError}", 100);
        ActionText = "Install as admin";
    }

    private async Task InstallElevatedAsync(Version target, string file, CancellationToken ct)
    {
        _adminApproved = false;
        ShowPhase("Installing as admin…");

        var script =
            "$ErrorActionPreference='Stop'; try { Add-AppxPackage -Path '" + file.Replace("'", "''") +
            "' -DeferRegistrationWhenPackagesAreInUse } catch { exit 1 }";
        var start = new ProcessStartInfo("powershell.exe",
            "-NoProfile -WindowStyle Hidden -EncodedCommand " +
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        try
        {
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0)
                throw new InvalidOperationException("Admin install failed.");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Admin prompt was cancelled.");
        }

        var installed = await GetInstalledAsync(ct);
        Finish(target, file, installed >= target);
    }

    private void Finish(Version target, string file, bool applied)
    {
        _needsAdmin = null;
        Settings.StagedDesktopVersion = applied ? null : target.ToString();
        Settings.Save();

        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* cleanup only */ }

        ShowPhase(applied ? "Updated" : "Ready — applies when the app restarts", 100);
    }

    /// <summary>Rejects a package that isn't the expected app. Windows verifies the signature itself.</summary>
    private static void VerifyIdentity(string file, Version target)
    {
        var installed = new PackageManager().FindPackagesForUser("", FamilyName).First();
        using var zip = ZipFile.OpenRead(file);
        var entry = zip.GetEntry("AppxManifest.xml")
            ?? throw new InvalidOperationException("Package has no manifest.");
        using var stream = entry.Open();
        var identity = XDocument.Load(stream).Root!.Elements().First(e => e.Name.LocalName == "Identity");

        var version = Version.Parse((string)identity.Attribute("Version")!);
        if ((string?)identity.Attribute("Name") != installed.Id.Name
            || (string?)identity.Attribute("Publisher") != installed.Id.Publisher
            || version.ToString(3) != target.ToString(3))
        {
            throw new InvalidOperationException("Downloaded package doesn't match Claude Desktop.");
        }
    }
}
