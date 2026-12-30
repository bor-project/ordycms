using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Api.Content;

public static class ContentEndpoints
{
    public static IServiceCollection AddContentApi(this IServiceCollection services)
    {
        services.AddOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>()
            .Configure<IOptions<ContentOptions>>((json, content) =>
            {
                json.SerializerOptions.MaxDepth = checked(content.Value.MaxDepth * 2 + 32);
            });
        return services;
    }

    public static IApplicationBuilder UseContentApiLimits(this IApplicationBuilder app)
    {
        return app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/content"), branch =>
        {
            branch.UseStatusCodePages(async status =>
            {
                await Results.Problem(statusCode: status.HttpContext.Response.StatusCode)
                    .ExecuteAsync(status.HttpContext).ConfigureAwait(false);
            });
            branch.Use(async (context, next) =>
            {
                var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
                if (feature is { IsReadOnly: false })
                {
                    feature.MaxRequestBodySize = context.RequestServices.GetRequiredService<IOptions<ContentOptions>>().Value.MaxRequestBytes;
                }
                await next(context).ConfigureAwait(false);
            });
        });
    }

    public static RouteGroupBuilder MapContentApi(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/content");
        group.AddEndpointFilter<ContentErrorFilter>();

        group.MapGet("/models", async (IContentReader reader, CancellationToken cancellationToken, string? after = null, int limit = 50) =>
            Results.Ok(await reader.ListModelsAsync(after, limit, cancellationToken).ConfigureAwait(false)));
        group.MapGet("/models/{publicId:guid}/versions", async (Guid publicId, IContentReader reader, CancellationToken cancellationToken, string? before = null, int limit = 50) =>
            Results.Ok(await reader.ListModelVersionsAsync(publicId, before, limit, cancellationToken).ConfigureAwait(false)));
        group.MapGet("/model-versions/{id}/shared-areas", async (string id, IContentReader reader, CancellationToken token) =>
        {
            var areas = await reader.ListSharedAreasAsync(id, token).ConfigureAwait(false);
            return Results.Ok(areas);
        });
        group.MapGet("/model-versions/{id}", async (string id, IContentReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetModelVersionAsync(id, cancellationToken).ConfigureAwait(false)));
        group.MapPost("/models/{publicId:guid}/activations", async (Guid publicId, ActivationRequest request, IContentWriter writer, CancellationToken cancellationToken) =>
            Results.Ok(await writer.ActivateModelAsync(publicId, request, cancellationToken).ConfigureAwait(false)));

        group.MapGet("/items", async (
            IContentReader reader,
            CancellationToken cancellationToken,
            string? after = null,
            int limit = 50,
            bool sitesOnly = false) =>
        {
            var items = await reader.ListItemsAsync(after, limit, cancellationToken, sitesOnly).ConfigureAwait(false);
            return Results.Ok(items);
        });
        group.MapGet("/items/{publicId:guid}", async (Guid publicId, IContentReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetItemAsync(publicId, cancellationToken).ConfigureAwait(false)));
        group.MapPost("/items", async (CreateContentRequest request, IContentWriter writer, CancellationToken cancellationToken) =>
        {
            var revision = await writer.CreateAsync(request, cancellationToken).ConfigureAwait(false);
            return Results.Created(RevisionLocation(revision), revision);
        });
        group.MapGet("/items/{publicId:guid}/revisions", async (Guid publicId, IContentReader reader, CancellationToken cancellationToken, string? before = null, int limit = 50) =>
            Results.Ok(await reader.ListRevisionsAsync(publicId, before, limit, cancellationToken).ConfigureAwait(false)));
        group.MapGet("/items/{publicId:guid}/revisions/{version}", async (Guid publicId, string version, IContentReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetRevisionAsync(publicId, version, cancellationToken).ConfigureAwait(false)));
        group.MapPost("/items/{publicId:guid}/revisions", async (Guid publicId, CreateRevisionRequest request, IContentWriter writer, CancellationToken cancellationToken) =>
        {
            var revision = await writer.ReviseAsync(publicId, request, cancellationToken).ConfigureAwait(false);
            return Results.Created(RevisionLocation(revision), revision);
        });
        group.MapGet("/items/{publicId:guid}/values", async (Guid publicId, string ids, IContentReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetValuesAsync(publicId, ids.Split(',', StringSplitOptions.TrimEntries), cancellationToken).ConfigureAwait(false)));
        group.MapPost("/items/{publicId:guid}/activations", async (Guid publicId, ActivationRequest request, IContentWriter writer, CancellationToken cancellationToken) =>
            Results.Ok(await writer.ActivateContentAsync(publicId, request, cancellationToken).ConfigureAwait(false)));
        group.MapPost("/items/{publicId:guid}/removals", async (
            Guid publicId,
            RemoveContentRequest request,
            IContentRemovalWriter writer,
            CancellationToken token) =>
        {
            await writer.RemoveAsync(publicId, request, token).ConfigureAwait(false);
            return Results.NoContent();
        });
        group.MapSchemaAuthoringApi();
        return group;
    }

    private static string RevisionLocation(ContentRevisionDto revision) =>
        $"/api/content/items/{revision.ContentPublicId:D}/revisions/{revision.Version}";
}

internal sealed class ContentErrorFilter : IEndpointFilter
{
    private readonly ILogger<ContentErrorFilter> _logger;

    /// <summary>
    /// ctor
    /// </summary>
    public ContentErrorFilter(ILogger<ContentErrorFilter> logger)
    {
        _logger = logger;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context).ConfigureAwait(false);
        }
        catch (ContentRequestException exception)
        {
            var status = exception.Error switch
            {
                ContentError.InvalidRequest => StatusCodes.Status400BadRequest,
                ContentError.NotFound => StatusCodes.Status404NotFound,
                ContentError.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status500InternalServerError
            };
            _logger.LogWarning(exception, "Content request failed for {Path}", context.HttpContext.Request.Path);
            return Results.Problem(statusCode: status, title: exception.Message);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.UniqueViolation })
        {
            var conflict = exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
            _logger.LogWarning(exception, "Content validation failed for {Path}", context.HttpContext.Request.Path);
            return Results.Problem(statusCode: conflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                title: conflict ? "The content operation conflicts with an existing version." : "Content does not satisfy the selected schema.");
        }
        catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.UniqueViolation)
        {
            var conflict = exception.SqlState == PostgresErrorCodes.UniqueViolation;
            _logger.LogWarning(exception, "Content validation failed for {Path}", context.HttpContext.Request.Path);
            return Results.Problem(statusCode: conflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                title: conflict ? "The content operation conflicts with an existing version." : "Content does not satisfy the selected schema.");
        }
    }
}
