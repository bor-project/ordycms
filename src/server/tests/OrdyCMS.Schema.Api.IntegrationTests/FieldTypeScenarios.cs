using System.Text.Json;
using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed class CaptionFieldType : IFieldType
{
    public FieldType Descriptor { get; } = Describe();

    private static FieldType Describe()
    {
        var code = new FieldControl("code", "Код поля", "basic", 30, "text");
        var hint = new FieldControl("placeholder", "Подсказка", "additional", 5, "textarea");
        var name = new FieldControl("name", "Название поля", "basic", 20, "text");
        var required = new FieldControl("required", "Обязательное поле", "basic", 10, "checkbox");
        var controls = new[] { code, hint, name, required };
        return new FieldType("caption", "Подпись", controls);
    }

    public ValueTask<SchemaTypeInput> CompileAsync(
        FieldDefinition field,
        string code,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var scalar = new SchemaTypeInput(code, "text");
        return ValueTask.FromResult(scalar);
    }
}

internal sealed partial class DesignerScenarios
{
    private const string FieldTypesPath = Api + "/field-types";

    private async Task CheckFieldTypesAsync()
    {
        var response = await SendAsync<JsonElement[]>(FieldTypesPath, null, OK).ConfigureAwait(false);
        var catalog = new Dictionary<string, FieldType>();
        foreach (var item in response)
        {
            var type = item.Deserialize<FieldType>(JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException("The catalog contains an empty field type.");
            catalog.Add(type.Kind, type);
            var settings = item.GetProperty("settings");
            var keys = settings.EnumerateArray()
                .Select(key => key.GetString() ?? throw new InvalidOperationException("Null field setting key."))
                .ToHashSet();
            var controls = type.Controls.Select(control => control.Key).ToHashSet();
            var identifiers = controls.Remove("name") && controls.Remove("code");
            var compatible = identifiers && controls.SetEquals(keys);
            var mismatch = $"Controls for {type.Kind} do not match the exposed setting keys.";
            Check(compatible, mismatch);
            var positions = new HashSet<(string Tab, int Order)>();
            foreach (var control in type.Controls)
            {
                var location = (control.Tab, control.Order);
                var placed = (control.Tab is "basic" or "additional") && positions.Add(location);
                var described = !string.IsNullOrWhiteSpace(control.Label) && !string.IsNullOrWhiteSpace(control.Editor);
                var valid = placed && described;
                var error = $"Invalid or overlapping controls for {type.Kind}.{control.Key}.";
                Check(valid, error);
            }
        }

        var kinds = new[] { "text", "number", "flag", "date", "options", "email", "rich", "point", "code", "json" };
        foreach (var kind in kinds)
        {
            var type = catalog[kind];
            var required = type.Controls.Single(control => control.Key == "required");
            var initial = type.Controls.Single(control => control.Key == "initial");
            var standard = required is { Tab: "basic", Editor: "checkbox" }
                && initial is { Tab: "additional", Editor: "value" };
            var error = $"Required or initial control missing for {kind}.";
            Check(standard, error);
        }

        var media = catalog["media"].Controls;
        var categories = media.Single(control => control.Key == "mediaTypes");
        var kindsAllowed = categories.Choices?.Select(choice => choice.Value).ToArray();
        var choicesExposed = categories is { Tab: "basic", Editor: "multiselect" }
            && kindsAllowed is ["image", "video", "audio", "document"];
        Check(choicesExposed, "Media must expose the allowed file categories.");
        var size = media.Single(control => control.Key == "maxSizeMb");
        var bounded = size is { Tab: "basic", Editor: "number", Min: 1, Max: 20 };
        Check(bounded, "The file size control must expose the upload bounds.");
        var many = media.Single(control => control.Key == "manyMax");
        var multiple = many is { Tab: "additional", Editor: "number", When.Key: "many" };
        Check(multiple, "Media count limits must depend on multiple selection.");

        var text = catalog["text"].Controls;
        var pattern = text.Single(control => control.Key == "pattern");
        var additionalPattern = pattern is { Tab: "additional", Editor: "text" };
        Check(additionalPattern, "The text validation pattern was lost or moved.");
        var mode = text.Single(control => control.Key == "format");
        var formats = mode.Choices?.Select(choice => choice.Value).ToArray();
        var modes = mode.Editor == "select" && formats is ["short", "long"];
        Check(modes, "The text mode selector omitted its choices.");
        var timezone = catalog["date"].Controls.Single(control => control.Key == "timezone");
        var dependency = timezone.When?.Values.ToHashSet();
        var timedFormats = new[] { "time", "datetime-local" };
        var conditional = timezone.When?.Key == "format" && dependency?.SetEquals(timedFormats) == true;
        Check(conditional, "The timezone selector lost its visibility condition.");

        var plugin = catalog["caption"];
        var basic = plugin.Controls.Where(control => control.Tab == "basic").OrderBy(control => control.Order);
        var order = basic.Select(control => control.Key).ToArray();
        var reordered = order is ["required", "name", "code"];
        Check(reordered, "The extension's custom control order was not exposed.");
        var hint = plugin.Controls.Single(control => control.Tab == "additional");
        var custom = hint is { Key: "placeholder", Label: "Подсказка", Order: 5, Editor: "textarea" };
        Check(custom, "The extension's custom tab, label or editor was not exposed.");
        var id = Guid.NewGuid();
        var widgetCode = $"caption_{id:N}";
        var field = new FieldDefinition
        {
            Kind = plugin.Kind,
            Name = "Caption",
            Code = "caption",
            Required = true,
            Placeholder = "Line 1\nLine 2"
        };
        var fields = new[] { field };
        var widget = new Blueprint("widget", widgetCode, "Caption widget", fields, [], [], 0, 0);
        var created = await SendAsync<ModelSchemaDto>(Blueprints, widget, Created).ConfigureAwait(false);
        var stored = created.Designer?.Blueprint?.Fields.Single();
        var preserved = stored?.Kind == plugin.Kind && stored.Required && stored.Placeholder == field.Placeholder;
        Check(preserved, "Saving the plugin field did not preserve the edited settings.");
        Console.WriteLine("PASS: HTTP field controls, conditional choices, custom plugin layout and saved values.");
    }
}
