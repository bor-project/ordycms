using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrdyCMS.Content;

namespace OrdyCMS.Media;

internal sealed class MediaFiles : IMediaFiles, IDisposable
{
    private const int MaxSize = 20 * 1024 * 1024;
    private readonly IMediaStorage _storage;
    private readonly IMediaCache _cache;
    private readonly ILogger<MediaFiles> _logger;
    private readonly long _entryLimit;
    private readonly SemaphoreSlim[] _loads = new SemaphoreSlim[32];

    /// <summary>
    /// ctor
    /// </summary>
    public MediaFiles(
        IMediaStorage storage,
        IMediaCache cache,
        IOptions<MediaFileOptions> options,
        ILogger<MediaFiles> logger)
    {
        _storage = storage;
        _cache = cache;
        _logger = logger;
        _entryLimit = options.Value.EntryLimit;
        for (var index = 0; index < _loads.Length; ++index)
        {
            _loads[index] = new SemaphoreSlim(1, 1);
        }
    }

    public async Task<StoredMedia> SaveAsync(
        Stream source,
        string fileName,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var extension = MediaFormat.Extension(fileName);
        if (source.CanSeek && source.Length - source.Position > MaxSize)
        {
            throw TooLarge();
        }

        var header = new byte[256];
        var headerLength = await source.ReadAtLeastAsync(header, header.Length, false, token).ConfigureAwait(false);
        var signature = header.AsSpan(0, headerLength);
        var format = MediaFormat.Identify(extension, signature);
        var key = Guid.NewGuid();
        var size = headerLength;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(signature);
        await _storage.WriteAsync(key, WriteAsync, token).ConfigureAwait(false);
        var digest = hash.GetHashAndReset();
        return new StoredMedia(key, fileName, format.Kind, format.MimeType, size, digest);

        async Task WriteAsync(Stream destination, CancellationToken cancellation)
        {
            var prefix = header.AsMemory(0, headerLength);
            await destination.WriteAsync(prefix, cancellation).ConfigureAwait(false);
            size = await CopyAsync(source, destination, headerLength, hash, cancellation).ConfigureAwait(false);
        }
    }

    public async Task<Stream> OpenAsync(Guid key, long size, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (size <= 0 || size > MaxSize)
        {
            throw Missing();
        }
        try
        {
            if (size > _entryLimit)
            {
                return await OpenStoredAsync(key, size, token).ConfigureAwait(false);
            }
            var bytes = await _cache.GetAsync(key, token).ConfigureAwait(false);
            if (bytes is null || bytes.LongLength != size)
            {
                bytes = await LoadAsync(key, size, token).ConfigureAwait(false);
            }
            return new MemoryStream(bytes, writable: false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            _logger.LogWarning(exception, "Media file not found");
            throw Missing();
        }
    }

    public async Task DiscardAsync(Guid key, CancellationToken token)
    {
        await _storage.DiscardAsync(key, token).ConfigureAwait(false);
        await _cache.RemoveAsync(key, token).ConfigureAwait(false);
    }

    private async Task<byte[]> LoadAsync(Guid key, long size, CancellationToken token)
    {
        var index = (uint)key.GetHashCode() % _loads.Length;
        var gate = _loads[index];
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var existing = await _cache.GetAsync(key, token).ConfigureAwait(false);
            if (existing?.LongLength == size)
            {
                return existing;
            }
            var stream = await OpenStoredAsync(key, size, token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                var bytes = new byte[size];
                await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                await _cache.SetAsync(key, bytes, token).ConfigureAwait(false);
                return bytes;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Stream> OpenStoredAsync(Guid key, long size, CancellationToken token)
    {
        var stream = await _storage.OpenAsync(key, token).ConfigureAwait(false);
        if (stream.CanSeek && stream.Length == size)
        {
            return stream;
        }
        await stream.DisposeAsync().ConfigureAwait(false);
        throw Missing();
    }

    private static async Task<int> CopyAsync(
        Stream source,
        Stream destination,
        int size,
        IncrementalHash hash,
        CancellationToken token)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            while (true)
            {
                var count = await source.ReadAsync(buffer, token).ConfigureAwait(false);
                if (count == 0)
                {
                    return size;
                }
                size += count;
                if (size > MaxSize)
                {
                    throw TooLarge();
                }
                hash.AppendData(buffer, 0, count);
                var chunk = buffer.AsMemory(0, count);
                await destination.WriteAsync(chunk, token).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static ContentRequestException TooLarge()
    {
        return new ContentRequestException(ContentError.InvalidRequest,
            "Файл слишком большой. Выберите файл размером до 20 МиБ.");
    }

    private static ContentRequestException Missing()
    {
        return new ContentRequestException(ContentError.NotFound,
            "Файл недоступен. Обратитесь к администратору для проверки хранилища.");
    }

    public void Dispose()
    {
        foreach (var gate in _loads)
        {
            gate.Dispose();
        }
    }
}
