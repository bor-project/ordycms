using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace OrdyCMS.Media;

public interface IImageVariantStorage
{
    Task<Stream> GetOrCreateAsync(
        Guid key,
        Func<Stream, CancellationToken, Task> create,
        CancellationToken token);

    Task RemoveExpiredAsync(DateTime beforeUtc, CancellationToken token);
}

internal sealed partial class FileMediaStorage
{
    public async Task<Stream> GetOrCreateAsync(
        Guid key,
        Func<Stream, CancellationToken, Task> create,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var name = key.ToString("N");
        var prefix = name[..2];
        var directory = Path.Combine(_root, "variants", prefix);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        var lease = await AcquireAsync(path, token).ConfigureAwait(false);
        await using (lease.ConfigureAwait(false))
        {
            if (!File.Exists(path))
            {
                await WriteFileAsync(directory, path, create, token).ConfigureAwait(false);
            }
            else
            {
                var now = DateTime.UtcNow;
                File.SetLastWriteTimeUtc(path, now);
            }
            const FileShare sharing = FileShare.ReadWrite | FileShare.Delete;
            return new FileStream(path, FileMode.Open, FileAccess.Read, sharing, 65536, true);
        }
    }

    public async Task RemoveExpiredAsync(DateTime beforeUtc, CancellationToken token)
    {
        var root = Path.Combine(_root, "variants");
        if (!Directory.Exists(root))
        {
            return;
        }

        var scan = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 1,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        foreach (var path in Directory.EnumerateFiles(root, "*", scan))
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            if (!Guid.TryParseExact(name, "N", out var key) || key.Version != 8)
            {
                continue;
            }

            try
            {
                if (File.GetLastWriteTimeUtc(path) >= beforeUtc)
                {
                    continue;
                }

                var lease = await AcquireAsync(path, token).ConfigureAwait(false);
                await using (lease.ConfigureAwait(false))
                {
                    if (File.GetLastWriteTimeUtc(path) < beforeUtc)
                    {
                        File.Delete(path);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(exception, "Could not remove expired image variant {Variant}", key);
            }
        }
    }

    private static bool IsContended(IOException exception)
    {
        var code = exception.HResult & 0xffff;
        return OperatingSystem.IsWindows() ? code is 32 or 33 : code is 11 or 35;
    }

    private async Task<FileStream> AcquireAsync(string path, CancellationToken token)
    {
        var lockPath = path + ".lock";
        var started = Stopwatch.GetTimestamp();
        var timeout = TimeSpan.FromMinutes(1);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException exception) when (IsContended(exception) && Stopwatch.GetElapsedTime(started) < timeout)
            {
                _logger.LogTrace(exception, "Waiting for image variant in shared storage");
                await Task.Delay(100, token).ConfigureAwait(false);
            }
        }
    }
}
