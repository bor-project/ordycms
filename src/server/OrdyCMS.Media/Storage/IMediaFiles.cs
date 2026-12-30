namespace OrdyCMS.Media;

public sealed record StoredMedia(
    Guid Key,
    string FileName,
    string Kind,
    string MimeType,
    long Size,
    byte[] Sha256);

public interface IMediaFiles
{
    Task<StoredMedia> SaveAsync(Stream source, string fileName, CancellationToken token);

    Task<Stream> OpenAsync(Guid key, long size, CancellationToken token);

    Task DiscardAsync(Guid key, CancellationToken token);
}

public interface IMediaStorage
{
    Task WriteAsync(
        Guid key,
        Func<Stream, CancellationToken, Task> write,
        CancellationToken token);

    Task<Stream> OpenAsync(Guid key, CancellationToken token);

    Task DiscardAsync(Guid key, CancellationToken token);
}

public interface IMediaCache
{
    ValueTask<byte[]?> GetAsync(Guid key, CancellationToken token);

    ValueTask SetAsync(Guid key, byte[] bytes, CancellationToken token);

    ValueTask RemoveAsync(Guid key, CancellationToken token);
}
