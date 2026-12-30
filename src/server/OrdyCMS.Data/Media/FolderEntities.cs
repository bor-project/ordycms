namespace OrdyCMS.Data.Media;

public sealed class MediaFolder
{
    public long Id { get; set; }
    public Guid PublicId { get; set; }
    public List<MediaFolderRevision> Revisions { get; } = [];
    public MediaFolderRemoval? Removal { get; set; }
}

public sealed class MediaFolderRevision
{
    public long Id { get; set; }
    public long FolderId { get; set; }
    public MediaFolder Folder { get; set; } = null!;
    public long Version { get; set; }
    public long? ParentId { get; set; }
    public MediaFolder? Parent { get; set; }
    public required string Name { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MediaFolderRemoval
{
    public long Id { get; set; }
    public long FolderId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MediaPlacement
{
    public long Id { get; set; }
    public long AssetId { get; set; }
    public MediaAsset Asset { get; set; } = null!;
    public long Sequence { get; set; }
    public long? FolderId { get; set; }
    public MediaFolder? Folder { get; set; }
    public DateTime CreatedAt { get; set; }
}
