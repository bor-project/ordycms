namespace OrdyCMS.Data.Media;

public sealed class MediaAsset
{
    public long Id { get; set; }
    public Guid PublicId { get; set; }
    public List<MediaRevision> Revisions { get; } = [];
    public List<MediaPublication> Publications { get; } = [];
    public MediaRemoval? Removal { get; set; }
    public List<MediaPlacement> Placements { get; } = [];
}

public sealed class MediaBlob
{
    public long Id { get; set; }
    public Guid StorageKey { get; set; }
    public required byte[] Sha256 { get; set; }
    public required string FileName { get; set; }
    public required string MimeType { get; set; }
    public required string Kind { get; set; }
    public long Size { get; set; }
}

public sealed class MediaRevision
{
    public long Id { get; set; }
    public long AssetId { get; set; }
    public MediaAsset Asset { get; set; } = null!;
    public long BlobId { get; set; }
    public MediaBlob Blob { get; set; } = null!;
    public long Version { get; set; }
    public required string Name { get; set; }
    public required string Alt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MediaPublication
{
    public long Id { get; set; }
    public long AssetId { get; set; }
    public long Sequence { get; set; }
    public long? Version { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MediaRemoval
{
    public long Id { get; set; }
    public long AssetId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MediaReference
{
    public long Id { get; set; }
    public long AssetId { get; set; }
    public MediaAsset Asset { get; set; } = null!;
    public long ContentRevisionId { get; set; }
    public required string Field { get; set; }
    public int? MaxSizeMb { get; set; }
    public List<MediaReferenceKind> Kinds { get; } = [];
}

public sealed class MediaReferenceKind
{
    public long Id { get; set; }
    public long ReferenceId { get; set; }
    public required string Kind { get; set; }
}
