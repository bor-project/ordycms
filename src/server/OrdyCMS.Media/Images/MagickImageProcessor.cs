using ImageMagick;
using Microsoft.Extensions.Logging;
using OrdyCMS.Content;

namespace OrdyCMS.Media;

internal sealed class MagickImageProcessor : IImageProcessor
{
    private const uint MaxSide = 16_383;
    private const ulong MaxPixels = 32_000_000;
    private readonly ILogger<MagickImageProcessor> _logger;

    /// <summary>
    /// ctor
    /// </summary>
    public MagickImageProcessor(ILogger<MagickImageProcessor> logger)
    {
        _logger = logger;
    }

    public async Task ProcessAsync(
        Stream source,
        Stream destination,
        ImageVariant variant,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var output = variant.Format switch
        {
            "jpeg" => MagickFormat.Jpeg,
            "webp" => MagickFormat.WebP,
            "avif" => MagickFormat.Avif,
            _ => throw new ContentRequestException(ContentError.InvalidRequest, "Выберите формат JPEG, WebP или AVIF.")
        };

        try
        {
            using var image = new MagickImage();
            image.Progress += (_, progress) => progress.Cancel = token.IsCancellationRequested;
            await ReadAsync(image, source, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            image.AutoOrient();
            image.ColorSpace = ColorSpace.sRGB;
            var width = (uint)variant.Width;
            if (width < image.Width)
            {
                image.Resize(width, 0, FilterType.Lanczos);
            }
            if (output == MagickFormat.Jpeg && image.HasAlpha)
            {
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
            }

            image.ResetPage();
            image.Strip();
            image.Quality = (uint)variant.Quality;
            token.ThrowIfCancellationRequested();
            await image.WriteAsync(destination, output, token).ConfigureAwait(false);
        }
        catch (MagickException exception)
        {
            _logger.LogWarning(exception, "Failed to process media image");
            token.ThrowIfCancellationRequested();
            throw InvalidImage();
        }
    }

    private static async Task ReadAsync(
        MagickImage image,
        Stream source,
        CancellationToken token)
    {
        var offset = source.Position;
        var header = new byte[16];
        var count = await source.ReadAtLeastAsync(header, header.Length, false, token).ConfigureAwait(false);
        var signature = header.AsSpan(0, count);
        var format = signature switch
        {
            [0xff, 0xd8, 0xff, ..] => MagickFormat.Jpeg,
            [137, 80, 78, 71, 13, 10, 26, 10, ..] => MagickFormat.Png,
            _ when signature.StartsWith("GIF87a"u8) || signature.StartsWith("GIF89a"u8) => MagickFormat.Gif,
            _ when count == 16 && signature.StartsWith("RIFF"u8) && signature[8..].StartsWith("WEBPVP8"u8) => MagickFormat.WebP,
            _ => throw InvalidImage()
        };

        var settings = new MagickReadSettings { Format = format, FrameIndex = 0, FrameCount = 1 };
        source.Position = offset;
        await image.PingAsync(source, settings, token).ConfigureAwait(false);
        var pixels = (ulong)image.Width * image.Height;
        if (image.Width > MaxSide || image.Height > MaxSide || pixels is 0 or > MaxPixels)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Не удалось создать копию. Выберите изображение до 32 мегапикселей со сторонами до 16 383 пикселей.");
        }
        source.Position = offset;
        await image.ReadAsync(source, settings, token).ConfigureAwait(false);
    }

    private static ContentRequestException InvalidImage()
    {
        return new ContentRequestException(ContentError.InvalidRequest,
            "Не удалось прочитать изображение. Проверьте файл и загрузите его снова.");
    }
}
