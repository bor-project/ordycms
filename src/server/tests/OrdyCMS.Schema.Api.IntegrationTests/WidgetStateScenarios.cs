using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private async Task CheckWidgetStateAsync()
    {
        var id = Guid.NewGuid();
        var code = $"card_{id:N}";
        var flag = new FieldDefinition { Code = "show_button", Name = "Show button", Kind = "flag", Required = true };
        var url = new FieldDefinition { Code = "url", Name = "URL", Kind = "text", Required = true };
        var fields = new[] { flag, url };
        var children = Array.Empty<ChildRule>();
        var definition = new { Kind = "widget", Code = code, Name = "Card", Fields = fields, Children = children, Min = 0, Max = 0 };
        var card = await SendAsync<ModelSchemaDto>(Blueprints, definition, Created).ConfigureAwait(false);
        var stateOnly = card.Designer?.Blueprint is { Conditions: null };
        Check(stateOnly, "A new widget must not generate display rules.");
        var type = card.Types.Single(item => item.Code == code);
        var required = type.Properties.Count == 2 && type.Properties.All(property => property.IsRequired);
        Check(required, "The widget must keep both fields required.");

        const string address = "https://example.org/card";
        var disabled = JsonSerializer.SerializeToElement(false);
        var link = JsonSerializer.SerializeToElement(address);
        var values = new Dictionary<string, ContentValueInput> { [flag.Code] = new() { Value = disabled } };
        var root = new ContentValueInput { Properties = values };
        var request = new CreateContentRequest(card.Id, type.Id, root);
        await RejectAsync(Items, request, BadRequest).ConfigureAwait(false);

        values[url.Code] = new ContentValueInput { Value = link };
        var first = await SendAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        var revisions = $"{Items}/{first.ContentPublicId:D}/revisions";
        var enabled = JsonSerializer.SerializeToElement(true);
        var value = new ContentValueInput { Value = enabled };
        var replacement = new ContentReplacement("/show_button", value);
        var changes = new[] { replacement };
        var edit = new CreateRevisionRequest(first.Version, first.Version, changes);
        var second = await SendAsync<ContentRevisionDto>(revisions, edit, Created).ConfigureAwait(false);

        var before = await ReadUrlAsync(first, JsonValueKind.False).ConfigureAwait(false);
        var after = await ReadUrlAsync(second, JsonValueKind.True).ConfigureAwait(false);
        var shared = before == after;
        Check(shared, "Toggling the flag copied the unchanged URL.");
        Console.WriteLine("PASS: widget revisions return the stored URL with both boolean states.");

        async Task<string> ReadUrlAsync(ContentRevisionDto expected, JsonValueKind state)
        {
            var path = $"{revisions}/{expected.Version}";
            var revision = await SendAsync<ContentRevisionDto>(path, null, OK).ConfigureAwait(false);
            var button = await ValueAtAsync(revision, flag.Code).ConfigureAwait(false);
            var target = await ValueAtAsync(revision, url.Code).ConfigureAwait(false);
            var correctFlag = button.Literal?.Value is JsonElement boolean && boolean.ValueKind == state;
            var correctUrl = target.Literal?.Value is JsonElement text && text.GetString() == address;
            Check(correctFlag, "The widget state did not preserve the boolean value.");
            Check(correctUrl, "The widget state did not preserve the stored URL.");
            return target.Id;
        }
    }
}
