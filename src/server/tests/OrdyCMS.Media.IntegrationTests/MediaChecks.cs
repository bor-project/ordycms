using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Media;
using static System.Net.HttpStatusCode;

internal sealed partial class MediaChecks
{
    private readonly HttpClient _client;
    private readonly CancellationToken _token;
    private const string Api = "/api/media";
    private const string Items = "/api/content/items";

    /// <summary>
    /// ctor
    /// </summary>
    internal MediaChecks(HttpClient client, CancellationToken token)
    {
        _client = client;
        _token = token;
    }

    internal async Task RunAsync()
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        var pdf = "%PDF-1.7\n%%EOF"u8.ToArray();
        using var invalid = Upload("image.png", pdf);
        await ExpectAsync(Api, invalid, BadRequest).ConfigureAwait(false);
        using var photo = Upload("Фото.png", png);
        var first = await CreateAsync(photo).ConfigureAwait(false);
        var path = $"{Api}/{first.PublicId:D}";
        var file = path + "/file";
        var publish = path + "/publication";
        var history = path + "/versions";
        var removals = path + "/removals";
        var usages = path + "/usages";
        await ExpectAsync(file, null, NotFound).ConfigureAwait(false);
        var preview = await _client.GetByteArrayAsync(first.Url, _token).ConfigureAwait(false);
        var draftOk = first.Version == "1" && first.Sequence == "0" && preview.SequenceEqual(png);
        Check(draftOk, "Draft preview");
        var selection = new PublishMedia("1", "0");
        var published = await PostAsync<MediaInfo>(publish, selection, OK).ConfigureAwait(false);
        Check(published.PublishedVersion == "1", "Publication");
        await ExpectAsync(publish, selection, Conflict).ConfigureAwait(false);
        await CheckFileAsync(file, png).ConfigureAwait(false);
        using var range = new HttpRequestMessage(HttpMethod.Get, file);
        range.Headers.Range = new RangeHeaderValue(1, 7);
        using var part = await _client.SendAsync(range, _token).ConfigureAwait(false);
        var bytes = await part.Content.ReadAsByteArrayAsync(_token).ConfigureAwait(false);
        var expectedRange = png[1..8];
        var rangeOk = part.StatusCode == PartialContent && bytes.SequenceEqual(expectedRange);
        Check(rangeOk, "Byte range");
        var withdrawn = new PublishMedia(null, "1");
        await ExpectAsync(publish, withdrawn, OK).ConfigureAwait(false);
        await ExpectAsync(file, null, NotFound).ConfigureAwait(false);
        var restore = new PublishMedia("1", "2");
        await ExpectAsync(publish, restore, OK).ConfigureAwait(false);

        using var metadata = Upload(null, null, "1");
        var changed = await PostAsync<MediaInfo>(history, metadata, Created).ConfigureAwait(false);
        Check(changed.Name == "Updated" && changed.PublishedVersion == "1", "Metadata draft");
        using var stale = Upload("new.png", png, "1");
        await ExpectAsync(history, stale, Conflict).ConfigureAwait(false);
        var page = await GetAsync<MediaPage>(Api + "?kind=image&search=Updated&limit=1").ConfigureAwait(false);
        Check(page.Items.Length == 1 && page.Items[0].Version == "2", "Search");
        var live = await GetAsync<MediaInfo>(path + "/published").ConfigureAwait(false);
        Check(live.Version == "1" && live.Url == file, "Headless URL");
        var versions = await GetAsync<MediaInfo[]>(history).ConfigureAwait(false);
        Check(versions.Length == 2 && versions[1].Name == "Фото", "Immutable history");
        Console.WriteLine("PASS preview, upload, publish, range, cached withdrawal, concurrency, versions and search");

