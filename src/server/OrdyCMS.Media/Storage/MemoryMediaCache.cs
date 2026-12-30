using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace OrdyCMS.Media;

internal sealed class MemoryMediaCache : IMediaCache, IDisposable
{
    private readonly MemoryCache _cache;
    private readonly TimeSpan _duration;

    /// <summary>
    /// ctor
    /// </summary>
    public MemoryMediaCache(IOptions<MediaFileOptions> options)
    {
        var settings = options.Value;
        var limits = new MemoryCacheOptions { SizeLimit = settings.CacheSizeMb * 1024L * 1024 };
        _cache = new MemoryCache(limits);
        _duration = TimeSpan.FromMinutes(settings.CacheMinutes);
    }

    public ValueTask<byte[]?> GetAsync(Guid key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _cache.TryGetValue<byte[]>(key, out var bytes);
        return ValueTask.FromResult(bytes);
    }

    public ValueTask SetAsync(Guid key, byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var entry = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _duration,
            Size = bytes.LongLength
        };
        _cache.Set(key, bytes, entry);
        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveAsync(Guid key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _cache.Remove(key);
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        _cache.Dispose();
    }
}
