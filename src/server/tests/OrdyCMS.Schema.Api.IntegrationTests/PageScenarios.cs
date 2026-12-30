using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private const string Pages = Api + "/pages";

    public sealed record PageFixture(ModelSchemaDto Published, string Alternate, string Flag, string Email);

    public async Task<PageFixture> RunPageCatalogAsync()
    {
        var run = Guid.NewGuid();
        var code = $"page_{run:N}";
        var widgetCode = "contact_" + code;
        var enabled = new FieldDefinition { Code = code + "_enabled", Name = "Enabled", Kind = "flag" };
        var email = new FieldDefinition { Code = code + "_email", Name = "Email", Kind = "email", Required = true };
        var first = await CreatePageFieldAsync(enabled).ConfigureAwait(false);
        var second = await CreatePageFieldAsync(email).ConfigureAwait(false);
        var form = Form(widgetCode, "element", [first, second]);
        var rule = new WidgetCondition(enabled.Code, "true", email.Code, "show");
        var widget = new WidgetDefinition(widgetCode, [rule]);
        var design = new Designer([form], [], [], [], widget);
        var flag = new SchemaPropertyInput(first.Code, "flag");
        var address = new SchemaPropertyInput(second.Code, "address");
        var root = new SchemaTypeInput(widgetCode, "object", Properties: [flag, address]);
        var boolean = new SchemaTypeInput("flag", "boolean");
        var text = new SchemaTypeInput("address", "text");
        var widgetModel = "ordy_widget_" + widgetCode;
        var createWidget = new CreateSchemaRequest(widgetModel, [root, boolean, text], design);
        var model = await SendAsync<ModelSchemaDto>(Models, createWidget, Created).ConfigureAwait(false);
        var widgetActivations = $"{Models}/{model.ModelPublicId:D}/activations";
        var publish = new ActivationRequest("1", "0");
        var left = new PageSlot("left", "Left", model.ModelPublicId, "1", 6);
        var right = new PageSlot("right", "Right", model.ModelPublicId, "1", 6);
        var page = new PageDefinition(code, "Contacts", [left, right]);
        await RejectAsync(Pages, page, BadRequest).ConfigureAwait(false);
        await SendAsync<ActivationDto>(widgetActivations, publish, OK).ConfigureAwait(false);
        var invalid = new PageDefinition[]
        {
            page with { Slots = [] },
            page with { Slots = [left, left] },
            page with { Slots = [left with { PublicId = first.FieldRef!.PublicId }] },
            page with { Slots = [left with { PublicId = Guid.Empty }] },
            page with { Slots = [left with { Version = "2" }] },
            page with { Slots = [left with { Version = "01" }] },
            page with { Slots = [left with { Width = 0 }] },
            page with { Slots = [left with { Width = 13 }] },
            page with { Slots = [left with { Label = "" }] },
            page with { Slots = [left with { Code = "not valid" }] },
            page with { Code = "Invalid" }
        };
        foreach (var bad in invalid)
        {
            await RejectAsync(Pages, bad, BadRequest).ConfigureAwait(false);
        }

        var spoofed = left with { Conditions = [], TypeCode = "untrusted" };
        var submission = page with { Slots = [spoofed, right] };
        var created = await SendAsync<ModelSchemaDto>(Pages, submission, Created).ConfigureAwait(false);
        await RejectAsync(Pages, page, Conflict).ConfigureAwait(false);
        var slots = created.Designer!.Page!.Slots;
        var pageType = created.Types.Single(type => type.Code == code);
        var widgetType = created.Types.Single(type => type.Code == slots[0].TypeCode);
        var shared = slots.Count == 2 && slots[0].TypeCode != "untrusted" && slots[0].TypeCode == slots[1].TypeCode
            && slots.All(slot => slot.Conditions is { Count: 1 } && slot.Conditions[0] == rule)
            && pageType.Properties.Count == 2 && pageType.Properties.All(p => p.IsRequired && p.TypeDefinitionId == widgetType.Id);
        Check(shared, "Repeated slots must share the pinned widget type and derive its rules on the server.");
        var publicId = created.ModelPublicId;
        var collision = page with { Code = slots[0].TypeCode! };
        var alternate = await SendAsync<ModelSchemaDto>(Pages, collision, Created).ConfigureAwait(false);
        var distinctRoot = alternate.Designer!.Page!.Slots.All(slot => slot.TypeCode != collision.Code);
        Check(distinctRoot, "A page code collided with a generated widget type.");
        var pageVersions = $"{Pages}/{publicId:D}/versions";
        var schemaVersions = $"{Models}/{publicId:D}/versions";
        var activations = $"{Models}/{publicId:D}/activations";
        var ordinary = await SendAsync<ContentPage<ModelSummaryDto>>(Models, null, OK).ConfigureAwait(false);
        var separate = ordinary.Items.All(item => item.PublicId != publicId);
        Check(separate, "Page definitions leaked into the ordinary schema catalog.");
        var generic = new CreateSchemaVersionRequest("1", "1", createWidget.Types, design);
        await RejectAsync(schemaVersions, generic, BadRequest).ConfigureAwait(false);
        var forbidden = new CreatePageVersionRequest("1", "1", page);
        var notPage = $"{Pages}/{model.ModelPublicId:D}/versions";
        await RejectAsync(notPage, forbidden, BadRequest).ConfigureAwait(false);
        var renamed = forbidden with { Page = collision };
        await RejectAsync(pageVersions, renamed, BadRequest).ConfigureAwait(false);
        var fakeWidget = page with { Slots = [left with { PublicId = publicId }] };
        var nestedPage = forbidden with { Page = fakeWidget };
        await RejectAsync(pageVersions, nestedPage, BadRequest).ConfigureAwait(false);
        var draft = await LookupPageAsync(publicId).ConfigureAwait(false);
        var unpublished = draft is { ActiveVersion: null, LatestVersion: "1", Slots.Count: 2 };
        Check(unpublished, "A new page must be a draft.");
        await SendAsync<ActivationDto>(activations, publish, OK).ConfigureAwait(false);
        var target = $"{publicId:D}@1:{code}";
        var targetsPath = Fields + "/targets";
        var targets = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var prefix = $"{publicId:D}@";
        var offered = targets.Where(t => t.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        var visible = offered.Length == 1 && offered[0].Level == 1 && offered[0].Id == target;
        Check(visible, "Only the published page root may be offered as a field target.");
        Console.WriteLine("PASS: page creation, invalid placements, repeated widget pins, publication and catalog isolation.");

        var reversed = rule with { Value = "false" };
        var design2 = design with { Widget = widget with { Conditions = [reversed] } };
        var widgetRevision = new CreateSchemaVersionRequest("1", "1", createWidget.Types, design2);
        var widgetVersions = $"{Models}/{model.ModelPublicId:D}/versions";
        await SendAsync<ModelSchemaDto>(widgetVersions, widgetRevision, Created).ConfigureAwait(false);
        var next = right with { Version = "2" };
        var mixed = page with { Slots = [left, next] };
        var notPublished = new CreatePageVersionRequest("1", "1", mixed);
        await RejectAsync(pageVersions, notPublished, BadRequest).ConfigureAwait(false);
        var publishSecond = new ActivationRequest("2", "1");
        await SendAsync<ActivationDto>(widgetActivations, publishSecond, OK).ConfigureAwait(false);
        var extra = left with { Code = "extra" };
        var retired = page with { Slots = [left, right, extra] };
        var unavailable = new CreatePageVersionRequest("1", "1", retired);
        await RejectAsync(pageVersions, unavailable, BadRequest).ConfigureAwait(false);
        var reordered = page with { Name = "Reordered", Slots = [right, left] };
        var reorder = new CreatePageVersionRequest("1", "1", reordered);
        var revision = await SendAsync<ModelSchemaDto>(pageVersions, reorder, Created).ConfigureAwait(false);
        await RejectAsync(pageVersions, reorder, Conflict).ConfigureAwait(false);
        var ids = created.Types.ToDictionary(type => type.Code, type => type.Id);
        var reused = revision.Types.All(type => ids[type.Code] == type.Id)
            && revision.Designer!.Page!.Slots[0].Code == right.Code;
        Check(reused, "Reordering page slots must reuse unchanged type definitions.");
        var summary = await LookupPageAsync(publicId).ConfigureAwait(false);
        var independent = summary is { ActiveVersion: "1", LatestVersion: "2", Name: "Reordered", ActiveName: "Contacts" }
            && summary.Slots[0].Code == "right" && summary.ActiveSlots?[0].Code == "left";
        Check(independent, "A page draft changed the published layout.");
        var update = new CreatePageVersionRequest("2", "2", mixed);
        var third = await SendAsync<ModelSchemaDto>(pageVersions, update, Created).ConfigureAwait(false);
        var oldPath = schemaVersions + "/1";
        var original = await SendAsync<ModelSchemaDto>(oldPath, null, OK).ConfigureAwait(false);
        var current = third.Designer!.Page!.Slots;
        var pinned = current[0].Version == "1" && current[1].Version == "2"
            && current[0].Conditions![0] == rule && current[1].Conditions![0] == reversed
            && original.Designer!.Page!.Slots.All(slot => slot.Version == "1" && slot.Conditions![0] == rule);
        Check(pinned, "Updating one reference changed the other slot or an earlier page revision.");
        var selectThird = new ActivationRequest("3", "1");
        await SendAsync<ActivationDto>(activations, selectThird, OK).ConfigureAwait(false);
        var remove = new ActivationRequest(null, "2");
        await SendAsync<ActivationDto>(activations, remove, OK).ConfigureAwait(false);
        var remaining = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var removed = remaining.All(t => !t.Id.StartsWith(prefix, StringComparison.Ordinal));
        Check(removed, "An unpublished page is still offered as a field target.");
        var restore = new ActivationRequest("1", "3");
        await SendAsync<ActivationDto>(activations, restore, OK).ConfigureAwait(false);
        Console.WriteLine("PASS: immutable page layouts, type reuse, distinct widget versions and reversible publication.");
        await CheckPageInstancesAsync(original, third, enabled.Code, email.Code).ConfigureAwait(false);
        return new PageFixture(original, third.Version, enabled.Code, email.Code);
    }

    private async Task<PageSummary> LookupPageAsync(Guid id)
    {
        var rows = await SendAsync<PageSummary[]>(Pages, null, OK).ConfigureAwait(false);
        return rows.Single(row => row.PublicId == id);
    }

    private async Task<FormField> CreatePageFieldAsync(FieldDefinition definition)
    {
        var item = await SendAsync<FieldSummary>(Fields, definition, Created).ConfigureAwait(false);
        var path = $"{Fields}/{item.PublicId:D}/activations";
        var publish = new ActivationRequest("1", "0");
        await SendAsync<FieldSummary>(path, publish, OK).ConfigureAwait(false);
        var pin = new FieldReference(item.PublicId, "1");
        return new FormField(definition.Code, definition.Name, FieldRef: pin);
    }

    private async Task CheckPageInstancesAsync(
        ModelSchemaDto original,
        ModelSchemaDto mixed,
        string flagCode,
        string emailCode)
    {
        var visible = Contact(true, "first@example.org");
        var hidden = Contact(false, "not-an-email");
        var missing = Contact(true, null);
        var invalid = Contact(true, "not-an-email");
        var empty = Empty();
        var request = Instance(original, visible, hidden);
        var revision = await SendAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        var nestedRoot = original.Designer!.Page!.Slots[0].TypeCode;
        var widget = original.Types.Single(t => t.Code == nestedRoot);
        var wrongRoot = new CreateContentRequest(original.Id, widget.Id, visible);
        await RejectAsync(Items, wrongRoot, BadRequest).ConfigureAwait(false);
        var absent = new ContentValueInput { Properties = new Dictionary<string, ContentValueInput> { ["left"] = visible } };
        var incomplete = request with { Root = absent };
        await RejectAsync(Items, incomplete, BadRequest).ConfigureAwait(false);
        var required = Instance(original, hidden, missing);
        var rejected = await RejectAsync(Items, required, BadRequest).ConfigureAwait(false);
        var message = rejected.GetProperty("title").GetString();
        var identifiable = message is not null && message.Contains("Right", StringComparison.Ordinal);
        Check(identifiable, "The error must identify the affected slot.");
        var malformed = Instance(original, hidden, invalid);
        await RejectAsync(Items, malformed, BadRequest).ConfigureAwait(false);
        var distinct = Instance(mixed, hidden, missing);
        await SendAsync<ContentRevisionDto>(Items, distinct, Created).ConfigureAwait(false);
        var reverse = Instance(mixed, empty, hidden);
        await RejectAsync(Items, reverse, BadRequest).ConfigureAwait(false);

        var revisions = $"{Items}/{revision.ContentPublicId:D}/revisions";
        var value = Scalar(true);
        var revealPath = "/right/" + flagCode;
        var reveal = new ContentReplacement(revealPath, value);
        var bad = new CreateRevisionRequest("1", "1", [reveal]);
        await RejectAsync(revisions, bad, BadRequest).ConfigureAwait(false);
        var updated = Scalar("updated@example.org");
        var correctPath = "/right/" + emailCode;
        var correct = new ContentReplacement(correctPath, updated);
        var edit = new CreateRevisionRequest("1", "1", [reveal, correct]);
        var changed = await SendAsync<ContentRevisionDto>(revisions, edit, Created).ConfigureAwait(false);
        var committed = changed.Version == "2" && changed.ModelVersionId == original.Id;
        Check(committed, "A rejected partial edit consumed a revision or a page changed its schema.");
        var path = $"{Items}/{revision.ContentPublicId:D}/values?ids={revision.RootValueId},{changed.RootValueId}";
        var rows = await SendAsync<ContentValueDto[]>(path, null, OK).ConfigureAwait(false);
        var before = rows.Single(row => row.Id == revision.RootValueId).Properties.ToDictionary(p => p.Code, p => p.ValueId);
        var after = rows.Single(row => row.Id == changed.RootValueId).Properties.ToDictionary(p => p.Code, p => p.ValueId);
        var shared = before["left"] == after["left"] && before["right"] != after["right"];
        Check(shared, "A partial page edit copied an unchanged widget or mutated the edited one.");
        Console.WriteLine("PASS: conditions per slot, scalar validation, mixed widget pins, partial edits and rollback.");

        ContentValueInput Contact(bool show, string? email)
        {
            var fields = new Dictionary<string, ContentValueInput> { [flagCode] = Scalar(show) };
            if (email is not null)
            {
                fields[emailCode] = Scalar(email);
            }
            return new ContentValueInput { Properties = fields };
        }

        static ContentValueInput Scalar(object input)
        {
            var literal = JsonSerializer.SerializeToElement(input);
            return new ContentValueInput { Value = literal };
        }

        static CreateContentRequest Instance(
            ModelSchemaDto schema,
            ContentValueInput left,
            ContentValueInput right)
        {
            var root = schema.Types.Single(t => t.Code == schema.Designer!.Page!.Code);
            var slots = new Dictionary<string, ContentValueInput> { ["left"] = left, ["right"] = right };
            var input = new ContentValueInput { Properties = slots };
            return new CreateContentRequest(schema.Id, root.Id, input);
        }
    }
}