        using var other = Upload("news.pdf", pdf);
        var document = await CreateAsync(other).ConfigureAwait(false);
        var pdfPreview = document.Url + "?width=16";
        await ExpectAsync(pdfPreview, null, BadRequest).ConfigureAwait(false);
        var publishPdf = $"{Api}/{document.PublicId:D}/publication";
        await ExpectAsync(publishPdf, selection, OK).ConfigureAwait(false);
        using var copy = Upload("second.png", png);
        var second = await CreateAsync(copy).ConfigureAwait(false);
        var secondPath = $"{Api}/{second.PublicId:D}";
        var largeBytes = new byte[1_048_577];
        png.CopyTo(largeBytes, 0);
        using var largeUpload = Upload("large.png", largeBytes);
        var large = await CreateAsync(largeUpload).ConfigureAwait(false);
        var publishLarge = $"{Api}/{large.PublicId:D}/publication";
        await ExpectAsync(publishLarge, selection, OK).ConfigureAwait(false);
        var restricted = await GetAsync<MediaPage>(Api + "?publishedOnly=true&kind=image,video&maxSizeMb=1&search=large").ConfigureAwait(false);
        Check(restricted.Items.Length == 0, "Filter file size before pagination");
        var owner = await BindAsync(first.PublicId, document.PublicId, second.PublicId, large.PublicId).ConfigureAwait(false);
        var links = await GetAsync<MediaUsage[]>(usages).ConfigureAwait(false);
        Check(links.Length == 1 && links[0].PublicId == owner, "Content links");

