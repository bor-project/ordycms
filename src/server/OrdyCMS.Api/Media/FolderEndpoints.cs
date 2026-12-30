using OrdyCMS.Media;

namespace OrdyCMS.Api.Media;

internal static class FolderEndpoints
{
    internal static void MapMediaFolders(this RouteGroupBuilder group)
    {
        group.MapGet("/folders", async (IMediaFolders folders, CancellationToken token) =>
        {
            var result = await folders.ListAsync(token).ConfigureAwait(false);
            return Results.Ok(result);
        });
        group.MapPost("/folders", async (
            SaveFolder input,
            IMediaFolders folders,
            CancellationToken token) =>
        {
            var result = await folders.SaveAsync(null, input, token).ConfigureAwait(false);
            var location = $"/api/media?folder={result.PublicId:D}";
            return Results.Created(location, result);
        });
        group.MapPost("/folders/{id:guid}/versions", async (
            Guid id,
            SaveFolder input,
            IMediaFolders folders,
            CancellationToken token) =>
        {
            var result = await folders.SaveAsync(id, input, token).ConfigureAwait(false);
            return Results.Ok(result);
        });
        group.MapPost("/folders/{id:guid}/removals", async (
            Guid id,
            RemoveFolder input,
            IMediaFolders folders,
            CancellationToken token) =>
        {
            await folders.RemoveAsync(id, input, token).ConfigureAwait(false);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/placements", async (
            Guid id,
            MoveMedia input,
            IMediaFolders folders,
            CancellationToken token) =>
        {
            await folders.MoveAsync(id, input, token).ConfigureAwait(false);
            return Results.NoContent();
        });
    }
}
