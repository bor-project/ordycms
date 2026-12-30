using OrdyCMS.Media;
using static System.Net.HttpStatusCode;

internal sealed partial class MediaChecks
{
    private const string Folders = Api + "/folders";

    private sealed record FolderInfo(Guid PublicId, Guid? ParentId, string Name, string Version);

    private async Task CheckFoldersAsync(byte[] png, Guid document, Guid large)
    {
        var suffix = Guid.NewGuid();
        var search = $"cover-{suffix:N}";
        var album = new { name = $"Album {suffix:N}", parentId = default(Guid?) };
        var archive = new { name = $"Archive {suffix:N}", parentId = default(Guid?) };
        var parent = await PostAsync<FolderInfo>(Folders, album, Created).ConfigureAwait(false);
        var target = await PostAsync<FolderInfo>(Folders, archive, Created).ConfigureAwait(false);
        var covers = new { name = "Covers", parentId = parent.PublicId };
        var folder = await PostAsync<FolderInfo>(Folders, covers, Created).ConfigureAwait(false);
        await ExpectAsync(Folders, covers, Conflict).ConfigureAwait(false);
        var sibling = new { name = "Covers", parentId = target.PublicId };
        var other = await PostAsync<FolderInfo>(Folders, sibling, Created).ConfigureAwait(false);
        var removeParent = $"{Folders}/{parent.PublicId:D}/removals";
        var remove = new { expectedVersion = parent.Version };
        await ExpectAsync(removeParent, remove, Conflict).ConfigureAwait(false);
        var edit = $"{Folders}/{parent.PublicId:D}/versions";
        var cycle = new { parent.Name, parentId = folder.PublicId, expectedVersion = parent.Version };
        var self = new { parent.Name, parentId = parent.PublicId, expectedVersion = parent.Version };
        await ExpectAsync(edit, cycle, BadRequest).ConfigureAwait(false);
        await ExpectAsync(edit, self, BadRequest).ConfigureAwait(false);

        var name = search + ".png";
        using var rootUpload = Upload(name, png);
        var rootFile = await CreateAsync(rootUpload).ConfigureAwait(false);
        Check(rootFile.FolderId is null, "Uploads without a folder go to the root");
        using var upload = FolderUpload(name, png, folder.PublicId);
        var image = await CreateAsync(upload).ConfigureAwait(false);
        Check(image.FolderId == folder.PublicId, "Upload to a nested folder");
        var query = $"{Api}?search={search}";
        var root = query + "&folder=root";
        var nested = $"{query}&folder={folder.PublicId:D}";
        var outside = $"{query}&folder={parent.PublicId:D}";
        var publishedOnly = nested + "&publishedOnly=true";
        await CheckSearchAsync(query, rootFile.PublicId, image.PublicId).ConfigureAwait(false);
        await CheckSearchAsync(root, rootFile.PublicId).ConfigureAwait(false);
        await CheckSearchAsync(nested, image.PublicId).ConfigureAwait(false);
        await CheckSearchAsync(outside).ConfigureAwait(false);
        await CheckSearchAsync(publishedOnly).ConfigureAwait(false);

        var path = $"{Api}/{image.PublicId:D}";
        var publication = path + "/publication";
        var select = new PublishMedia(image.Version, image.Sequence);
        await ExpectAsync(publication, select, OK).ConfigureAwait(false);
        await CheckSearchAsync(publishedOnly, image.PublicId).ConfigureAwait(false);
        var owner = await BindAsync(image.PublicId, document, rootFile.PublicId, large).ConfigureAwait(false);
        var live = path + "/published";
        var before = await GetAsync<MediaInfo>(live).ConfigureAwait(false);
        var moved = await MoveAlbumAsync(folder, target, other).ConfigureAwait(false);
        await ExpectAsync(removeParent, remove, NoContent).ConfigureAwait(false);
        await ExpectAsync(Folders, covers, NotFound).ConfigureAwait(false);
        await ExpectAsync(outside, null, NotFound).ConfigureAwait(false);
        using var orphan = FolderUpload(name, png, parent.PublicId);
        await ExpectAsync(Api, orphan, NotFound).ConfigureAwait(false);
        await CheckSearchAsync(nested, image.PublicId).ConfigureAwait(false);
        var removeFolder = $"{Folders}/{moved.PublicId:D}/removals";
        var current = new { expectedVersion = moved.Version };
        await ExpectAsync(removeFolder, current, Conflict).ConfigureAwait(false);

        var placements = path + "/placements";
        var missing = new { folderId = parent.PublicId, expectedPlacement = before.Placement };
        await ExpectAsync(placements, missing, NotFound).ConfigureAwait(false);
        var toRoot = new { folderId = default(Guid?), expectedPlacement = before.Placement };
        await ExpectAsync(placements, toRoot, NoContent).ConfigureAwait(false);
        var stale = new { folderId = target.PublicId, expectedPlacement = before.Placement };
        await ExpectAsync(placements, stale, Conflict).ConfigureAwait(false);
        await CheckSearchAsync(nested).ConfigureAwait(false);
        await CheckSearchAsync(root, image.PublicId, rootFile.PublicId).ConfigureAwait(false);
        var atRoot = await GetAsync<MediaInfo>(path).ConfigureAwait(false);
        var intoTarget = new { folderId = target.PublicId, expectedPlacement = atRoot.Placement };
        await ExpectAsync(placements, intoTarget, NoContent).ConfigureAwait(false);
        var destination = $"{query}&folder={target.PublicId:D}&publishedOnly=true";
        await CheckSearchAsync(destination, image.PublicId).ConfigureAwait(false);
        var inTarget = await GetAsync<MediaInfo>(live).ConfigureAwait(false);
        Check(inTarget.FolderId == target.PublicId, "A published file can move into another folder");
        var restore = new { folderId = default(Guid?), expectedPlacement = inTarget.Placement };
        await ExpectAsync(placements, restore, NoContent).ConfigureAwait(false);
        var staleRemoval = new { expectedVersion = folder.Version };
        await ExpectAsync(removeFolder, staleRemoval, Conflict).ConfigureAwait(false);
        await ExpectAsync(removeFolder, current, NoContent).ConfigureAwait(false);

        var after = await GetAsync<MediaInfo>(live).ConfigureAwait(false);
        var unchanged = after.FolderId is null && after.Placement != before.Placement
            && after.PublicId == image.PublicId && after.Url == before.Url
            && after.Version == image.Version && after.Sequence == before.Sequence;
        Check(unchanged, "Moving a file preserves the published identity, URL and sequence");
        var history = path + "/versions";
        var revisions = await GetAsync<MediaInfo[]>(history).ConfigureAwait(false);
        var stable = revisions.Length == 1 && revisions[0].Url == image.Url;
        Check(stable, "Folder operations do not create file versions or change preview URLs");
        await CheckFileAsync(before.Url, png).ConfigureAwait(false);
        await CheckFileAsync(image.Url, png).ConfigureAwait(false);
        var usages = path + "/usages";
        var links = await GetAsync<MediaUsage[]>(usages).ConfigureAwait(false);
        var linked = links.Length == 1 && links[0].PublicId == owner;
        Check(linked, "Published content still references the moved file");
        var removeOther = $"{Folders}/{other.PublicId:D}/removals";
        var removeTarget = $"{Folders}/{target.PublicId:D}/removals";
        var otherVersion = new { expectedVersion = other.Version };
        var targetVersion = new { expectedVersion = target.Version };
        await ExpectAsync(removeOther, otherVersion, NoContent).ConfigureAwait(false);
        await ExpectAsync(removeTarget, targetVersion, NoContent).ConfigureAwait(false);
        var tree = await GetAsync<FolderInfo[]>(Folders).ConfigureAwait(false);
        var removed = tree.All(item => item.PublicId != parent.PublicId && item.PublicId != folder.PublicId);
        Check(removed, "Removed folders disappear from the tree");
        Console.WriteLine("PASS nested folders, moves, conflicts, search, publication, content links and removal");
    }

