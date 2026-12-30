using System.Globalization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;
using OrdyCMS.Api.Content;
using OrdyCMS.Content;
using OrdyCMS.Media;

namespace OrdyCMS.Api.Media;

public static class MediaEndpoints
{
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    public static RouteGroupBuilder MapMediaApi(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/media");
        group.AddEndpointFilter<ContentErrorFilter>();
        group.MapMediaFolders();
        group.MapGet("/", async (
            IMediaReader reader,
            CancellationToken token,
            string? search = null,
            string? kind = null,
            string? folder = null,
            int? maxSizeMb = null,
            bool publishedOnly = false,
            int offset = 0,
            int limit = 48) =>
        {
            var page = await reader.ListAsync(search, kind, maxSizeMb, publishedOnly, folder, offset, limit, token).ConfigureAwait(false);
            return Results.Ok(page);
        });
        group.MapGet("/{publicId:guid}", async (
            Guid publicId,
            string? version,
            IMediaReader reader,
            CancellationToken token) =>
        {
            var file = await reader.GetAsync(publicId, version, false, token).ConfigureAwait(false);
            return Results.Ok(file);
        });
        group.MapGet("/{publicId:guid}/published", async (
            Guid publicId,
            IMediaReader reader,
            CancellationToken token) =>
        {
            var file = await reader.GetAsync(publicId, null, true, token).ConfigureAwait(false);
            return Results.Ok(file);
        });
        group.MapGet("/{publicId:guid}/versions", async (
            Guid publicId,
            IMediaReader reader,
            CancellationToken token) =>
        {
            var versions = await reader.VersionsAsync(publicId, token).ConfigureAwait(false);
            return Results.Ok(versions);
        });
        group.MapGet("/{publicId:guid}/usages", async (
            Guid publicId,
            IMediaReader reader,
            CancellationToken token) =>
        {
            var usages = await reader.UsagesAsync(publicId, token).ConfigureAwait(false);
            return Results.Ok(usages);
        });
        group.MapMethods("/{publicId:guid}/file", ReadMethods, (
            Guid publicId,
            HttpContext context,
            IMediaReader reader,
            CancellationToken token) => SendAsync(publicId, null, context, reader, token));
        group.MapMethods("/{publicId:guid}/versions/{version}/preview", ReadMethods, (
            Guid publicId,
            string version,
            HttpContext context,
            IMediaReader reader,
            CancellationToken token) => SendAsync(publicId, version, context, reader, token));

        group.MapPost("/", (
            HttpRequest request,
            IMediaWriter writer,
            ILoggerFactory loggers,
            CancellationToken token) => UploadAsync(null, request, writer, loggers, token));
        group.MapPost("/{publicId:guid}/versions", (
            Guid publicId,
            HttpRequest request,
            IMediaWriter writer,
            ILoggerFactory loggers,
            CancellationToken token) => UploadAsync(publicId, request, writer, loggers, token));
        group.MapPost("/{publicId:guid}/publication", async (
            Guid publicId,
            PublishMedia input,
            IMediaWriter writer,
            CancellationToken token) =>
        {
            var result = await writer.PublishAsync(publicId, input, token).ConfigureAwait(false);
            return Results.Ok(result);
        });
        group.MapPost("/{publicId:guid}/removals", async (
            Guid publicId,
            RemoveMedia input,
            IMediaWriter writer,
            CancellationToken token) =>
        {
            await writer.RemoveAsync(publicId, input, token).ConfigureAwait(false);
            return Results.NoContent();
        });
        return group;
    }

    private static async Task<IResult> SendAsync(
        Guid publicId,
        string? previewVersion,
        HttpContext context,
        IMediaReader reader,
        CancellationToken token)
    {
        var variant = ReadVariant(context.Request.Query);
        var file = await reader.OpenAsync(publicId, previewVersion, variant, token).ConfigureAwait(false);
        var response = context.Response;
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = "private, no-cache";
        response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        var value = $"\"{file.Key:N}\"";
        var tag = new EntityTagHeaderValue(value);
        var attachment = file.MimeType == "application/pdf" ? file.Name : null;
        return Results.File(file.Source, file.MimeType, attachment, entityTag: tag, enableRangeProcessing: true);
    }

    private static ImageVariant? ReadVariant(IQueryCollection query)
    {
        if (!query.ContainsKey("width") && !query.ContainsKey("format") && !query.ContainsKey("quality"))
        {
            return null;
        }
        var width = Parameter("width", 0);
        var quality = Parameter("quality", 82);
        var format = query.TryGetValue("format", out var value) ? value.ToString() : "webp";
        return ImageVariant.Create(width, format, quality);

        int Parameter(string name, int fallback)
        {
            if (!query.TryGetValue(name, out var values))
            {
                return fallback;
            }
            var input = values.ToString();
            return int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        }
    }

    private static async Task<IResult> UploadAsync(
        Guid? publicId,
        HttpRequest request,
        IMediaWriter writer,
        ILoggerFactory loggers,
        CancellationToken token)
    {
        const int requestLimit = 21 * 1024 * 1024;
        var feature = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = requestLimit;
        }
        if (!request.HasFormContentType || request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) != true)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите файл для загрузки.");
        }
        if (request.ContentLength > requestLimit)
        {
            return Results.Problem(statusCode: 413, title: "Файл слишком большой. Выберите файл до 20 МиБ.");
        }
        var limits = new FormOptions
        {
            MultipartBodyLengthLimit = requestLimit,
            ValueCountLimit = 8,
            ValueLengthLimit = 4096
        };
        var form = await ReadFormAsync(request, limits, loggers, token).ConfigureAwait(false);
        var file = form.Files.GetFile("file");
        if (form.Files.Count > 1 || form.Files.Count != 0 && file is null)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите один файл для загрузки.");
        }

        var folderId = ReadFolder(form);
        await using var stream = file?.OpenReadStream();
        var input = new MediaUpload(stream, file?.FileName, form["name"], form["alt"],
            form["baseVersion"], form["expectedLatestVersion"], folderId);
        var result = await writer.SaveAsync(publicId, input, token).ConfigureAwait(false);
        var location = $"/api/media/{result.PublicId:D}?version={result.Version}";
        return Results.Created(location, result);
    }

    private static Guid? ReadFolder(IFormCollection form)
    {
        if (!form.TryGetValue("folderId", out var value))
        {
            return null;
        }
        var input = value.ToString();
        if (!Guid.TryParse(input, out var folderId))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите папку заново.");
        }
        return folderId;
    }

    private static async Task<IFormCollection> ReadFormAsync(
        HttpRequest request,
        FormOptions limits,
        ILoggerFactory loggers,
        CancellationToken token)
    {
        try
        {
            return await request.ReadFormAsync(limits, token).ConfigureAwait(false);
        }
        catch (InvalidDataException exception)
        {
            var logger = loggers.CreateLogger("Media");
            logger.LogWarning(exception, "Invalid media upload");
            throw new ContentRequestException(ContentError.InvalidRequest, "Не удалось прочитать файл. Выберите файл до 20 МиБ.");
        }
    }
}
