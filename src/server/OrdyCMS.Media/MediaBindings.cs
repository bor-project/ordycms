using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrdyCMS.Content;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Media;

namespace OrdyCMS.Media;

internal sealed class MediaBindings : IMediaBindings
{
    private readonly IDbContextFactory<MediaDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public MediaBindings(IDbContextFactory<MediaDbContext> factory)
    {
        _factory = factory;
    }

    public async Task BindAsync(
        ContentDbContext database,
        long revisionId,
        IReadOnlyList<MediaBinding> bindings,
        CancellationToken token)
    {
        await using var media = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await JoinAsync(database, media, token).ConfigureAwait(false);
        var ids = bindings.Select(row => row.PublicId).Distinct().ToArray();
        var published = await ResolveAsync(media, ids, token).ConfigureAwait(false);
        foreach (var binding in bindings)
        {
            var row = published[binding.PublicId];
            Validate(row.Blob, binding.Kinds, binding.MaxSizeMb, binding.Field);
            var reference = new MediaReference
            {
                AssetId = row.AssetId,
                ContentRevisionId = revisionId,
                Field = binding.Field,
                MaxSizeMb = binding.MaxSizeMb
            };
            foreach (var kind in binding.Kinds)
            {
                var item = new MediaReferenceKind { Kind = kind };
                reference.Kinds.Add(item);
            }
            media.References.Add(reference);
        }
        await media.SaveChangesAsync(token).ConfigureAwait(false);
    }

    public async Task ValidatePublicationAsync(
        ContentDbContext database,
        long revisionId,
        CancellationToken token)
    {
        await using var media = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await JoinAsync(database, media, token).ConfigureAwait(false);
        var references = await media.References.AsNoTracking().Include(row => row.Asset).Include(row => row.Kinds)
            .Where(row => row.ContentRevisionId == revisionId).ToArrayAsync(token).ConfigureAwait(false);
        if (references.Length == 0)
        {
            return;
        }
        var ids = references.Select(row => row.Asset.PublicId).Distinct().ToArray();
        var published = await ResolveAsync(media, ids, token).ConfigureAwait(false);
        foreach (var reference in references)
        {
            var blob = published[reference.Asset.PublicId].Blob;
            var kinds = reference.Kinds.Select(row => row.Kind);
            Validate(blob, kinds, reference.MaxSizeMb, reference.Field);
        }
    }

    private static async Task JoinAsync(
        ContentDbContext content,
        MediaDbContext media,
        CancellationToken token)
    {
        var transaction = content.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("Media binding requires a content transaction.");
        var connection = content.Database.GetDbConnection();
        media.Database.SetDbConnection(connection);
        await media.Database.UseTransactionAsync(transaction, token).ConfigureAwait(false);
    }

    internal static async Task LockAsync(
        MediaDbContext media,
        Guid[] ids,
        CancellationToken token)
    {
        var query = (FormattableString)$"SELECT id FROM media.asset WHERE public_id = ANY({ids}) ORDER BY id FOR UPDATE";
        await media.Database.ExecuteSqlAsync(query, token).ConfigureAwait(false);
    }

    private static async Task<Dictionary<Guid, MediaRevision>> ResolveAsync(
        MediaDbContext media,
        Guid[] ids,
        CancellationToken token)
    {
        await LockAsync(media, ids, token).ConfigureAwait(false);
        var published = await media.Revisions.AsNoTracking().Include(row => row.Blob).Include(row => row.Asset)
            .Where(row => ids.Contains(row.Asset.PublicId) && row.Asset.Removal == null &&
                row.Version == row.Asset.Publications.OrderByDescending(item => item.Sequence)
                    .Select(item => item.Version).FirstOrDefault())
            .ToDictionaryAsync(row => row.Asset.PublicId, token).ConfigureAwait(false);
        if (published.Count != ids.Length)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Один из файлов недоступен. Выберите опубликованные файлы в разделе «Медиа».");
        }
        return published;
    }

    private static void Validate(
        MediaBlob blob,
        IEnumerable<string> kinds,
        int? maxSizeMb,
        string field)
    {
        if (!kinds.Contains(blob.Kind) || blob.Size > maxSizeMb * 1024L * 1024L)
        {
            var message = $"Файл не подходит для поля «{field}». Проверьте его тип и размер.";
            throw new ContentRequestException(ContentError.InvalidRequest, message);
        }
    }

    internal static async Task CheckUsagesAsync(
        MediaDbContext media,
        long assetId,
        MediaBlob? replacement,
        CancellationToken token)
    {
        var live = LiveReferences(media, assetId);
        if (replacement is null)
        {
            if (await live.AnyAsync(token).ConfigureAwait(false))
            {
                throw new ContentRequestException(ContentError.Conflict,
                    "Файл используется. Откройте «Где используется» и отвяжите файл от всех объектов.");
            }
            return;
        }

        var references = await media.References.AsNoTracking().Where(row => row.AssetId == assetId &&
            live.Any(link => link.RevisionId == row.ContentRevisionId)).Include(row => row.Kinds)
            .ToArrayAsync(token).ConfigureAwait(false);
        foreach (var reference in references)
        {
            var kinds = reference.Kinds.Select(row => row.Kind);
            Validate(replacement, kinds, reference.MaxSizeMb, reference.Field);
        }
    }

    internal sealed record LiveReference(long RevisionId, Guid PublicId, long Version, string Name);

    internal static IQueryable<LiveReference> LiveReferences(MediaDbContext media, long assetId)
    {
        var query = (FormattableString)$"""
            SELECT DISTINCT r.id AS "RevisionId", i.public_id AS "PublicId", r.version AS "Version",
                   COALESCE(NULLIF(l.name, ''), (
                       SELECT left(btrim(text.value), 160)
                       FROM content.content_root root
                       JOIN content.object_member m ON m.object_value_id = root.root_value_id
                       JOIN content.property_definition p ON p.id = m.property_definition_id
                       JOIN content.data_value v ON v.id = m.member_value_id
                       JOIN content.literal_text text ON text.literal_value_id = v.literal_value_id
                       WHERE root.content_revision_id = r.id AND p.code IN ('site_name', 'title', 'name')
                         AND btrim(text.value) <> ''
                       ORDER BY CASE p.code WHEN 'site_name' THEN 0 WHEN 'title' THEN 1 ELSE 2 END
                       LIMIT 1
                   ), t.code) AS "Name"
            FROM media.reference link
            JOIN content.content_revision r ON r.id = link.content_revision_id
            JOIN content.content_item i ON i.id = r.content_item_id
            JOIN content.type_definition t ON t.id = r.type_definition_id
            LEFT JOIN content.revision_layout l ON l.content_revision_id = r.id
            WHERE link.asset_id = {assetId}
              AND NOT EXISTS (SELECT 1 FROM content.content_removal d WHERE d.content_item_id = i.id)
              AND (r.version = (SELECT max(v.version) FROM content.content_revision v WHERE v.content_item_id = i.id)
                   OR r.id = (SELECT a.content_revision_id FROM content.content_activation a
                              WHERE a.content_item_id = i.id ORDER BY a.sequence DESC LIMIT 1))
            """;
        return media.Database.SqlQuery<LiveReference>(query);
    }
}
