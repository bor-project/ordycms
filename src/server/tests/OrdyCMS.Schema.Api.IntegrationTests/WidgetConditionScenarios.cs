using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    public async Task RunWidgetConditionsAsync()
    {
        var run = Guid.NewGuid();
        var prefix = $"cond_{run:N}";
        var enabled = prefix + "_enabled";
        var skip = prefix + "_skip";
        var tags = prefix + "_tags";
        var topic = prefix + "_topic";
        var caption = prefix + "_caption";
        var details = prefix + "_details";
        var definitions = new FieldDefinition[]
        {
            new() { Name = "Enabled", Code = enabled, Kind = "flag" },
            new() { Name = "Skip", Code = skip, Kind = "flag" },
            new() { Name = "Topic", Code = topic, Kind = "options", Pairs = [["News", "news"], ["Event", "event"]] },
            new() { Name = "Tags", Code = tags, Kind = "options", Many = true, Pairs = [["News", "news"], ["Event", "event"]] },
            new() { Name = "Caption", Code = caption, Kind = "text", Required = true },
            new() { Name = "Details", Code = details, Kind = "text" }
        };
        var fields = new List<FormField>();
        var properties = new List<SchemaPropertyInput>();
        foreach (var definition in definitions)
        {
            var field = await SendAsync<FieldSummary>(Fields, definition, Created).ConfigureAwait(false);
            var path = $"{Fields}/{field.PublicId:D}/activations";
            var publish = new ActivationRequest("1", "0");
            await SendAsync<FieldSummary>(path, publish, OK).ConfigureAwait(false);
            var pin = new FieldReference(field.PublicId, "1");
            var control = new FormField(definition.Code, definition.Name, FieldRef: pin);
            fields.Add(control);
            var typeCode = definition.Kind switch
            {
                "flag" => "flag",
                "options" => definition.Many ? "tags" : "tag",
                _ => "text"
            };
            var property = new SchemaPropertyInput(definition.Code, typeCode);
            properties.Add(property);
        }

        var controls = fields.ToArray();
        var form = Form(prefix, "element", controls);
        var root = new SchemaTypeInput(prefix, "object", Properties: properties);
        var boolean = new SchemaTypeInput("flag", "boolean");
        var text = new SchemaTypeInput("text", "text");
        var news = JsonSerializer.SerializeToElement("news");
        var calendar = JsonSerializer.SerializeToElement("event");
        var values = new[] { news, calendar };
        var choices = new SchemaTypeInput("tag", "text", Enumeration: values);
        var many = new SchemaTypeInput("tags", "array", "tag");
        var types = new[] { root, boolean, text, choices, many };
        var code = "ordy_widget_" + prefix;

        var show = new WidgetCondition(enabled, "true", caption, "show");
        var byOption = new WidgetCondition(tags, "event", caption, "show");
        var hide = new WidgetCondition(skip, "true", caption, "hide");
        var ignore = new WidgetCondition(enabled, "false", tags, "hide");
        var requireFlag = new WidgetCondition(enabled, "false", skip, "require");
        var requireDetails = new WidgetCondition(tags, "event", details, "require");
        var byTopic = new WidgetCondition(topic, "news", details, "require");
        var loop = new WidgetCondition(skip, "false", enabled, "show");
        var tooMany = Enumerable.Repeat(show, 129).ToArray();
        var invalid = new WidgetCondition[][]
        {
            [null!],
            [show, show],
            [show, show with { Effect = "hide" }],
            [hide, hide with { Effect = "require" }],
            [show with { Effect = "other" }],
            [show with { Source = details }],
            [show with { Source = "missing" }],
            [show with { Field = "missing" }],
            [show with { Field = enabled }],
            [show with { Value = "yes" }],
            [byOption with { Value = "Event" }],
            [loop, requireFlag],
            tooMany
        };
        foreach (var rules in invalid)
        {
            var rejected = SchemaFor(rules);
            await RejectAsync(Models, rejected, BadRequest).ConfigureAwait(false);
        }

        var conditions = new[] { show, byOption, hide, ignore, requireFlag, requireDetails, byTopic };
        var request = SchemaFor(conditions);
        var schema = await SendAsync<ModelSchemaDto>(Models, request, Created).ConfigureAwait(false);
        var match = schema.Designer?.Widget?.Conditions.SequenceEqual(conditions) == true;
        Check(match, "Widget conditions did not survive the schema round-trip.");
        var rootId = schema.Types.Single(type => type.Code == prefix).Id;
        var yes = Scalar(true);
        var no = Scalar(false);
        var title = Scalar("Title");
        var blank = Scalar("  ");
        var first = Scalar("news");
        var second = Scalar("event");
        var manyValues = new ContentValueInput { Items = [first, second] };
        var unrelated = new ContentValueInput { Items = [first] };
        var validInputs = new Dictionary<string, ContentValueInput>[]
        {
            [],
            new() { [topic] = second, [tags] = unrelated },
            new() { [topic] = first, [details] = title },
            new() { [enabled] = no, [skip] = no, [tags] = manyValues },
            new() { [tags] = manyValues, [caption] = title, [details] = title }
        };
        foreach (var inputs in validInputs)
        {
            await AcceptAsync(inputs).ConfigureAwait(false);
        }
        var invalidInputs = new Dictionary<string, ContentValueInput>[]
        {
            new() { [topic] = first },
            new() { [enabled] = yes },
            new() { [enabled] = yes, [caption] = blank },
            new() { [enabled] = no },
            new() { [tags] = manyValues, [details] = title },
            new() { [tags] = manyValues, [caption] = title },
            new() { [tags] = manyValues, [details] = blank, [caption] = title }
        };
        foreach (var inputs in invalidInputs)
        {
            await RejectInputAsync(inputs).ConfigureAwait(false);
        }

        var hidden = new Dictionary<string, ContentValueInput> { [enabled] = yes, [skip] = yes };
        var basis = await AcceptAsync(hidden).ConfigureAwait(false);
        var revisions = $"{Items}/{basis.ContentPublicId:D}/revisions";
        var skipPath = "/" + skip;
        var reveal = new ContentReplacement(skipPath, no);
        var revealChanges = new[] { reveal };
        var rejectedEdit = new CreateRevisionRequest("1", "1", revealChanges);
        await RejectAsync(revisions, rejectedEdit, BadRequest).ConfigureAwait(false);
        var enabledPath = "/" + enabled;
        var disable = new ContentReplacement(enabledPath, no);
        var disableChanges = new[] { disable };
        var edit = new CreateRevisionRequest("1", "1", disableChanges);
        var change = await SendAsync<ContentRevisionDto>(revisions, edit, Created).ConfigureAwait(false);
        var edited = change.Version == "2";
        Check(edited, "Rejected widget edits must roll back and leave the next version available.");
        Console.WriteLine("PASS: widget rules, visibility, required values, multiple choices and partial edits.");

        CreateSchemaRequest SchemaFor(WidgetCondition[] rules)
        {
            var widget = new WidgetDefinition(prefix, rules);
            var forms = new[] { form };
            var editors = Array.Empty<FieldEditor>();
            var blocks = Array.Empty<BlockType>();
            var areas = Array.Empty<AreaType>();
            var design = new Designer(forms, editors, blocks, areas, widget);
            return new CreateSchemaRequest(code, types, design);
        }

        static ContentValueInput Scalar(object value)
        {
            var literal = JsonSerializer.SerializeToElement(value);
            return new ContentValueInput { Value = literal };
        }

        Task<ContentRevisionDto> AcceptAsync(Dictionary<string, ContentValueInput> inputs)
        {
            var value = new ContentValueInput { Properties = inputs };
            var create = new CreateContentRequest(schema.Id, rootId, value);
            return SendAsync<ContentRevisionDto>(Items, create, Created);
        }

        Task RejectInputAsync(Dictionary<string, ContentValueInput> inputs)
        {
            var value = new ContentValueInput { Properties = inputs };
            var create = new CreateContentRequest(schema.Id, rootId, value);
            return RejectAsync(Items, create, BadRequest);
        }
    }
}