        using var replacement = Upload("replace.pdf", pdf, "2");
        await ExpectAsync(history, replacement, Created).ConfigureAwait(false);
        var changeFormat = new PublishMedia("3", "3");
        await ExpectAsync(publish, changeFormat, BadRequest).ConfigureAwait(false);
        var unpublish = new PublishMedia(null, "3");
        await ExpectAsync(publish, unpublish, Conflict).ConfigureAwait(false);
        var remove = new RemoveMedia("3", "3");
        await ExpectAsync(removals, remove, Conflict).ConfigureAwait(false);
        await ReplaceAsync(owner, second.PublicId, document.PublicId).ConfigureAwait(false);
        await ExpectAsync(removals, remove, Conflict).ConfigureAwait(false);
        var next = new ActivationRequest("2", "1");
        var activations = $"{Items}/{owner:D}/activations";
        await ExpectAsync(activations, next, OK).ConfigureAwait(false);
        var detached = await GetAsync<MediaUsage[]>(usages).ConfigureAwait(false);
        Check(detached.Length == 0, "Historical reference no longer active");
        await ExpectAsync(publish, changeFormat, OK).ConfigureAwait(false);
        await CheckFileAsync(file, pdf).ConfigureAwait(false);
        var detach = new RemoveMedia("3", "4");
        await ExpectAsync(removals, detach, NoContent).ConfigureAwait(false);
        await ExpectAsync(file, null, NotFound).ConfigureAwait(false);
        await ExpectAsync(first.Url, null, NotFound).ConfigureAwait(false);
        var original = new ActivationRequest("1", "2");
        await ExpectAsync(activations, original, BadRequest).ConfigureAwait(false);
        var ownerRemoval = new RemoveContentRequest("2", "2");
        var ownerPath = $"{Items}/{owner:D}/removals";
        await ExpectAsync(ownerPath, ownerRemoval, NoContent).ConfigureAwait(false);
        var secondUsage = await GetAsync<MediaUsage[]>(secondPath + "/usages").ConfigureAwait(false);
        Check(secondUsage.Length == 0, "Deleted content no longer references media");
        await RaceAsync(secondPath).ConfigureAwait(false);
        Console.WriteLine("PASS media constraints, real content transactions, usage protection, replacement and removal");
        await CheckImageVariantsAsync().ConfigureAwait(false);
        await CheckFoldersAsync(png, document.PublicId, large.PublicId).ConfigureAwait(false);
    }

    private async Task RaceAsync(string path)
    {
        var url = path + "/versions";
        using var left = Upload(null, null, "1");
        using var right = Upload(null, null, "1");
        var a = _client.PostAsync(url, left, _token);
        var b = _client.PostAsync(url, right, _token);
        var replies = await Task.WhenAll(a, b).ConfigureAwait(false);
        using var first = replies[0];
        using var second = replies[1];
        var statuses = replies.Select(response => response.StatusCode).ToHashSet();
        var conflict = statuses.SetEquals([Created, Conflict]);
        Check(conflict, "Concurrent media revisions");
    }

    private async Task ReplaceAsync(
        Guid owner,
        Guid newCover,
        Guid document)
    {
        var cover = new ContentValueInput { Value = JsonSerializer.SerializeToElement(newCover) };
        var pdf = new ContentValueInput { Value = JsonSerializer.SerializeToElement(document) };
        var gallery = new ContentValueInput { Items = [pdf] };
        var photo = new ContentReplacement("/cover", cover);
        var album = new ContentReplacement("/gallery", gallery);
        var request = new CreateRevisionRequest("1", "1", [photo, album]);
        var path = $"{Items}/{owner:D}/revisions";
        await ExpectAsync(path, request, Created).ConfigureAwait(false);
    }

    private async Task<Guid> BindAsync(
        Guid image,
        Guid document,
        Guid draft,
        Guid large)
    {
        var suffix = Guid.NewGuid();
        var code = $"media_{suffix:N}";
        var cover = new FieldDefinition
        {
            Code = "cover", Name = "Обложка", Kind = "media", MediaTypes = ["image"], Required = true, MaxSizeMb = "1"
        };
        var gallery = new FieldDefinition
        {
            Code = "gallery", Name = "Галерея", Kind = "media", Many = true, ManyMin = "1", ManyMax = "2", MediaTypes = []
        };
        var blueprint = new Blueprint("widget", code, "Photo", [cover, gallery], [], [], 0, 0);
        var schema = await PostAsync<ModelSchemaDto>("/api/content/blueprints", blueprint, Created).ConfigureAwait(false);
        var type = schema.Types.Single(row => row.Code == code);
        var picture = new ContentValueInput { Value = JsonSerializer.SerializeToElement(image) };
        var pdf = new ContentValueInput { Value = JsonSerializer.SerializeToElement(document) };
        var values = new Dictionary<string, ContentValueInput>
        {
            ["cover"] = pdf,
            ["gallery"] = new() { Items = [picture, pdf] }
        };
        var root = new ContentValueInput { Properties = values };
        var request = new CreateContentRequest(schema.Id, type.Id, root);
        await ExpectAsync(Items, request, BadRequest).ConfigureAwait(false);
        values["cover"] = new ContentValueInput { Value = JsonSerializer.SerializeToElement(large) };
        await ExpectAsync(Items, request, BadRequest).ConfigureAwait(false);
        values["cover"] = new ContentValueInput { Value = JsonSerializer.SerializeToElement(draft) };
        await ExpectAsync(Items, request, BadRequest).ConfigureAwait(false);
        var select = new PublishMedia("1", "0");
        var publishDraft = $"{Api}/{draft:D}/publication";
        await ExpectAsync(publishDraft, select, OK).ConfigureAwait(false);
        values["cover"] = picture;
        var item = await PostAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        var publish = new ActivationRequest("1", "0");
        var path = $"{Items}/{item.ContentPublicId:D}/activations";
        await ExpectAsync(path, publish, OK).ConfigureAwait(false);
        return item.ContentPublicId;
    }

    private static MultipartFormDataContent Upload(string? name, byte[]? bytes, string? basis = null)
    {
        var body = new MultipartFormDataContent();
        if (bytes is not null && name is not null)
        {
            var content = new ByteArrayContent(bytes);
            body.Add(content, "file", name);
        }
        if (basis is not null)
        {
            var version = new StringContent(basis);
            var expected = new StringContent(basis);
            var title = new StringContent("Updated");
            body.Add(version, "baseVersion");
            body.Add(expected, "expectedLatestVersion");
            body.Add(title, "name");
        }
        return body;
    }

    private async Task CheckFileAsync(string path, byte[] expected)
    {
        var actual = await _client.GetByteArrayAsync(path, _token).ConfigureAwait(false);
        var equal = expected.SequenceEqual(actual);
        Check(equal, "Published bytes");
    }

    private async Task<MediaInfo> CreateAsync(MultipartFormDataContent upload) =>
        await PostAsync<MediaInfo>(Api, upload, Created).ConfigureAwait(false);

    private async Task<T> GetAsync<T>(string path) =>
        await PostAsync<T>(path, null, OK).ConfigureAwait(false);

    private async Task<T> PostAsync<T>(
        string path,
        object? body,
        HttpStatusCode expected)
    {
        var json = await ExpectAsync(path, body, expected).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) ?? throw new InvalidOperationException(path);
    }

    private async Task<string> ExpectAsync(
        string path,
        object? body,
        HttpStatusCode expected)
    {
        using var response = body switch
        {
            null => await _client.GetAsync(path, _token).ConfigureAwait(false),
            HttpContent data => await _client.PostAsync(path, data, _token).ConfigureAwait(false),
            _ => await _client.PostAsJsonAsync(path, body, _token).ConfigureAwait(false)
        };
        var text = await response.Content.ReadAsStringAsync(_token).ConfigureAwait(false);
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException($"{path}: expected {expected}, received {response.StatusCode}. {text}");
        }
        return text;
    }

    private static void Check(bool success, string scenario)
    {
        if (!success)
        {
            throw new InvalidOperationException(scenario);
        }
    }
}
