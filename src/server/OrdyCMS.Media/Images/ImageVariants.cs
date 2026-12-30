using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using OrdyCMS.Content;

namespace OrdyCMS.Media;

public interface IImageVariants
{
    Task<MediaFile> OpenAsync(
        StoredMedia original,
        ImageVariant variant,
        CancellationToken token);
}

internal sealed class ImageVariants : IImageVariants, IDisposable
{
    private readonly IMediaFiles _files;
    private readonly IMediaCache _cache;
    private readonly IImageVariantStorage _storage;
    private readonly IImageProcessor _processor;
    private readonly long _entryLimit;
    private readonly SemaphoreSlim _processors;
    private readonly SemaphoreSlim[] _loads = new SemaphoreSlim[64];

    /// <summary>
    /// ctor
    /// </summary>
    public ImageVariants(
        IMediaFiles files,
        IMediaCache cache,
        IImageVariantStorage storage,
        IImageProcessor processor,
        IOptions<MediaFileOptions> options)
    {
        _files = files;
        _cache = cache;
        _storage = storage;
        _processor = processor;
        var settings = options.Value;
        _entryLimit = settings.EntryLimit;
        _processors = new SemaphoreSlim(settings.ParallelTransforms, settings.ParallelTransforms);
        for (var index = 0; index < _loads.Length; ++index)
        {
            _loads[index] = new SemaphoreSlim(1, 1);
        }
    }

    public async Task<MediaFile> OpenAsync(
        StoredMedia original,
        ImageVariant variant,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (original.Kind != "image")
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Размер и формат можно выбрать только для изображения. Откройте исходный файл.");
        }
        var key = KeyFor(original.Sha256, variant);
        var mimeType = $"image/{variant.Format}";
        var name = Path.ChangeExtension(original.FileName, variant.Format);
        var hit = await _cache.GetAsync(key, token).ConfigureAwait(false);
        var stream = hit is null
            ? await LoadAsync(key, original, variant, token).ConfigureAwait(false)
            : new MemoryStream(hit, writable: false);
        return new MediaFile(stream, mimeType, name, key);
    }

    private async Task<Stream> LoadAsync(
        Guid key,
        StoredMedia original,
        ImageVariant variant,
        CancellationToken token)
    {
        var index = (uint)key.GetHashCode() % _loads.Length;
        var gate = _loads[index];
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var hit = await _cache.GetAsync(key, token).ConfigureAwait(false);
            if (hit is not null)
            {
                return new MemoryStream(hit, writable: false);
            }
            var stream = await _storage.GetOrCreateAsync(key, GenerateAsync, token).ConfigureAwait(false);
            if (stream.Length > _entryLimit)
            {
                return stream;
            }
            await using (stream.ConfigureAwait(false))
            {
                var bytes = new byte[stream.Length];
                await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                await _cache.SetAsync(key, bytes, token).ConfigureAwait(false);
                return new MemoryStream(bytes, writable: false);
            }
        }
        finally
        {
            gate.Release();
        }

        async Task GenerateAsync(Stream destination, CancellationToken cancellation)
        {
            await _processors.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                var source = await _files.OpenAsync(original.Key, original.Size, cancellation).ConfigureAwait(false);
                await using (source.ConfigureAwait(false))
                {
                    await _processor.ProcessAsync(source, destination, variant, cancellation).ConfigureAwait(false);
                }
            }
            finally
            {
                _processors.Release();
            }
        }
    }

    private static Guid KeyFor(byte[] digest, ImageVariant variant)
    {
        var hash = Convert.ToHexString(digest);
        var descriptor = FormattableString.Invariant(
            $"ordy-image-v1/{hash}/{variant.Width}/{variant.Format}/{variant.Quality}");
        var input = Encoding.ASCII.GetBytes(descriptor);
        var bytes = SHA256.HashData(input);
        var key = bytes.AsSpan(0, 16);
        key[6] = (byte)((key[6] & 15) | 0x80);
        key[8] = (byte)((key[8] & 63) | 0x80);
        return new Guid(key, bigEndian: true);
    }

    public void Dispose()
    {
        _processors.Dispose();
        foreach (var gate in _loads)
        {
            gate.Dispose();
        }
    }
}
