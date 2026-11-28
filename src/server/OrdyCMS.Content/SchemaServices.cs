using Microsoft.Extensions.DependencyInjection;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

public interface ISchemaReader
{
    Task<SchemaCatalogDto> GetCatalogAsync(CancellationToken cancellationToken);
    Task<ModelSummaryDto> GetModelAsync(Guid publicId, CancellationToken cancellationToken);
    Task<ModelSchemaDto> GetVersionAsync(Guid publicId, string version, CancellationToken cancellationToken);
}

public interface ISchemaWriter
{
    Task<ModelSchemaDto> CreateAsync(CreateSchemaRequest request, CancellationToken cancellationToken);
    Task<ModelSchemaDto> ReviseAsync(Guid publicId, CreateSchemaVersionRequest request, CancellationToken cancellationToken);
}

public static class SchemaModuleExtensions
{
    public static IServiceCollection AddSchemaAuthoring(this IServiceCollection services)
    {
        services.AddScoped<ISchemaReader, SchemaReader>();
        services.AddScoped<ISchemaWriter, SchemaWriter>();
        return services;
    }
}
