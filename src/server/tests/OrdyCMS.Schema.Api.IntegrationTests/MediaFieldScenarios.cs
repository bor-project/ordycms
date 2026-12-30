using System.Globalization;
using System.Text.Json;
using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using static System.Net.HttpStatusCode;

internal sealed class MediaBindingProbe : IMediaBindings
{
    internal Dictionary<string, IReadOnlyList<MediaBinding>> Bindings { get; } = [];
    internal HashSet<string> Published { get; } = [];

    public Task BindAsync(
        ContentDbContext database,
        long revisionId,
        IReadOnlyList<MediaBinding> bindings,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (database.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The media links must use the current content transaction.");
        }
        var key = revisionId.ToString(CultureInfo.InvariantCulture);
        Bindings.Add(key, bindings);
        return Task.CompletedTask;
    }

    public Task ValidatePublicationAsync(
        ContentDbContext database,
        long revisionId,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (database.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The media links must be checked before publishing.");
        }
        var key = revisionId.ToString(CultureInfo.InvariantCulture);
        Published.Add(key);
        return Task.CompletedTask;
    }
}

internal sealed partial class DesignerScenarios
{
    public async Task RunMediaFieldsAsync(MediaBindingProbe media)
    {
        var id = Guid.NewGuid();
        var widgetCode = $"photo_{id:N}";
        var pageCode = $"gallery_{id:N}";
        var cover = new FieldDefinition
        {
            Name = "Cover", Code = "cover", Kind = "media", Required = true, MediaTypes = ["image", "video"], MaxSizeMb = "5"
        };
        var widget = new Blueprint("widget", widgetCode, "Photo", [cover], [], [], 0, 0);
        var photo = await SendAsync<ModelSchemaDto>(Blueprints, widget, Created).ConfigureAwait(false);
        await PublishBlueprintAsync(photo).ConfigureAwait(false);
        var child = new ChildRule(photo.ModelPublicId, "1", false, false);
        var title = new FieldDefinition { Name = "Title", Code = "title", Kind = "text" };
        var direct = cover with { MediaTypes = ["image", "document"], MaxSizeMb = "8" };
        var gallery = cover with
        {
            Name = "Images", Code = "album", Many = true, ManyMin = "1", ManyMax = "2", MediaTypes = [], MaxSizeMb = null
        };
        var page = new Blueprint("page", pageCode, "Gallery", [direct, title, gallery], [], [child], 0, 2);
        var schema = await SendAsync<ModelSchemaDto>(Blueprints, page, Created).ConfigureAwait(false);
        var root = schema.Types.Single(type => type.Code == pageCode);
        var image = Guid.NewGuid();
        var shared = Guid.NewGuid();
        var firstPhoto = Scalar(image);
        var secondPhoto = Scalar(shared);
        var local = Photo(firstPhoto, false);
        var reusable = Photo(secondPhoto, true);
        var key = Scalar("children");
        var width = Scalar("12");
        var area = new Dictionary<string, ContentValueInput> { ["key"] = key, ["width"] = width };
        var row = new ContentValueInput { Properties = area };
        var values = new Dictionary<string, ContentValueInput>
        {
            ["title"] = Scalar("Gallery"),
            ["children"] = new() { Items = [local] },
            ["skeleton"] = new() { Items = [row] },
            ["cover"] = firstPhoto,
            ["album"] = new() { Items = [firstPhoto] }
        };
        var input = new ContentValueInput { Properties = values };
        var request = new CreateContentRequest(schema.Id, root.Id, input);
        var malformed = Scalar("not-a-file");
        values["cover"] = malformed;
        await RejectAsync(Items, request, BadRequest).ConfigureAwait(false);
        values["cover"] = firstPhoto;
        values["album"] = new ContentValueInput { Items = [malformed] };
        await RejectAsync(Items, request, BadRequest).ConfigureAwait(false);
        values["album"] = new ContentValueInput { Items = [firstPhoto, firstPhoto, firstPhoto] };
        await RejectAsync(Items, request, BadRequest).ConfigureAwait(false);
        values["album"] = new ContentValueInput { Items = [firstPhoto, firstPhoto] };
        values["children"] = new ContentValueInput { Items = [local, reusable] };
        var saved = await SendAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        VerifyLinks(saved);

        var nested = media.Bindings.Single(entry => entry.Value.Any(link => link.PublicId == shared));
        var independent = nested.Key != saved.Id && nested.Value.Count == 1 && media.Published.Contains(nested.Key);
        Check(independent, "A static widget must own and publish its own media links.");
        var revisions = $"{Items}/{saved.ContentPublicId:D}/revisions";
        var caption = Scalar("New title");
        var edit = new ContentReplacement("/title", caption);
        var change = new CreateRevisionRequest(saved.Version, saved.Version, [edit]);
        var changed = await SendAsync<ContentRevisionDto>(revisions, change, Created).ConfigureAwait(false);
        VerifyLinks(changed);

        await SelectAsync(saved, "0").ConfigureAwait(false);
        var verified = media.Published.Contains(saved.Id) && !media.Published.Contains(changed.Id);
        Check(verified, "Publishing a historical revision must verify its own links.");
        Console.WriteLine("PASS: media controls, multiple values, reused subtrees, nested static links and publication.");

        void VerifyLinks(ContentRevisionDto revision)
        {
            var links = media.Bindings[revision.Id];
            var scoped = links.Count == 2 && links.All(link => link.PublicId == image);
            Check(scoped, "Media links must be unique per field and asset in each revision.");
            var thumbnail = links.Single(link => link.Field == "cover");
            var intersection = thumbnail.MaxSizeMb == 5 && thumbnail.Kinds is ["image"];
            Check(intersection, "Bindings with the same code must respect both field restrictions.");
            var album = links.Single(link => link.Field == "album");
            var unrestricted = album.MaxSizeMb is null && album.Kinds.Count == 4;
            Check(unrestricted, "An empty media format filter must allow all supported categories.");
        }

        ContentValueInput Photo(ContentValueInput selection, bool makeStatic)
        {
            var fields = new Dictionary<string, ContentValueInput> { ["cover"] = selection };
            var value = new ContentValueInput { Properties = fields, MakeStatic = makeStatic };
            var placement = new Dictionary<string, ContentValueInput> { [widgetCode] = value };
            return new ContentValueInput { Properties = placement };
        }

        static ContentValueInput Scalar(object value)
        {
            var literal = JsonSerializer.SerializeToElement(value);
            return new ContentValueInput { Value = literal };
        }
    }
}
