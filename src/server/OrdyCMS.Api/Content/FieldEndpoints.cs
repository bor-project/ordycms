using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Api.Content;

internal static class FieldEndpoints
{
    public static void MapFieldApi(this RouteGroupBuilder group)
    {
        var fields = group.MapGroup("/fields");
        fields.MapGet("", async (IFieldReader reader, CancellationToken token) =>
        {
            var results = await reader.ListAsync(token).ConfigureAwait(false);
            return Results.Ok(results);
        });
        fields.MapGet("/static-items", async (string target, IFieldReader reader, CancellationToken token) =>
        {
            var items = await reader.StaticItemsAsync(target, token).ConfigureAwait(false);
            return Results.Ok(items);
        });
        fields.MapGet("/targets", async (IFieldReader reader, CancellationToken token) =>
        {
            var targets = await reader.TargetsAsync(token).ConfigureAwait(false);
            return Results.Ok(targets);
        });
        fields.MapGet("/{publicId:guid}/versions", async (Guid publicId, IFieldReader reader, CancellationToken token) =>
        {
            var versions = await reader.VersionsAsync(publicId, token).ConfigureAwait(false);
            return Results.Ok(versions);
        });
        fields.MapGet("/{publicId:guid}/usages", async (Guid publicId, IFieldReader reader, CancellationToken token) =>
        {
            var usages = await reader.UsagesAsync(publicId, token).ConfigureAwait(false);
            return Results.Ok(usages);
        });
        fields.MapPost("", async (FieldDefinition definition, IFieldWriter writer, CancellationToken token) =>
        {
            var result = await writer.CreateAsync(definition, token).ConfigureAwait(false);
            var location = $"/api/content/fields/{result.PublicId:D}/versions";
            return Results.Created(location, result);
        });
        fields.MapPost("/{publicId:guid}/versions", async (
            Guid publicId,
            CreateFieldVersionRequest request,
            IFieldWriter writer,
            CancellationToken token) =>
        {
            var result = await writer.ReviseAsync(publicId, request, token).ConfigureAwait(false);
            var location = $"/api/content/fields/{publicId:D}/versions";
            return Results.Created(location, result);
        });
        fields.MapPost("/{publicId:guid}/activations", async (
            Guid publicId,
            ActivationRequest request,
            IFieldWriter writer,
            CancellationToken token) =>
        {
            var result = await writer.ActivateAsync(publicId, request, token).ConfigureAwait(false);
            return Results.Ok(result);
        });
    }
}
