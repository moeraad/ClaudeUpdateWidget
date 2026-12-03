using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClaudeUpdateWidget.Services;

/// <summary>Native-installer Claude Code. Mirrors the steps of the official install script.</summary>
public sealed class ClaudeCodeProduct(HttpClient http, Settings settings) : Product(http, settings)
{
    private const string BaseUrl = "https://downloads.claude.ai/claude-code-releases";

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string Launcher = Path.Combine(Home, ".local", "bin", "claude.exe");

    private static readonly string Platform =
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win32-arm64" : "win32-x64";

    public override string Name => "Claude Code";

    protected override async Task<Version?> GetInstalledAsync(CancellationToken ct)
    {
        if (!File.Exists(Launcher)) return null;
        var (_, output) = await RunAsync(Launcher, ["--version"], TimeSpan.FromSeconds(30), ct);
        return ParseVersion(output) ?? throw new InvalidOperationException("Couldn't read the installed version.");
    }

    protected override async Task<Version> GetLatestAsync(CancellationToken ct) =>
        ParseVersion(await Http.GetStringAsync($"{BaseUrl}/{Channel()}", ct))
        ?? throw new InvalidOperationException("Unexpected response from the release server.");

    protected override async Task UpdateAsync(Version target, CancellationToken ct)
    {
        var manifestJson = await Http.GetStringAsync($"{BaseUrl}/{target}/manifest.json", ct);
        using var manifest = JsonDocument.Parse(manifestJson);
        var checksum = manifest.RootElement.GetProperty("platforms").GetProperty(Platform)
            .GetProperty("checksum").GetString();

        var file = Path.Combine(Settings.DataDir, "downloads", $"claude-{target}-{Platform}.exe");
        await Downloader.DownloadAsync(
            Http, new Uri($"{BaseUrl}/{target}/{Platform}/claude.exe"), file, DownloadReporter(), ct);

        ShowPhase("Verifying checksum…");
        if (await Downloader.Sha256Async(file, ct) != checksum)
        {
            File.Delete(file);
            throw new InvalidOperationException("Checksum mismatch; the download was deleted.");
        }

        ShowPhase("Installing…");
        var (exitCode, output) = await RunAsync(file, ["install", Channel()], TimeSpan.FromMinutes(15), ct);
        if (exitCode != 0)
            throw new InvalidOperationException($"Installer failed ({exitCode}): {output.Trim()}");

        var now = await GetInstalledAsync(ct);
        if (now is null || now < target)
            throw new InvalidOperationException($"Installer finished but version is still {now}.");

        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* cleanup only */ }

        ShowPhase("Updated — restart open sessions to use it", 100);
    }

    /// <summary>The release channel Claude Code itself is configured to follow.</summary>
    private static string Channel()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Home, ".claude", "settings.json")));
            if (doc.RootElement.TryGetProperty("autoUpdatesChannel", out var c) && c.GetString() == "stable")
                return "stable";
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException) { }
        return "latest";
    }

    private static Version? ParseVersion(string text)
    {
        var match = Regex.Match(text, @"\d+\.\d+\.\d+");
        return match.Success ? Version.Parse(match.Value) : null;
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(
        string file, string[] args, TimeSpan timeout, CancellationToken ct)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);

        using var process = Process.Start(start)!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(limit.Token);
            var stderr = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return (process.ExitCode, await stdout + await stderr);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"{Path.GetFileName(file)} timed out.");
        }
    }
}
