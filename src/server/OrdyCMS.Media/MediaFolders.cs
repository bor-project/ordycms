using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content;
using OrdyCMS.Data.Media;

namespace OrdyCMS.Media;

internal sealed class MediaFolders : IMediaFolders
{
    private readonly MediaDbContext _database;

    /// <summary>
    /// ctor
    /// </summary>
    public MediaFolders(MediaDbContext database)
    {
        _database = database;
    }

    private IQueryable<Entry> Current => _database.FolderRevisions.AsNoTracking()
        .Where(row => row.Folder.Removal == null && row.Version == row.Folder.Revisions.Max(item => item.Version))
        .Select(row => new Entry(row.FolderId, row.Folder.PublicId,
            row.Parent == null ? null : row.Parent.PublicId, row.Name, row.Version));

    private sealed record Entry(long Id, Guid PublicId, Guid? ParentId, string Name, long Version)
    {
        internal FolderInfo Describe()
        {
            var version = MediaNumbers.Format(Version);
            return new FolderInfo(PublicId, ParentId, Name, version);
        }
    }

    public async Task<FolderInfo[]> ListAsync(CancellationToken token)
    {
        var entries = await Current.ToArrayAsync(token).ConfigureAwait(false);
        return entries.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Id).Select(item => item.Describe()).ToArray();
    }

    public async Task<FolderInfo> SaveAsync(Guid? id, SaveFolder input, CancellationToken token)
    {
        var name = input.Name?.Trim().Normalize();
        if (string.IsNullOrEmpty(name) || name.Length > 160 || name is "." or ".."
            || name.Any(char.IsControl) || name.IndexOfAny(['/', '\\']) >= 0)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Введите название папки до 160 символов без косых черт. Выберите имя, отличное от точки и двух точек.");
        }
        await using var tx = await _database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await LockTreeAsync(token).ConfigureAwait(false);
        var tree = await Current.ToDictionaryAsync(row => row.PublicId, token).ConfigureAwait(false);
        var previous = id.HasValue ? RequireEntry(tree, id.Value, input.ExpectedVersion) : null;
        var parent = Parent(tree, input.ParentId, id);
        if (tree.Values.Any(row => row.ParentId == input.ParentId && row.PublicId != id
            && string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ContentRequestException(ContentError.Conflict,
                "В этой папке уже есть папка с таким названием. Введите другое название.");
        }

        if (previous is not null && previous.Name == name && previous.ParentId == input.ParentId)
        {
            return previous.Describe();
        }

        var publicId = id ?? Guid.NewGuid();
        var revision = new MediaFolderRevision
        {
            Version = (previous?.Version ?? 0) + 1,
            Name = name,
            ParentId = parent?.Id
        };
        if (previous is null)
        {
            revision.Folder = new MediaFolder { PublicId = publicId };
        }
        else
        {
            revision.FolderId = previous.Id;
        }

        _database.FolderRevisions.Add(revision);
        await _database.SaveChangesAsync(token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
        var version = MediaNumbers.Format(revision.Version);
        return new FolderInfo(publicId, input.ParentId, name, version);
    }

    private static Entry? Parent(
        Dictionary<Guid, Entry> tree,
        Guid? parentId,
        Guid? moving)
    {
        var parent = parentId.HasValue ? Find(tree, parentId.Value) : null;
        var ancestor = parent;
        var remaining = tree.Count;
        while (ancestor is not null)
        {
            if (ancestor.PublicId == moving || remaining-- == 0)
            {
                throw new ContentRequestException(ContentError.InvalidRequest,
                    "Нельзя переместить папку в неё саму или в её подпапку. Выберите другую папку.");
            }
            ancestor = ancestor.ParentId.HasValue ? Find(tree, ancestor.ParentId.Value) : null;
        }
        return parent;
    }

    public async Task RemoveAsync(Guid id, RemoveFolder input, CancellationToken token)
    {
        await using var tx = await _database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await LockTreeAsync(token).ConfigureAwait(false);
        var tree = await Current.ToDictionaryAsync(row => row.PublicId, token).ConfigureAwait(false);
        var folder = RequireEntry(tree, id, input.ExpectedVersion);
        if (tree.Values.Any(row => row.ParentId == id)
            || await _database.Placements.AnyAsync(row => row.FolderId == folder.Id
                && row.Asset.Removal == null && row.Sequence == row.Asset.Placements.Max(p => p.Sequence),
                token).ConfigureAwait(false))
        {
            throw new ContentRequestException(ContentError.Conflict,
                "Папка не пуста. Сначала переместите или удалите вложенные файлы и папки.");
        }
        var removal = new MediaFolderRemoval { FolderId = folder.Id };
        _database.FolderRemovals.Add(removal);
        await _database.SaveChangesAsync(token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
    }

    public async Task MoveAsync(Guid id, MoveMedia input, CancellationToken token)
    {
        var expected = MediaNumbers.Parse(input.ExpectedPlacement, true);
        await using var tx = await _database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await LockPlacementAsync(_database, token).ConfigureAwait(false);
        var ids = new[] { id };
        await MediaBindings.LockAsync(_database, ids, token).ConfigureAwait(false);
        var asset = await _database.Assets.Where(row => row.PublicId == id && row.Removal == null)
            .Select(row => new
            {
                row.Id,
                Latest = row.Placements.OrderByDescending(item => item.Sequence)
                    .Select(item => new { item.Sequence, item.FolderId }).FirstOrDefault()
            }).SingleOrDefaultAsync(token).ConfigureAwait(false) ?? throw MediaNumbers.Missing();
        if ((asset.Latest?.Sequence ?? 0) != expected)
        {
            throw new ContentRequestException(ContentError.Conflict,
                "Файл уже переместили. Обновите список и выберите папку заново.");
        }
        var folderId = input.FolderId.HasValue
            ? await ResolveAsync(_database, input.FolderId.Value, token).ConfigureAwait(false)
            : default(long?);
        if (folderId == asset.Latest?.FolderId)
        {
            return;
        }
        var placement = new MediaPlacement { AssetId = asset.Id, Sequence = expected + 1, FolderId = folderId };
        _database.Placements.Add(placement);
        await _database.SaveChangesAsync(token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
    }

    internal static async Task PlaceNewAsync(
        MediaDbContext database,
        MediaAsset asset,
        Guid id,
        CancellationToken token)
    {
        await LockPlacementAsync(database, token).ConfigureAwait(false);
        var folderId = await ResolveAsync(database, id, token).ConfigureAwait(false);
        var placement = new MediaPlacement { FolderId = folderId, Sequence = 1 };
        asset.Placements.Add(placement);
    }

    internal static async Task<long?> ResolveFilterAsync(
        MediaDbContext database,
        string folder,
        CancellationToken token)
    {
        if (folder == "root")
        {
            return null;
        }
        if (!Guid.TryParse(folder, out var id))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите папку заново.");
        }
        return await ResolveAsync(database, id, token).ConfigureAwait(false);
    }

    private static async Task<long> ResolveAsync(
        MediaDbContext database,
        Guid id,
        CancellationToken token)
    {
        return await database.Folders.Where(folder => folder.PublicId == id && folder.Removal == null)
            .Select(folder => (long?)folder.Id).SingleOrDefaultAsync(token).ConfigureAwait(false)
            ?? throw Missing();
    }

    private static Entry RequireEntry(
        Dictionary<Guid, Entry> tree,
        Guid id,
        string? expectedVersion)
    {
        var folder = Find(tree, id);
        var expected = MediaNumbers.Parse(expectedVersion);
        if (folder.Version != expected)
        {
            throw new ContentRequestException(ContentError.Conflict,
                "Папка изменилась. Обновите список и повторите действие.");
        }
        return folder;
    }

    private static Entry Find(Dictionary<Guid, Entry> tree, Guid id)
    {
        return tree.TryGetValue(id, out var folder) ? folder : throw Missing();
    }

    private static ContentRequestException Missing()
    {
        return new ContentRequestException(ContentError.NotFound,
            "Папка недоступна. Вернитесь в медиатеку и выберите другую папку.");
    }

    private Task LockTreeAsync(CancellationToken token)
    {
        return _database.Database.ExecuteSqlRawAsync("LOCK TABLE media.folder IN SHARE ROW EXCLUSIVE MODE", token);
    }

    private static Task LockPlacementAsync(MediaDbContext database, CancellationToken token)
    {
        return database.Database.ExecuteSqlRawAsync("LOCK TABLE media.folder IN SHARE MODE", token);
    }
}