    private async Task<FolderInfo> MoveAlbumAsync(
        FolderInfo folder,
        FolderInfo target,
        FolderInfo other)
    {
        var versions = $"{Folders}/{folder.PublicId:D}/versions";
        var duplicate = new { folder.Name, parentId = target.PublicId, expectedVersion = folder.Version };
        await ExpectAsync(versions, duplicate, Conflict).ConfigureAwait(false);
        var change = new { name = "Journal", parentId = target.PublicId, expectedVersion = folder.Version };
        var moved = await PostAsync<FolderInfo>(versions, change, OK).ConfigureAwait(false);
        var valid = moved.PublicId == folder.PublicId && moved.Name == change.name
            && moved.ParentId == target.PublicId && moved.Version != folder.Version;
        Check(valid, "Renaming and reparenting preserves folder identity");
        var stale = new { name = "Posters", parentId = target.PublicId, expectedVersion = folder.Version };
        await ExpectAsync(versions, stale, Conflict).ConfigureAwait(false);
        var tree = await GetAsync<FolderInfo[]>(Folders).ConfigureAwait(false);
        var complete = tree.Contains(moved) && tree.Contains(other) && !tree.Contains(folder);
        Check(complete, "Only current folder versions appear in the tree");
        return moved;
    }

    private async Task CheckSearchAsync(string query, params Guid[] expected)
    {
        var page = await GetAsync<MediaPage>(query).ConfigureAwait(false);
        var ids = page.Items.Select(item => item.PublicId).ToHashSet();
        var matched = page.Items.Length == expected.Length && ids.SetEquals(expected) && !page.HasMore;
        Check(matched, query);
    }

    private static MultipartFormDataContent FolderUpload(string name, byte[] bytes, Guid folderId)
    {
        var upload = Upload(name, bytes);
        var value = folderId.ToString("D");
        var field = new StringContent(value);
        upload.Add(field, "folderId");
        return upload;
    }
}
