using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrdyCMS.Content;
using OrdyCMS.Media;

internal static class StorageChecks
{
    private static readonly byte[] Document = "%PDF-1.7\n%%EOF"u8.ToArray();

    internal static async Task RunAsync()
    {
        var folder = Directory.CreateTempSubdirectory("ordycms-media-");
        try
        {
            var settings = new ConfigurationManager();
            settings["Media:RootPath"] = folder.FullName;
            settings["Media:CacheSizeMb"] = "2";
            settings["Media:CacheEntryMb"] = "1";
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddMediaFiles(settings);
            using var provider = services.BuildServiceProvider();
            var storage = provider.GetRequiredService<IMediaStorage>();
            var cache = provider.GetRequiredService<IMediaCache>();
            var logger = provider.GetRequiredService<ILogger<IMediaFiles>>();
            var files = provider.GetRequiredService<IMediaFiles>();
            await CheckCacheAsync(storage, cache).ConfigureAwait(false);
            await CheckLimitsAsync(files, cache, logger).ConfigureAwait(false);
            await CheckCancellationAsync(storage, logger).ConfigureAwait(false);

            if (folder.EnumerateFiles("*", SearchOption.AllDirectories).Any())
            {
                throw new InvalidOperationException("Media storage leaked a file.");
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static async Task CheckCacheAsync(IMediaStorage storage, IMediaCache cache)
    {
        var settings = new ConfigurationManager();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(storage);
        services.AddSingleton(cache);
        services.AddMediaFiles(settings);
        using var provider = services.BuildServiceProvider();
        var selectedStorage = provider.GetRequiredService<IMediaStorage>();
        var selectedCache = provider.GetRequiredService<IMediaCache>();
        if (selectedStorage != storage || selectedCache != cache)
        {
            throw new InvalidOperationException("Media adapters were overridden.");
        }
        var files = provider.GetRequiredService<IMediaFiles>();
        var token = CancellationToken.None;
        using var input = new MemoryStream(Document);
        var saved = await files.SaveAsync(input, "Пример.PDF", token).ConfigureAwait(false);
        using (var first = await files.OpenAsync(saved.Key, saved.Size, token).ConfigureAwait(false))
        {
            if (!first.CanSeek || first.CanWrite || first.ReadByte() != Document[0])
            {
                throw new InvalidOperationException("Invalid media stream.");
            }
        }
        var cached = await cache.GetAsync(saved.Key, token).ConfigureAwait(false);
        if (cached is null || !cached.SequenceEqual(Document))
        {
            throw new InvalidOperationException("Media file was not cached.");
        }
        await storage.DiscardAsync(saved.Key, token).ConfigureAwait(false);
        using (var hit = await files.OpenAsync(saved.Key, saved.Size, token).ConfigureAwait(false))
        {
            if (hit.Position != 0 || hit.ReadByte() != Document[0])
            {
                throw new InvalidOperationException("Media cache shared a stream cursor.");
            }
        }
        await files.DiscardAsync(saved.Key, token).ConfigureAwait(false);
        if (await cache.GetAsync(saved.Key, token).ConfigureAwait(false) is not null)
        {
            throw new InvalidOperationException("Discarded media remained in the cache.");
        }
    }

    private static async Task CheckLimitsAsync(
        IMediaFiles files,
        IMediaCache cache,
        ILogger logger)
    {
        var token = CancellationToken.None;
        const int limit = 20 * 1024 * 1024;
        var bytes = new byte[limit + 1];
        Document.CopyTo(bytes, 0);
        using var input = new MemoryStream(bytes, 0, limit);
        var saved = await files.SaveAsync(input, "large.pdf", token).ConfigureAwait(false);
        using (var stream = await files.OpenAsync(saved.Key, saved.Size, token).ConfigureAwait(false))
        {
            var cached = await cache.GetAsync(saved.Key, token).ConfigureAwait(false);
            if (cached is not null || !stream.CanSeek || stream.Length != limit)
            {
                throw new InvalidOperationException("Large media was not streamed.");
            }
        }
        await files.DiscardAsync(saved.Key, token).ConfigureAwait(false);
        await RejectAsync("../large.pdf", Document).ConfigureAwait(false);
        await RejectAsync("photo.png", Document).ConfigureAwait(false);
        await RejectAsync("large.pdf", bytes).ConfigureAwait(false);

        async Task RejectAsync(string name, byte[] payload)
        {
            using var source = new MemoryStream(payload);
            try
            {
                await files.SaveAsync(source, name, token).ConfigureAwait(false);
                throw new InvalidOperationException("Invalid media was accepted.");
            }
            catch (ContentRequestException exception) when (exception.Error == ContentError.InvalidRequest)
            {
                logger.LogTrace(exception, "Rejected invalid media");
            }
        }
    }

    private static async Task CheckCancellationAsync(IMediaStorage storage, ILogger logger)
    {
        var key = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();
        try
        {
            await storage.WriteAsync(key, WriteAsync, cancellation.Token).ConfigureAwait(false);
            throw new InvalidOperationException("Canceled write completed.");
        }
        catch (OperationCanceledException exception) when (cancellation.IsCancellationRequested)
        {
            logger.LogTrace(exception, "Canceled media write");
        }

        async Task WriteAsync(Stream output, CancellationToken token)
        {
            await output.WriteAsync(Document, token).ConfigureAwait(false);
            await cancellation.CancelAsync().ConfigureAwait(false);
        }
    }
}
