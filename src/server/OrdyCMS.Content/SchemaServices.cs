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
        services.AddScoped<SchemaWriter>();
        services.AddScoped<FieldTypeRegistry>();
        services.AddScoped<IFieldTypeCatalog>(provider => provider.GetRequiredService<FieldTypeRegistry>());
        services.AddScoped<IBlueprintWriter>(provider => provider.GetRequiredService<SchemaWriter>());
        services.AddScoped<IBlueprintReader, BlueprintReader>();
        services.AddScoped<ISchemaWriter>(provider => provider.GetRequiredService<SchemaWriter>());
        services.AddScoped<IPageWriter>(provider => provider.GetRequiredService<SchemaWriter>());
        services.AddScoped<IPageReader, PageReader>();
        services.AddScoped<ISiteWriter>(provider => provider.GetRequiredService<SchemaWriter>());
        services.AddScoped<ISiteReader, SiteReader>();
        services.AddScoped<IWidgetReader, WidgetReader>();
        services.AddScoped<IStaticInstanceReader, StaticInstanceReader>();
        services.AddScoped<IFieldReader, FieldReader>();
        services.AddScoped<IFieldWriter, FieldWriter>();
        return services;
    }
}
