using System.Net.Http.Headers;
using ImageMagick;
using OrdyCMS.Media;
using static System.Net.HttpStatusCode;

internal sealed partial class MediaChecks
{
    private async Task CheckImageVariantsAsync()
    {
        const string query = "?width=16&format=webp&quality=82";
        var teal = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAACAAAAAQCAIAAAD4YuoOAAAAHElEQVR4nGNgmNNCWzRqwagFoxaMWjBqwVCwAABkT0Afu2dTYQAAAABJRU5ErkJggg==");
        var orange = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAACAAAAAQCAIAAAD4YuoOAAAAHklEQVR4nGP478RAU0Rb00ctGLVg1IJRC0YtoBICAIY0gh/ZSLS3AAAAAElFTkSuQmCC");
        using var upload = Upload("teal.png", teal);
        var first = await CreateAsync(upload).ConfigureAwait(false);
        var path = $"{Api}/{first.PublicId:D}";
        var publication = path + "/publication";
        var history = path + "/versions";
        var file = path + "/file";
        var published = file + query;
        var preview = first.Url + "?width=16";
        var draft = await ReadImageAsync(preview, "image/webp", 16).ConfigureAwait(false);
        await ExpectAsync(published, null, NotFound).ConfigureAwait(false);
        var select = new PublishMedia("1", "0");
        await ExpectAsync(publication, select, OK).ConfigureAwait(false);
        var live = await ReadImageAsync(published, "image/webp", 16).ConfigureAwait(false);
        var same = draft.Tag.Equals(live.Tag) && draft.Bytes.SequenceEqual(live.Bytes);
        Check(same, "Default preview parameters match the published variant");
        var source = await ReadImageAsync(file, "image/png", 32).ConfigureAwait(false);
        var intact = !source.Tag.Equals(live.Tag) && source.Bytes.SequenceEqual(teal);
        Check(intact, "Generating an image variant preserves the original");
        await CheckParametersAsync(file, live.Tag).ConfigureAwait(false);

        using var copy = Upload("copy.png", teal);
        var duplicate = await CreateAsync(copy).ConfigureAwait(false);
        var duplicatePreview = duplicate.Url + query;
        var shared = await ReadImageAsync(duplicatePreview, "image/webp", 16).ConfigureAwait(false);
        var sharedTag = shared.Tag.Equals(live.Tag);
        Check(sharedTag, "The same image content has the same variant ETag across uploads");

        using var metadata = Upload(null, null, "1");
        var second = await PostAsync<MediaInfo>(history, metadata, Created).ConfigureAwait(false);
        var renamed = second.Url + query;
        var reused = await ReadImageAsync(renamed, "image/webp", 16).ConfigureAwait(false);
        var retained = reused.Tag.Equals(live.Tag);
        Check(retained, "Renaming a file preserves the variant ETag");
        using var replace = Upload("orange.png", orange, "2");
        var third = await PostAsync<MediaInfo>(history, replace, Created).ConfigureAwait(false);
        var next = third.Url + query;
        var changed = await ReadImageAsync(next, "image/webp", 16).ConfigureAwait(false);
        var distinct = !changed.Tag.Equals(live.Tag) && !changed.Bytes.SequenceEqual(live.Bytes);
        Check(distinct, "A new source image produces a different variant");
        await CheckFileAsync(published, live.Bytes).ConfigureAwait(false);
        var promote = new PublishMedia("3", "1");
        await ExpectAsync(publication, promote, OK).ConfigureAwait(false);
        await CheckFileAsync(published, changed.Bytes).ConfigureAwait(false);
        await CheckFileAsync(file, orange).ConfigureAwait(false);
        await CheckFileAsync(preview, draft.Bytes).ConfigureAwait(false);
        await CheckFileAsync(first.Url, teal).ConfigureAwait(false);
        var versions = await GetAsync<MediaInfo[]>(history).ConfigureAwait(false);
        Check(versions.Length == 3, "Image requests do not create media versions");

        var withdraw = new PublishMedia(null, "2");
        await ExpectAsync(publication, withdraw, OK).ConfigureAwait(false);
        using var conditional = new HttpRequestMessage(HttpMethod.Get, published);
        conditional.Headers.IfNoneMatch.Add(changed.Tag);
        using var hidden = await _client.SendAsync(conditional, _token).ConfigureAwait(false);
        Check(hidden.StatusCode == NotFound, "Withdrawing a file takes precedence over a cached ETag");
        var removals = path + "/removals";
        var remove = new RemoveMedia("3", "3");
        await ExpectAsync(removals, remove, NoContent).ConfigureAwait(false);
        await ExpectAsync(preview, null, NotFound).ConfigureAwait(false);
        await ExpectAsync(next, null, NotFound).ConfigureAwait(false);
        Console.WriteLine("PASS image formats, dimensions, originals, ETags, preview, publication and removal");
    }

