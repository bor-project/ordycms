using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OrdyCMS.Media;

internal sealed class ImageVariantCleanup : BackgroundService
{
    private readonly IImageVariantStorage _storage;
    private readonly ILogger<ImageVariantCleanup> _logger;
    private readonly TimeSpan _retention;

    /// <summary>
    /// ctor
    /// </summary>
    public ImageVariantCleanup(
        IImageVariantStorage storage,
        IOptions<MediaFileOptions> options,
        ILogger<ImageVariantCleanup> logger)
    {
        _storage = storage;
        _logger = logger;
        _retention = TimeSpan.FromDays(options.Value.VariantRetentionDays);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var day = TimeSpan.FromDays(1);
        using var timer = new PeriodicTimer(day);
        do
        {
            try
            {
                var threshold = DateTime.UtcNow - _retention;
                await _storage.RemoveExpiredAsync(threshold, stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "Image variant cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
