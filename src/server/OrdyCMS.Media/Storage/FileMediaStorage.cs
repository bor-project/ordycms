using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OrdyCMS.Media;

internal sealed partial class FileMediaStorage : IMediaStorage, IImageVariantStorage
{
    private readonly string _root;
    private readonly ILogger<FileMediaStorage> _logger;

    /// <summary>
    /// ctor
    /// </summary>
    public FileMediaStorage(
        IOptions<MediaFileOptions> options,
        ILogger<FileMediaStorage> logger)
    {
        _logger = logger;
        var path = options.Value.RootPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(profile))
            {
                throw new InvalidOperationException("Set Media:RootPath to a writable storage directory.");
            }

            path = Path.Combine(profile, "OrdyCMS", "Media");
        }
        _root = Path.GetFullPath(path);
    }

    public async Task WriteAsync(
        Guid key,
        Func<Stream, CancellationToken, Task> write,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var directory = DirectoryFor(key);
        Directory.CreateDirectory(directory);
        var name = key.ToString("N");
        var path = Path.Combine(directory, name);
        await WriteFileAsync(directory, path, write, token).ConfigureAwait(false);
    }

    private async Task WriteFileAsync(
        string directory,
        string path,
        Func<Stream, CancellationToken, Task> write,
        CancellationToken token)
    {
        var temporaryName = Path.GetRandomFileName();
        var temporary = Path.Combine(directory, temporaryName);
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        var saved = false;
        try
        {
            await using (stream.ConfigureAwait(false))
            {
                await write(stream, token).ConfigureAwait(false);
                await stream.FlushAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path);
            saved = true;
        }
        finally
        {
            if (!saved)
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(exception, "Failed to clean up temporary media file");
                }
            }
        }
    }

    public Task<Stream> OpenAsync(Guid key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var path = PathFor(key);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        return Task.FromResult<Stream>(stream);
    }

    public Task DiscardAsync(Guid key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var path = PathFor(key);
        File.Delete(path);
        return Task.CompletedTask;
    }

    private string DirectoryFor(Guid key)
    {
        var name = key.ToString("N");
        var prefix = name[..2];
        return Path.Combine(_root, prefix);
    }

    private string PathFor(Guid key)
    {
        var directory = DirectoryFor(key);
        var name = key.ToString("N");
        return Path.Combine(directory, name);
    }
}
