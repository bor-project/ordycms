namespace OrdyCMS.Media;

public sealed record FolderInfo(Guid PublicId, Guid? ParentId, string Name, string Version);

public sealed record SaveFolder(string? Name, Guid? ParentId, string? ExpectedVersion);

public sealed record RemoveFolder(string? ExpectedVersion);

public sealed record MoveMedia(Guid? FolderId, string? ExpectedPlacement);

public interface IMediaFolders
{
    Task<FolderInfo[]> ListAsync(CancellationToken token);

    Task<FolderInfo> SaveAsync(Guid? id, SaveFolder input, CancellationToken token);

    Task RemoveAsync(Guid id, RemoveFolder input, CancellationToken token);

    Task MoveAsync(Guid id, MoveMedia input, CancellationToken token);
}
