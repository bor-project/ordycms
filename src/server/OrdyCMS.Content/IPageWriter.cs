using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

public interface IPageWriter
{
    Task<ModelSchemaDto> CreatePageAsync(PageDefinition page, CancellationToken token);

    Task<ModelSchemaDto> RevisePageAsync(
        Guid publicId,
        CreatePageVersionRequest request,
        CancellationToken token);
}
