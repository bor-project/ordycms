using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

public interface ISiteWriter
{
    Task<ModelSchemaDto> CreateSiteAsync(SiteDefinition site, CancellationToken token);

    Task<ModelSchemaDto> ReviseSiteAsync(
        Guid publicId,
        CreateSiteVersionRequest request,
        CancellationToken token);
}
