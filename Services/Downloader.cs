using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace ClaudeUpdateWidget.Services;

public readonly record struct DownloadProgress(long Received, long Total, double BytesPerSecond);

public static class Downloader
{
    /// <summary>
    /// Streams <paramref name="url"/> to <paramref name="destination"/>, resuming from a ".part"
    /// file left by an interrupted run. The destination only appears once the download is complete.
    /// </summary>
    public static async Task DownloadAsync(
        HttpClient http, Uri url, string destination,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        RemoveOlderDownloads(directory, destination);

        if (File.Exists(destination)) return;

        var part = destination + ".part";
        var existing = File.Exists(part) ? new FileInfo(part).Length : 0;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // The partial file doesn't fit the server's file; start over on the next attempt.
            File.Delete(part);
            throw new IOException("Partial download was invalid and has been removed. Try again.");
        }
        response.EnsureSuccessStatusCode();

        var resumed = response.StatusCode == HttpStatusCode.PartialContent;
        var received = resumed ? existing : 0;
        var total = received + (response.Content.Headers.ContentLength ?? 0);

        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var target = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write))
        {
            var buffer = new byte[128 * 1024];
            var clock = Stopwatch.StartNew();
            var startedAt = received;
            var lastReport = TimeSpan.Zero;
            int read;

            while (true)
            {
                // Fail a stalled connection instead of waiting forever; the .part file lets us resume.
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                stall.CancelAfter(TimeSpan.FromSeconds(60));
                try
                {
                    read = await source.ReadAsync(buffer, stall.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new IOException("Download stalled.");
                }
                if (read == 0) break;

                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                received += read;

                if (clock.Elapsed - lastReport >= TimeSpan.FromMilliseconds(200))
                {
                    lastReport = clock.Elapsed;
                    progress?.Report(new(received, total, (received - startedAt) / clock.Elapsed.TotalSeconds));
                }
            }
        }

        if (total > 0 && received < total)
            throw new IOException($"Download ended early ({received} of {total} bytes).");

        progress?.Report(new(received, total, 0));
        File.Move(part, destination, overwrite: true);
    }

    /// <summary>Deletes installers left over from other versions of the same app (same extension).</summary>
    private static void RemoveOlderDownloads(string directory, string keep)
    {
        var extension = Path.GetExtension(keep);
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            var sameKind = file.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(extension + ".part", StringComparison.OrdinalIgnoreCase);
            if (!sameKind || file == keep || file == keep + ".part") continue;

            try { File.Delete(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* in use */ }
        }
    }

    public static async Task<string> Sha256Async(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant();
    }
}
