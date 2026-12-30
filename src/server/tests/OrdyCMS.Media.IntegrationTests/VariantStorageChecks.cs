using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrdyCMS.Media;

internal static class VariantStorageChecks
{
    internal static async Task RunAsync()
    {
        var folder = Directory.CreateTempSubdirectory("ordycms-images-");
        try
        {
            var settings = new ConfigurationManager();
            settings["Media:RootPath"] = folder.FullName;
            var processor = new TestProcessor();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IImageProcessor>(processor);
            services.AddMediaFiles(settings);
            using var provider = services.BuildServiceProvider();
            using var peer = services.BuildServiceProvider();
            var files = provider.GetRequiredService<IMediaFiles>();
            var images = provider.GetRequiredService<IImageVariants>();
            var other = peer.GetRequiredService<IImageVariants>();
            var storage = provider.GetRequiredService<IImageVariantStorage>();
            var cache = provider.GetRequiredService<IMediaCache>();
            var logger = provider.GetRequiredService<ILogger<IImageProcessor>>();
            var timeout = TimeSpan.FromSeconds(15);
            using var lifetime = new CancellationTokenSource(timeout);
            var token = lifetime.Token;

            var bytes = new byte[100_000];
            Random.Shared.NextBytes(bytes);
            bytes[0] = 0xff;
            bytes[1] = 0xd8;
            bytes[2] = 0xff;
            using var input = new MemoryStream(bytes);
            var original = await files.SaveAsync(input, "photo.jpg", token).ConfigureAwait(false);
            var expected = SHA256.HashData(bytes);
            if (!original.Sha256.SequenceEqual(expected) || processor.Calls != 0
                || folder.EnumerateFiles("*", SearchOption.AllDirectories).Count() != 1)
            {
                throw new InvalidOperationException("Upload must store just the original and hash its entire content.");
            }

            var request = ImageVariant.Create(256);
            var jobs = Enumerable.Range(0, 20).Select(index =>
            {
                var service = index % 2 == 0 ? images : other;
                return ReadAsync(service, original, request, token);
            }).ToArray();
            var keys = await Task.WhenAll(jobs).ConfigureAwait(false);
            var key = keys[0];
            if (keys.Any(item => item != key) || processor.Calls != 1)
            {
                throw new InvalidOperationException("Concurrent requests must render once across two providers.");
            }

            var variants = Path.Combine(folder.FullName, "variants");
            var name = key.ToString("N");
            var file = Directory.GetFiles(variants, name, SearchOption.AllDirectories).Single();
            var stale = DateTime.UtcNow.AddDays(-40);
            var cutoff = DateTime.UtcNow.AddDays(-30);
            File.SetLastWriteTimeUtc(file, stale);
            await ReadAsync(images, original, request, token).ConfigureAwait(false);
            if (File.GetLastWriteTimeUtc(file) >= cutoff)
            {
                throw new InvalidOperationException("A memory hit reopened the variant file.");
            }

            await cache.RemoveAsync(key, token).ConfigureAwait(false);
            await ReadAsync(images, original, request, token).ConfigureAwait(false);
            await storage.RemoveExpiredAsync(cutoff, token).ConfigureAwait(false);
            if (processor.Calls != 1 || !File.Exists(file) || File.GetLastWriteTimeUtc(file) < cutoff)
            {
                throw new InvalidOperationException("A disk hit must refresh retention without regenerating.");
            }

            File.SetLastWriteTimeUtc(file, stale);
            await cache.RemoveAsync(key, token).ConfigureAwait(false);
            await storage.RemoveExpiredAsync(cutoff, token).ConfigureAwait(false);
            if (File.Exists(file))
            {
                throw new InvalidOperationException("Expired variant survived cleanup.");
            }
            await ReadAsync(images, original, request, token).ConfigureAwait(false);
            if (processor.Calls != 2)
            {
                throw new InvalidOperationException("A missing variant was not regenerated.");
            }

            using var interrupted = new CancellationTokenSource();
            processor.Interrupt = interrupted;
            var larger = ImageVariant.Create(512);
            try
            {
                await ReadAsync(images, original, larger, interrupted.Token).ConfigureAwait(false);
                throw new InvalidOperationException("Interrupted request completed.");
            }
            catch (OperationCanceledException exception) when (interrupted.IsCancellationRequested)
            {
                logger.LogTrace(exception, "Interrupted image generation");
            }
            if (Directory.GetFiles(variants, "*", SearchOption.AllDirectories).Length != 1)
            {
                throw new InvalidOperationException("Partial variant or lock leaked.");
            }
            processor.Interrupt = null;
            await ReadAsync(images, original, larger, token).ConfigureAwait(false);
            var originals = provider.GetRequiredService<IMediaStorage>();
            using var source = await originals.OpenAsync(original.Key, token).ConfigureAwait(false);
            var actual = await SHA256.HashDataAsync(source, token).ConfigureAwait(false);
            if (!actual.SequenceEqual(expected) || processor.Calls != 4)
            {
                throw new InvalidOperationException("Cleanup or cancellation damaged the original or blocked retries.");
            }
            Console.WriteLine("PASS lazy variants, SHA-256, concurrent providers, memory, disk, expiry and cancellation");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static async Task<Guid> ReadAsync(
        IImageVariants service,
        StoredMedia original,
        ImageVariant request,
        CancellationToken token)
    {
        var result = await service.OpenAsync(original, request, token).ConfigureAwait(false);
        using var stream = result.Source;
        if (stream.Position != 0 || !stream.CanSeek || stream.CanWrite || stream.Length != original.Size)
        {
            throw new InvalidOperationException("Invalid variant stream.");
        }
        return result.Key;
    }

    private sealed class TestProcessor : IImageProcessor
    {
        private int _calls;
        public int Calls => _calls;
        public CancellationTokenSource? Interrupt { get; set; }

        public async Task ProcessAsync(
            Stream source,
            Stream destination,
            ImageVariant variant,
            CancellationToken token)
        {
            Interlocked.Increment(ref _calls);
            await Task.Delay(150, token).ConfigureAwait(false);
            await source.CopyToAsync(destination, token).ConfigureAwait(false);
            if (Interrupt is not null)
            {
                await Interrupt.CancelAsync().ConfigureAwait(false);
            }
        }
    }
}
