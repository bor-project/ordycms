using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace OrdyCMS.Media;

public static class MediaFilesExtensions
{
    public static IServiceCollection AddMediaFiles(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var section = configuration.GetSection("Media");
        var options = services.AddOptions<MediaFileOptions>();
        options.Bind(section);
        options.Validate(value => value.CacheSizeMb >= 0 && value.CacheEntryMb >= 0 && value.CacheMinutes > 0,
            "Media cache sizes must be nonnegative and duration must be positive.");
        options.Validate(value => value.ParallelTransforms is >= 1 and <= 16
            && value.VariantRetentionDays is >= 1 and <= 3650
            && value.CacheMinutes < value.VariantRetentionDays * 1440,
            "Media transforms require 1 to 16 workers and 1 to 3650 retention days longer than the memory cache.");
        options.ValidateOnStart();

        services.TryAddSingleton<FileMediaStorage>();
        services.TryAddSingleton<IMediaStorage>(provider => provider.GetRequiredService<FileMediaStorage>());
        services.TryAddSingleton<IImageVariantStorage>(provider => provider.GetRequiredService<FileMediaStorage>());
        services.TryAddSingleton<IImageProcessor, MagickImageProcessor>();
        services.TryAddSingleton<IImageVariants, ImageVariants>();
        services.AddHostedService<ImageVariantCleanup>();
        services.TryAddSingleton<IMediaCache, MemoryMediaCache>();
        services.TryAddSingleton<IMediaFiles, MediaFiles>();
        return services;
    }
}

internal sealed class MediaFileOptions
{
    public string? RootPath { get; set; }
    public int CacheSizeMb { get; set; } = 64;
    public int CacheEntryMb { get; set; } = 2;
    public int CacheMinutes { get; set; } = 10;
    public int ParallelTransforms { get; set; } = 2;
    public int VariantRetentionDays { get; set; } = 30;

    internal long EntryLimit => Math.Min(CacheEntryMb, CacheSizeMb) * 1024L * 1024;
}
