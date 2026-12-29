using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private const string Widgets = Api + "/widgets";

    public async Task RunWidgetCatalogAsync()
    {
        var run = Guid.NewGuid();
        var code = $"widget_{run:N}";
        var heading = new FieldDefinition { Code = code + "_title", Name = "Title", Kind = "text", Required = true };
        var body = new FieldDefinition { Code = code + "_text", Name = "Text", Kind = "text" };
        var first = await SendAsync<FieldSummary>(Fields, heading, Created).ConfigureAwait(false);
        var second = await SendAsync<FieldSummary>(Fields, body, Created).ConfigureAwait(false);
        var firstPin = new FieldReference(first.PublicId, "1");
        var secondPin = new FieldReference(second.PublicId, "1");
        var title = new FormField(heading.Code, heading.Name, FieldRef: firstPin);
        var text = new FormField(body.Code, body.Name, FieldRef: secondPin);
        var form = Form(code, "element", [title, text]) with { Label = "Card" };
        var widget = new WidgetDefinition(code, []);
        var design = new Designer([form], [], [], [], widget);
        var titleProperty = new SchemaPropertyInput(title.Code, "text", true);
        var textProperty = new SchemaPropertyInput(text.Code, "text");
        var root = new SchemaTypeInput(code, "object", Properties: [titleProperty, textProperty]);
        var scalar = new SchemaTypeInput("text", "text");
        var modelCode = "ordy_widget_" + code;
        var request = new CreateSchemaRequest(modelCode, [root, scalar], design);
        var publish = new ActivationRequest("1", "0");
        var firstActivation = $"{Fields}/{first.PublicId:D}/activations";
        var secondActivation = $"{Fields}/{second.PublicId:D}/activations";
        await SendAsync<FieldSummary>(firstActivation, publish, OK).ConfigureAwait(false);
        await RejectAsync(Models, request, BadRequest).ConfigureAwait(false);
        await SendAsync<FieldSummary>(secondActivation, publish, OK).ConfigureAwait(false);

        var missing = request with { Designer = null };
        await RejectAsync(Models, missing, BadRequest).ConfigureAwait(false);
        var disguised = request with { Code = code };
        await RejectAsync(Models, disguised, BadRequest).ConfigureAwait(false);
        var orphan = new SchemaTypeInput("orphan", "boolean");
        var extra = request with { Types = [root, scalar, orphan] };
        await RejectAsync(Models, extra, BadRequest).ConfigureAwait(false);
        var hardLimit = JsonSerializer.SerializeToElement("1");
        var extraRule = new SchemaRuleInput("max_length", hardLimit);
        var restricted = scalar with { Constraints = [extraRule] };
        var overrideField = request with { Types = [root, restricted] };
        await RejectAsync(Models, overrideField, BadRequest).ConfigureAwait(false);
        var document = form with { Role = "document" };
        var wrongRole = request with { Designer = design with { Types = [document] } };
        await RejectAsync(Models, wrongRole, BadRequest).ConfigureAwait(false);
        var loose = text with { FieldRef = null };
        var unbound = Form(code, "element", [title, loose]);
        var incomplete = request with { Designer = design with { Types = [unbound] } };
        await RejectAsync(Models, incomplete, BadRequest).ConfigureAwait(false);
        var wrong = text with { FieldRef = firstPin };
        var duplicated = Form(code, "element", [title, wrong]);
        var duplicate = request with { Designer = design with { Types = [duplicated] } };
        await RejectAsync(Models, duplicate, BadRequest).ConfigureAwait(false);

        var model = await SendAsync<ModelSchemaDto>(Models, request, Created).ConfigureAwait(false);
        await RejectAsync(Models, request, Conflict).ConfigureAwait(false);
        var path = $"{Models}/{model.ModelPublicId:D}";
        var activations = path + "/activations";
        var versions = path + "/versions";
        var details = await SendAsync<ModelSummaryDto>(path, null, OK).ConfigureAwait(false);
        var ordinary = await SendAsync<ContentPage<ModelSummaryDto>>(Models, null, OK).ConfigureAwait(false);
        var separate = details.Code == modelCode && ordinary.Items.All(item => item.PublicId != model.ModelPublicId);
        Check(separate, "Widgets must stay out of the regular schema list.");
        var catalog = await SendAsync<WidgetSummary[]>(Widgets, null, OK).ConfigureAwait(false);
        var draft = catalog.Single(row => row.PublicId == model.ModelPublicId);
        var expected = new WidgetSummary(model.ModelPublicId, code, "1", null, "0", "Card", 2, null);
        var initial = draft == expected;
        Check(initial, "Incorrect widget draft.");
        var target = $"{model.ModelPublicId:D}@1:{code}";
        var targetsPath = Fields + "/targets";
        var before = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var hidden = before.All(row => row.Id != target);
        Check(hidden, "A draft widget was offered as a list target.");
        await SendAsync<ActivationDto>(activations, publish, OK).ConfigureAwait(false);
        var targets = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var offered = targets.Any(row => row.Id == target && row.Level == 2 && row.Name == "Card");
        Check(offered, "Missing published widget target.");
        var usagePath = $"{Fields}/{first.PublicId:D}/usages";
        var usages = await SendAsync<FieldUsage[]>(usagePath, null, OK).ConfigureAwait(false);
        var used = usages.Any(row => row.ModelCode == modelCode && row.FieldVersion == "1" && row.FieldCode == title.Code);
        Check(used, "Field usage did not refer to the widget.");

        var release = new ActivationRequest(null, "1");
        await SendAsync<FieldSummary>(firstActivation, release, OK).ConfigureAwait(false);
        var reordered = Form(code, "element", [text, title]) with { Label = "Teaser" };
        var changed = design with { Types = [reordered] };
        var next = new CreateSchemaVersionRequest("1", "1", request.Types, changed);
        var noMarker = next with { Designer = null };
        await RejectAsync(versions, noMarker, BadRequest).ConfigureAwait(false);
        var other = widget with { Code = code + "_other" };
        var renamed = next with { Designer = changed with { Widget = other } };
        await RejectAsync(versions, renamed, BadRequest).ConfigureAwait(false);
        var revised = await SendAsync<ModelSchemaDto>(versions, next, Created).ConfigureAwait(false);
        await RejectAsync(versions, next, Conflict).ConfigureAwait(false);
        var ids = model.Types.ToDictionary(type => type.Code, type => type.Id);
        var reused = revised.Types.All(type => ids[type.Code] == type.Id);
        Check(reused, "Reordering fields copied the underlying types.");
        var members = revised.Designer!.Types[0].Tabs[0].Groups[0].Fields;
        var ordered = members[0] == text && members[1] == title;
        Check(ordered, "Reordering lost field order or historical pins.");
        var updated = await SendAsync<WidgetSummary[]>(Widgets, null, OK).ConfigureAwait(false);
        var current = updated.Single(row => row.PublicId == model.ModelPublicId);
        var independent = current is { Name: "Teaser", LatestVersion: "2", ActiveVersion: "1", ActiveName: "Card" };
        Check(independent, "Editing a widget replaced the published version.");
        var fieldVersions = $"{Fields}/{first.PublicId:D}/versions";
        var updatedHeading = heading with { Name = "Heading" };
        var newField = new CreateFieldVersionRequest("1", "1", updatedHeading);
        await SendAsync<FieldSummary>(fieldVersions, newField, Created).ConfigureAwait(false);
        var newPin = firstPin with { Version = "2" };
        var newTitle = title with { Label = updatedHeading.Name, FieldRef = newPin };
        var latestForm = Form(code, "element", [text, newTitle]);
        var latest = changed with { Types = [latestForm] };
        var updatePin = new CreateSchemaVersionRequest("2", "2", request.Types, latest);
        await RejectAsync(versions, updatePin, BadRequest).ConfigureAwait(false);
        var selectNew = new ActivationRequest("2", "2");
        await SendAsync<FieldSummary>(firstActivation, selectNew, OK).ConfigureAwait(false);
        var saved = await SendAsync<ModelSchemaDto>(versions, updatePin, Created).ConfigureAwait(false);
        var publishedPath = versions + "/1";
        var original = await SendAsync<ModelSchemaDto>(publishedPath, null, OK).ConfigureAwait(false);
        var oldFields = original.Designer!.Types[0].Tabs[0].Groups[0].Fields;
        var newFields = saved.Designer!.Types[0].Tabs[0].Groups[0].Fields;
        var pinned = oldFields[0] == title && newFields[1] == newTitle;
        Check(pinned, "Updating a field version changed its historical widget pin.");
        await SendAsync<ActivationDto>(activations, release, OK).ConfigureAwait(false);
        var available = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var removed = available.All(row => row.Id != target);
        Check(removed, "An unpublished widget remains available.");
        Console.WriteLine("PASS: widget catalog, publication, pinned fields, usage, order and type reuse.");
    }

    private async Task VerifyNestedWidgetAsync(
        FieldSummary list,
        CreateSchemaRequest document,
        CreateContentRequest valid,
        ContentValueInput row)
    {
        var publish = new ActivationRequest("1", "0");
        var activation = $"{Fields}/{list.PublicId:D}/activations";
        await SendAsync<FieldSummary>(activation, publish, OK).ConfigureAwait(false);
        var pin = new FieldReference(list.PublicId, "1");
        var member = new FormField(list.Code, list.Latest.Name, FieldRef: pin);
        var form = Form(document.Code, "element", [member]);
        var forms = document.Designer!.Types.Where(type => type.Code != "doc").Prepend(form).ToArray();
        var widget = new WidgetDefinition(document.Code, []);
        var design = new Designer(forms, [], [], [], widget);
        var property = new SchemaPropertyInput(list.Code, "outer");
        var root = new SchemaTypeInput(document.Code, "object", Properties: [property]);
        var types = document.Types.Where(type => type.Code != "doc").Prepend(root).ToArray();
        var code = "ordy_widget_" + document.Code;
        var request = new CreateSchemaRequest(code, types, design);
        var schema = await SendAsync<ModelSchemaDto>(Models, request, Created).ConfigureAwait(false);
        var rootId = schema.Types.Single(type => type.Code == form.Code).Id;
        var rows = valid.Root.Properties!["cards"];
        var properties = new Dictionary<string, ContentValueInput> { [list.Code] = rows };
        var input = new ContentValueInput { Properties = properties };
        var instance = new CreateContentRequest(schema.Id, rootId, input);
        await SendAsync<ContentRevisionDto>(Items, instance, Created).ConfigureAwait(false);
        var rowId = schema.Types.Single(type => type.Code == "child").Id;
        var helper = new CreateContentRequest(schema.Id, rowId, row);
        await RejectAsync(Items, helper, BadRequest).ConfigureAwait(false);
        var publishWidget = $"{Models}/{schema.ModelPublicId:D}/activations";
        await SendAsync<ActivationDto>(publishWidget, publish, OK).ConfigureAwait(false);
        var targetsPath = Fields + "/targets";
        var targets = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var prefix = $"{schema.ModelPublicId:D}@1:";
        var offered = targets.Where(target => target.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        var onlyWidget = offered.Length == 1 && offered[0].Code == form.Code;
        Check(onlyWidget, "Internal list rows were exposed as widgets.");
        Console.WriteLine("PASS: widget with a nested list accepts values and keeps helper types private.");
    }
}
