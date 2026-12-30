using OrdyCMS.Content;

namespace OrdyCMS.Media;

public sealed record ImageVariant
{
    public int Width { get; }
    public string Format { get; }
    public int Quality { get; }

    /// <summary>
    /// ctor
    /// </summary>
    private ImageVariant(int width, string format, int quality)
    {
        Width = width;
        Format = format;
        Quality = quality;
    }

    public static ImageVariant Create(int width, string format = "webp", int quality = 82)
    {
        if (width is < 1 or > 4096 || quality is < 1 or > 100)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Укажите ширину от 1 до 4096 пикселей и качество от 1 до 100.");
        }
        var normalized = format.ToLowerInvariant() switch
        {
            "jpg" or "jpeg" => "jpeg",
            "webp" => "webp",
            "avif" => "avif",
            _ => throw new ContentRequestException(ContentError.InvalidRequest,
                "Выберите формат JPEG, WebP или AVIF.")
        };
        return new ImageVariant(width, normalized, quality);
    }
}

public interface IImageProcessor
{
    Task ProcessAsync(
        Stream source,
        Stream destination,
        ImageVariant variant,
        CancellationToken token);
}
