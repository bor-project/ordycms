using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Api.Content;

public static class SchemaEndpoints
{
    public static void MapSchemaAuthoringApi(this RouteGroupBuilder group)
    {
        group.MapFieldApi();
        group.MapGet("/field-types", (IFieldTypeCatalog catalog) => Results.Ok(catalog.Types));
        group.MapGet("/blueprints", async (string kind, IBlueprintReader reader, CancellationToken token) =>
        {
            var types = await reader.ListAsync(kind, token).ConfigureAwait(false);
            return Results.Ok(types);
        });
        group.MapPost("/blueprints", async (Blueprint blueprint, IBlueprintWriter writer, CancellationToken token) =>
        {
            var schema = await writer.CreateBlueprintAsync(blueprint, token).ConfigureAwait(false);
            var location = Location(schema);
            return Results.Created(location, schema);
        });
        group.MapPost("/blueprints/{publicId:guid}/versions", async (
            Guid publicId,
            CreateBlueprintVersionRequest request,
            IBlueprintWriter writer,
            CancellationToken token) =>
        {
            var schema = await writer.ReviseBlueprintAsync(publicId, request, token).ConfigureAwait(false);
            var location = Location(schema);
            return Results.Created(location, schema);
        });
        group.MapGet("/pages", async (IPageReader reader, CancellationToken token) =>
        {
            var pages = await reader.ListAsync(token).ConfigureAwait(false);
            return Results.Ok(pages);
        });
        group.MapPost("/pages", async (PageDefinition page, IPageWriter writer, CancellationToken token) =>
        {
            var schema = await writer.CreatePageAsync(page, token).ConfigureAwait(false);
            var location = Location(schema);
            return Results.Created(location, schema);
        });
        group.MapPost("/pages/{publicId:guid}/versions", async (
            Guid publicId,
            CreatePageVersionRequest request,
            IPageWriter writer,
            CancellationToken token) =>
        {
            var schema = await writer.RevisePageAsync(publicId, request, token).ConfigureAwait(false);
            var location = Location(schema);
            return Results.Created(location, schema);
        });
        group.MapGet("/sites", async (ISiteReader reader, CancellationToken token) =>
        {
            var sites = await reader.ListAsync(token).ConfigureAwait(false);
            return Results.Ok(sites);
        });
        group.MapPost("/sites", async (SiteDefinition site, ISiteWriter writer, CancellationToken token) =>
        {
            var schema = await writer.CreateSiteAsync(site, token).ConfigureAwait(false);
            var location = Location(schema);
            return Results.Created(location, schema);
        });
        group.MapPost("/sites/{publicId:guid}/versions", async (
            Guid publicId,
            CreateSiteVersionRequest request,
            ISiteWriter writer,
            CancellationToken token) =>
        {
            var schema = await writer.ReviseSiteAsync(publicId, request, token).ConfigureAwait(false);
            var location = Location(schema);
            return Results.Created(location, schema);
        });
        group.MapGet("/sites/{publicId:guid}/instances", async (Guid publicId, ISiteReader reader, CancellationToken token) =>
        {
            var instances = await reader.InstancesAsync(publicId, token).ConfigureAwait(false);
            return Results.Ok(instances);
        });
        group.MapGet("/sites/published", async (string domain, ISiteReader reader, CancellationToken token) =>
        {
            var revision = await reader.PublishedAsync(domain, token).ConfigureAwait(false);
            return Results.Ok(revision);
        });
        group.MapGet("/models/{publicId:guid}/static", async (
            Guid publicId,
            string version,
            string? code,
            bool? includeDrafts,
            IStaticInstanceReader reader,
            CancellationToken token) =>
        {
            var drafts = includeDrafts == true;
            var choices = await reader.ListAsync(publicId, version, code, drafts, token).ConfigureAwait(false);
            return Results.Ok(choices);
        });
        group.MapGet("/items/{publicId:guid}/usages", async (
            Guid publicId,
            IStaticInstanceReader reader,
            CancellationToken token) =>
        {
            var usages = await reader.UsagesAsync(publicId, token).ConfigureAwait(false);
            return Results.Ok(usages);
        });
        group.MapGet("/widgets", async (IWidgetReader reader, CancellationToken token) =>
        {
            var widgets = await reader.ListAsync(token).ConfigureAwait(false);
            return Results.Ok(widgets);
        });
        group.MapGet("/schema-catalog", async (ISchemaReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetCatalogAsync(cancellationToken).ConfigureAwait(false)));
        group.MapGet("/models/{publicId:guid}", async (Guid publicId, ISchemaReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetModelAsync(publicId, cancellationToken).ConfigureAwait(false)));
        group.MapGet("/models/{publicId:guid}/versions/{version}", async (Guid publicId, string version, ISchemaReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetVersionAsync(publicId, version, cancellationToken).ConfigureAwait(false)));
        group.MapPost("/models", async (CreateSchemaRequest request, ISchemaWriter writer, CancellationToken cancellationToken) =>
        {
            var schema = await writer.CreateAsync(request, cancellationToken).ConfigureAwait(false);
            return Results.Created(Location(schema), schema);
        });
        group.MapPost("/models/{publicId:guid}/versions", async (Guid publicId, CreateSchemaVersionRequest request,
            ISchemaWriter writer, CancellationToken cancellationToken) =>
        {
            var schema = await writer.ReviseAsync(publicId, request, cancellationToken).ConfigureAwait(false);
            return Results.Created(Location(schema), schema);
        });
    }

    private static string Location(ModelSchemaDto schema) =>
        $"/api/content/models/{schema.ModelPublicId:D}/versions/{schema.Version}";
}