    private async Task CheckParametersAsync(string file, EntityTagHeaderValue tag)
    {
        var smaller = file + "?width=8";
        var low = file + "?width=16&quality=1";
        var jpeg = file + "?width=16&format=jpeg";
        var avif = file + "?width=4096&format=avif&quality=100";
        var resized = await ReadImageAsync(smaller, "image/webp", 8).ConfigureAwait(false);
        var compressed = await ReadImageAsync(low, "image/webp", 16).ConfigureAwait(false);
        var converted = await ReadImageAsync(jpeg, "image/jpeg", 16).ConfigureAwait(false);
        await ReadImageAsync(avif, "image/avif", 32).ConfigureAwait(false);
        var tags = new HashSet<EntityTagHeaderValue> { tag, resized.Tag, compressed.Tag, converted.Tag };
        Check(tags.Count == 4, "Width, format and quality each affect the ETag");

        var invalid = new[]
        {
            "quality=82", "format=jpeg", "width=0", "width=-1", "width=4097", "width=2.5",
            "width=16&quality=0", "width=16&quality=101", "width=16&format=svg"
        };
        foreach (var parameters in invalid)
        {
            var url = $"{file}?{parameters}";
            await ExpectAsync(url, null, BadRequest).ConfigureAwait(false);
        }
    }

    private async Task<(EntityTagHeaderValue Tag, byte[] Bytes)> ReadImageAsync(
        string url,
        string mimeType,
        uint width)
    {
        using var response = await _client.GetAsync(url, _token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(_token).ConfigureAwait(false);
        var tag = response.Headers.ETag ?? throw new InvalidOperationException($"Missing ETag for {url}");
        var info = new MagickImageInfo(bytes);
        var dimensions = info.Width == width && info.Height == width / 2;
        Check(dimensions, "Image width and aspect ratio");
        var matches = mimeType switch
        {
            "image/webp" => bytes.AsSpan(8).StartsWith("WEBP"u8),
            "image/jpeg" => bytes is [0xff, 0xd8, 0xff, ..],
            "image/avif" => bytes.AsSpan(4).StartsWith("ftypavif"u8),
            _ => info.Format == MagickFormat.Png
        };
        var valid = matches && response.Content.Headers.ContentType?.MediaType == mimeType;
        Check(valid, "Image media type and encoded format");

        using var head = new HttpRequestMessage(HttpMethod.Head, url);
        using var headers = await _client.SendAsync(head, _token).ConfigureAwait(false);
        var body = await headers.Content.ReadAsByteArrayAsync(_token).ConfigureAwait(false);
        var consistent = headers.StatusCode == OK && tag.Equals(headers.Headers.ETag) && body.Length == 0
            && headers.Content.Headers.ContentLength == bytes.LongLength
            && headers.Content.Headers.ContentType?.MediaType == mimeType;
        Check(consistent, "HEAD matches GET without a response body");
        using var conditional = new HttpRequestMessage(HttpMethod.Get, url);
        conditional.Headers.IfNoneMatch.Add(tag);
        using var cached = await _client.SendAsync(conditional, _token).ConfigureAwait(false);
        Check(cached.StatusCode == NotModified, "Conditional image request");
        return (tag, bytes);
    }
}
