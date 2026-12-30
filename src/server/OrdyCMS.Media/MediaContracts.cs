using System.Globalization;
using OrdyCMS.Content;

namespace OrdyCMS.Media;

public sealed record MediaInfo(
    Guid PublicId,
    string Version,
    string LatestVersion,
    string? PublishedVersion,
    string Sequence,
    string Name,
    string Alt,
    string FileName,
    string Kind,
    string MimeType,
    long Size,
    DateTime CreatedAt,
    string Url,
    Guid? FolderId,
    string Placement);

public sealed record MediaPage(MediaInfo[] Items, bool HasMore);

public sealed record MediaUsage(Guid PublicId, string Version, string Name);

public sealed record MediaFile(Stream Source, string MimeType, string Name, Guid Key);

public sealed record MediaUpload(
    Stream? Source,
    string? FileName,
    string? Name,
    string? Alt,
    string? BaseVersion,
    string? ExpectedLatestVersion,
    Guid? FolderId);

public sealed record PublishMedia(string? Version, string ExpectedSequence);

public sealed record RemoveMedia(string ExpectedLatestVersion, string ExpectedSequence);

public interface IMediaReader
{
    Task<MediaPage> ListAsync(
        string? search,
        string? kind,
        int? maxSizeMb,
        bool publishedOnly,
        string? folder,
        int offset,
        int limit,
        CancellationToken token);

    Task<MediaInfo> GetAsync(
        Guid publicId,
        string? version,
        bool publishedOnly,
        CancellationToken token);

    Task<MediaInfo[]> VersionsAsync(Guid publicId, CancellationToken token);

    Task<MediaUsage[]> UsagesAsync(Guid publicId, CancellationToken token);

    Task<MediaFile> OpenAsync(
        Guid publicId,
        string? previewVersion,
        ImageVariant? variant,
        CancellationToken token);
}

public interface IMediaWriter
{
    Task<MediaInfo> SaveAsync(Guid? publicId, MediaUpload upload, CancellationToken token);

    Task<MediaInfo> PublishAsync(Guid publicId, PublishMedia request, CancellationToken token);

    Task RemoveAsync(Guid publicId, RemoveMedia request, CancellationToken token);
}

internal static class MediaNumbers
{
    internal static long Parse(string? text, bool allowZero = false)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value == 0 && !allowZero)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Не удалось определить версию. Обновите страницу.");
        }
        return value;
    }

    internal static string Format(long number) => number.ToString(CultureInfo.InvariantCulture);

    internal static ContentRequestException Missing() =>
        new(ContentError.NotFound, "Файл или его версия недоступны. Обновите список медиа.");

    internal static ContentRequestException Changed() =>
        new(ContentError.Conflict, "Файл изменился. Обновите страницу и проверьте версию.");
}
