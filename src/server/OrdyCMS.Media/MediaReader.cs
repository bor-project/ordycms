using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content;
using OrdyCMS.Data.Media;

namespace OrdyCMS.Media;

internal sealed class MediaReader : IMediaReader
{
    private readonly MediaDbContext _database;
    private readonly IMediaFiles _files;
    private readonly IImageVariants _images;

    /// <summary>
    /// ctor
    /// </summary>
    public MediaReader(
        MediaDbContext database,
        IMediaFiles files,
        IImageVariants images)
    {
        _database = database;
        _files = files;
        _images = images;
    }

    public async Task<MediaPage> ListAsync(
        string? search,
        string? kind,
        int? maxSizeMb,
        bool publishedOnly,
        string? folder,
        int offset,
        int limit,
        CancellationToken token)
    {
        if (offset < 0 || limit is < 1 or > 100 || search?.Length > 255 || kind?.Length > 64 || maxSizeMb is < 1 or > 20)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Проверьте параметры поиска.");
        }
        var query = Current(publishedOnly);
        if (folder is not null)
        {
            var id = await MediaFolders.ResolveFilterAsync(_database, folder, token).ConfigureAwait(false);
            query = query.Where(row => row.Asset.Placements.OrderByDescending(item => item.Sequence)
                .Select(item => item.FolderId).FirstOrDefault() == id);
        }
        if (!string.IsNullOrWhiteSpace(kind))
        {
            var kinds = kind.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            query = query.Where(row => kinds.Contains(row.Blob.Kind));
        }
        if (maxSizeMb.HasValue)
        {
            var bytes = maxSizeMb.Value * 1024L * 1024;
            query = query.Where(row => row.Blob.Size <= bytes);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(row => row.Name.ToLower().Contains(term)
                || row.Alt.ToLower().Contains(term) || row.Blob.FileName.ToLower().Contains(term));
        }
        var count = limit + 1;
        var page = query.OrderByDescending(row => row.AssetId).Skip(offset).Take(count);
        var rows = await Project(page).ToArrayAsync(token).ConfigureAwait(false);
        var result = rows.Take(limit).Select(row => row.Describe(publishedOnly)).ToArray();
        return new MediaPage(result, rows.Length > limit);
    }

    public async Task<MediaInfo> GetAsync(
        Guid publicId,
        string? version,
        bool publishedOnly,
        CancellationToken token)
    {
        var query = Find(publicId, version, publishedOnly);
        var row = await Project(query).SingleOrDefaultAsync(token).ConfigureAwait(false)
            ?? throw MediaNumbers.Missing();
        return row.Describe(publishedOnly);
    }

    public async Task<MediaInfo[]> VersionsAsync(Guid publicId, CancellationToken token)
    {
        var query = Available.Where(row => row.Asset.PublicId == publicId).OrderByDescending(row => row.Version);
        var rows = await Project(query).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length == 0)
        {
            throw MediaNumbers.Missing();
        }
        return rows.Select(row => row.Describe(false)).ToArray();
    }

    public async Task<MediaUsage[]> UsagesAsync(Guid publicId, CancellationToken token)
    {
        var assetId = await _database.Assets.Where(row => row.PublicId == publicId && row.Removal == null)
            .Select(row => (long?)row.Id).SingleOrDefaultAsync(token).ConfigureAwait(false) ?? throw MediaNumbers.Missing();
        var rows = await MediaBindings.LiveReferences(_database, assetId).ToArrayAsync(token).ConfigureAwait(false);
        return rows.OrderBy(row => row.Name).ThenByDescending(row => row.Version).Select(row =>
        {
            var version = MediaNumbers.Format(row.Version);
            return new MediaUsage(row.PublicId, version, row.Name);
        }).ToArray();
    }

    public async Task<MediaFile> OpenAsync(
        Guid publicId,
        string? previewVersion,
        ImageVariant? variant,
        CancellationToken token)
    {
        var publishedOnly = previewVersion is null;
        var query = Find(publicId, previewVersion, publishedOnly);
        var blob = await query.Select(row => row.Blob).SingleOrDefaultAsync(token).ConfigureAwait(false)
            ?? throw MediaNumbers.Missing();
        if (variant is not null)
        {
            var original = new StoredMedia(blob.StorageKey, blob.FileName, blob.Kind, blob.MimeType, blob.Size, blob.Sha256);
            return await _images.OpenAsync(original, variant, token).ConfigureAwait(false);
        }

        var source = await _files.OpenAsync(blob.StorageKey, blob.Size, token).ConfigureAwait(false);
        return new MediaFile(source, blob.MimeType, blob.FileName, blob.StorageKey);
    }

    private IQueryable<MediaRevision> Available => _database.Revisions.AsNoTracking().Where(row => row.Asset.Removal == null);

    private IQueryable<MediaRevision> Current(bool published)
    {
        return published
            ? Available.Where(row => row.Version == row.Asset.Publications
                .OrderByDescending(entry => entry.Sequence).Select(entry => entry.Version).FirstOrDefault())
            : Available.Where(row => row.Version == row.Asset.Revisions.Max(entry => entry.Version));
    }

    private IQueryable<MediaRevision> Find(Guid publicId, string? version, bool publishedOnly)
    {
        if (version is null || publishedOnly)
        {
            return Current(publishedOnly).Where(row => row.Asset.PublicId == publicId);
        }
        var number = MediaNumbers.Parse(version);
        return Available.Where(row => row.Asset.PublicId == publicId && row.Version == number);
    }

    private static IQueryable<Row> Project(IQueryable<MediaRevision> query) =>
        query.Select(row => new Row(
            row,
            row.Blob,
            row.Asset.PublicId,
            row.Asset.Revisions.Max(entry => entry.Version),
            row.Asset.Publications.OrderByDescending(entry => entry.Sequence).Select(entry => entry.Version).FirstOrDefault(),
            row.Asset.Publications.Max(entry => (long?)entry.Sequence) ?? 0,
            row.Asset.Placements.OrderByDescending(item => item.Sequence)
                .Select(item => (Guid?)item.Folder!.PublicId).FirstOrDefault(),
            row.Asset.Placements.Max(item => (long?)item.Sequence) ?? 0));

    private sealed record Row(
        MediaRevision Revision,
        MediaBlob Blob,
        Guid PublicId,
        long Latest,
        long? Published,
        long Sequence,
        Guid? FolderId,
        long Placement)
    {
        internal MediaInfo Describe(bool publishedOnly)
        {
            var version = MediaNumbers.Format(Revision.Version);
            var sequence = MediaNumbers.Format(Sequence);
            var latest = MediaNumbers.Format(Latest);
            var published = Published.HasValue ? MediaNumbers.Format(Published.Value) : null;
            var placement = MediaNumbers.Format(Placement);
            var url = publishedOnly ? $"/api/media/{PublicId:D}/file" : $"/api/media/{PublicId:D}/versions/{version}/preview";
            return new MediaInfo(PublicId, version, latest, published, sequence, Revision.Name, Revision.Alt,
                Blob.FileName, Blob.Kind, Blob.MimeType, Blob.Size, Revision.CreatedAt, url, FolderId, placement);
        }
    }
}
