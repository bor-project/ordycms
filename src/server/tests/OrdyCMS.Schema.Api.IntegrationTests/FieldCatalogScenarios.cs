using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private const string Fields = Api + "/fields";

    public async Task RunFieldsAsync()
    {
        var prefix = "qa_" + Guid.NewGuid().ToString("N");
        var field = new FieldDefinition { Code = prefix, Name = "Title", Kind = "text", Required = true, Max = "30" };
        var first = await SendAsync<FieldSummary>(Fields, field, Created).ConfigureAwait(false);
        var draft = first.ActiveVersion is null && first.Active is null && first.Latest == field;
        Check(draft, "Field creation changed the definition or selected a version.");
        await RejectAsync(Fields, field, Conflict).ConfigureAwait(false);

        var path = $"{Fields}/{first.PublicId:D}";
        var activate = path + "/activations";
        var versions = path + "/versions";
        var pick = new ActivationRequest("1", "0");
        var selected = await SendAsync<FieldSummary>(activate, pick, OK).ConfigureAwait(false);
        Check(selected.Active == field, "Selecting a field changed the definition.");
        await RejectAsync(activate, pick, Conflict).ConfigureAwait(false);
        var changed = field with { Max = "120", Name = "New title" };
        var request = new CreateFieldVersionRequest("1", "1", changed);
        var updated = await SendAsync<FieldSummary>(versions, request, Created).ConfigureAwait(false);
        var preserved = updated.Latest == changed && updated.LatestVersion == "2" && updated.Active == field
            && updated.ActiveSequence == "1" && updated.ActiveVersion == "1";
        Check(preserved, "Saving an updated definition changed an active version.");
        await RejectAsync(versions, request, Conflict).ConfigureAwait(false);
        var renamed = changed with { Code = prefix + "_other" };
        var invalid = new CreateFieldVersionRequest("1", "2", renamed);
        await RejectAsync(versions, invalid, BadRequest).ConfigureAwait(false);
        var history = await SendAsync<FieldVersion[]>(versions, null, OK).ConfigureAwait(false);
        var immutable = history.Length == 2 && history[0].Definition == changed && history[1].Definition == field;
        Check(immutable, "Field history no longer matches submitted versions.");
        var catalog = await SendAsync<FieldSummary[]>(Fields, null, OK).ConfigureAwait(false);
        var present = catalog.Single(row => row.PublicId == first.PublicId) == updated;
        Check(present, "Field catalog omitted a version.");
        var standard = $"{Models}/{first.PublicId:D}";
        await SendAsync<JsonElement>(standard, null, NotFound).ConfigureAwait(false);
        var ordinarySelect = standard + "/activations";
        await RejectAsync(ordinarySelect, pick, NotFound).ConfigureAwait(false);
        var reservedCode = "ordy_field_" + prefix;
        var reserved = new CreateSchemaRequest(reservedCode, []);
        await RejectAsync(Models, reserved, BadRequest).ConfigureAwait(false);
        await VerifyBoundFieldAsync(first, prefix).ConfigureAwait(false);
        await VerifyNestedAsync(first, prefix).ConfigureAwait(false);
        var release = new ActivationRequest(null, "1");
        var removed = await SendAsync<FieldSummary>(activate, release, OK).ConfigureAwait(false);
        var cleared = removed.Active is null && removed.ActiveVersion is null && removed.ActiveSequence == "2";
        Check(cleared, "Clearing the field selection changed history.");
        Console.WriteLine("PASS: field definitions, independent activation, history, bindings, list quotas and static items.");
    }

    private async Task VerifyBoundFieldAsync(FieldSummary field, string prefix)
    {
        var pin = new FieldReference(field.PublicId, "1");
        var label = new FormField("title", "Title", FieldRef: pin);
        var flag = new FormField("is_static", "Reuse");
        var document = Form("article", "document", [label, flag]);
        var design = new Designer([document], [], [], []);
        var title = new SchemaPropertyInput("title", "title", true);
        var reuse = new SchemaPropertyInput("is_static", "flag");
        var page = new SchemaTypeInput("article", "object", Properties: [title, reuse]);
        var boolean = new SchemaTypeInput("flag", "boolean");
        var text = new SchemaTypeInput("title", "text");
        var missingRule = new CreateSchemaRequest(prefix, [page, text, boolean], design);
        await RejectAsync(Models, missingRule, BadRequest).ConfigureAwait(false);
        var cap = JsonSerializer.SerializeToElement("30");
        var limit = new SchemaRuleInput("max_length", cap);
        var constrained = text with { Constraints = [limit] };
        var request = new CreateSchemaRequest(prefix, [page, constrained, boolean], design);
        var model = await SendAsync<ModelSchemaDto>(Models, request, Created).ConfigureAwait(false);
        var usagePath = $"{Fields}/{field.PublicId:D}/usages";
        var usages = await SendAsync<FieldUsage[]>(usagePath, null, OK).ConfigureAwait(false);
        var placed = usages.Length == 1 && usages[0].ModelPublicId == model.ModelPublicId && usages[0].FieldVersion == "1";
        Check(placed, "Field usage does not point to the pinned schema.");
        var target = $"{model.ModelPublicId:D}@1:article";
        var targetsPath = Fields + "/targets";
        var select = new ActivationRequest("1", "0");
        var activationPath = $"{Models}/{model.ModelPublicId:D}/activations";
        await SendAsync<ActivationDto>(activationPath, select, OK).ConfigureAwait(false);
        var targets = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var listed = targets.Any(row => row.Id == target && row.Level == 1);
        Check(listed, "An active document is missing from field targets.");
        var titleValue = Title("Static article");
        var yes = new ContentValueInput { Value = JsonSerializer.SerializeToElement(true) };
        var values = new Dictionary<string, ContentValueInput>
        {
            ["title"] = titleValue.Properties!["title"],
            ["is_static"] = yes
        };
        var root = new ContentValueInput { Properties = values };
        var pageId = model.Types.Single(type => type.Code == "article").Id;
        var create = new CreateContentRequest(model.Id, pageId, root);
        var empty = Title(" ");
        var blank = new CreateContentRequest(model.Id, pageId, empty);
        await RejectAsync(Items, blank, BadRequest).ConfigureAwait(false);
        var article = await SendAsync<ContentRevisionDto>(Items, create, Created).ConfigureAwait(false);
        var publish = $"{Items}/{article.ContentPublicId:D}/activations";
        var query = $"{Fields}/static-items?target={target}";
        var inactive = await SendAsync<StaticFieldItem[]>(query, null, OK).ConfigureAwait(false);
        Check(inactive.Length == 0, "A static draft was offered without activation.");
        await SendAsync<ActivationDto>(publish, select, OK).ConfigureAwait(false);
        var active = await SendAsync<StaticFieldItem[]>(query, null, OK).ConfigureAwait(false);
        var available = active.Length == 1 && active[0].PublicId == article.ContentPublicId && active[0].Name == "Static article";
        Check(available, "The active static item is missing from the selector.");
        var composition = new SchemaTypeInput("metadata", "object", Properties: [title]);
        var profile = page with { Properties = [reuse] };
        var metadata = Form("metadata", "composition", [label]);
        var bound = Form("article", "document", [flag]) with { Compositions = ["metadata"] };
        var composed = new Designer([metadata, bound], [], [], []);
        var next = new CreateSchemaVersionRequest("1", "1", [profile, constrained, boolean, composition], composed);
        var modelPath = $"{Models}/{model.ModelPublicId:D}/versions";
        await SendAsync<ModelSchemaDto>(modelPath, next, Created).ConfigureAwait(false);
        var all = await SendAsync<FieldUsage[]>(usagePath, null, OK).ConfigureAwait(false);
        var inherited = all.Single(row => row.TypeCode == "article" && row.Version == "2");
        var found = inherited.OwnerTypeCode == "metadata" && inherited.Path.SequenceEqual(["article", "metadata"])
            && all.Any(row => row.TypeCode == "article" && row.Version == "1");
        Check(found, "Inherited and directly placed field usages were not preserved.");
        await VerifyListAsync(prefix, target, article.ContentPublicId).ConfigureAwait(false);
    }

    private async Task VerifyListAsync(string prefix, string target, Guid articleId)
    {
        var quota = new FieldListRule(target, "1", "2");
        var list = new FieldDefinition
        {
            Code = prefix + "_list", Name = "Related", Kind = "list", Level = 1, Rules = [quota], StaticItems = true
        };
        var field = await SendAsync<FieldSummary>(Fields, list, Created).ConfigureAwait(false);
        var select = new ActivationRequest("1", "0");
        var activate = $"{Fields}/{field.PublicId:D}/activations";
        await SendAsync<FieldSummary>(activate, select, OK).ConfigureAwait(false);
        var tag = new SchemaPropertyInput("type", "target", true);
        var value = new SchemaPropertyInput("value", "text", true);
        var source = new SchemaPropertyInput("static_id", "text");
        var child = new SchemaTypeInput("row", "object", Properties: [tag, value, source]);
        var text = new SchemaTypeInput("text", "text");
        var code = JsonSerializer.SerializeToElement(target);
        var allowed = new SchemaTypeInput("target", "text", Enumeration: [code]);
        var entries = new SchemaTypeInput("rows", "array", "row");
        var cards = new SchemaPropertyInput("cards", "rows", true);
        var page = new SchemaTypeInput("page", "object", Properties: [cards]);
        var pin = new FieldReference(field.PublicId, "1");
        var bound = new FormField("cards", "Cards", FieldRef: pin);
        var parent = Form("page", "document", [bound]);
        var controls = child.Properties!.Select(prop => new FormField(prop.Code, prop.Code)).ToArray();
        var row = Form("row", "element", controls);
        var designer = new Designer([parent, row], [], [], []);
        var codeName = prefix + "_list";
        var schema = new CreateSchemaRequest(codeName, [child, text, allowed, entries, page], designer);
        var model = await SendAsync<ModelSchemaDto>(Models, schema, Created).ConfigureAwait(false);
        var publish = $"{Models}/{model.ModelPublicId:D}/activations";
        await SendAsync<ActivationDto>(publish, select, OK).ConfigureAwait(false);
        var targetsPath = Fields + "/targets";
        var targets = await SendAsync<FieldTarget[]>(targetsPath, null, OK).ConfigureAwait(false);
        var generated = $"{model.ModelPublicId:D}@1:row";
        var hidden = targets.All(type => type.Id != generated);
        Check(hidden, "An internal list row was offered as a reusable widget.");
        var pageId = model.Types.Single(type => type.Code == "page").Id;
        var local = ListItem(target, null);
        var shared = ListItem(target, articleId);
        var other = Guid.NewGuid();
        var unknown = ListItem(target, other);
        var missing = ListInput([]);
        var overflow = ListInput([local, local, local]);
        var duplicate = ListInput([shared, shared]);
        var invalid = ListInput([unknown]);
        var valid = ListInput([local, shared]);
        await RejectAsync(Items, missing, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, overflow, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, duplicate, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, invalid, BadRequest).ConfigureAwait(false);
        await SendAsync<ContentRevisionDto>(Items, valid, Created).ConfigureAwait(false);

        CreateContentRequest ListInput(ContentValueInput[] items)
        {
            var values = new ContentValueInput { Items = items };
            var map = new Dictionary<string, ContentValueInput> { ["cards"] = values };
            var root = new ContentValueInput { Properties = map };
            return new CreateContentRequest(model.Id, pageId, root);
        }
    }

    private async Task VerifyNestedAsync(FieldSummary field, string prefix)
    {
        var scalarId = $"{field.PublicId:D}@1";
        var scalar = new FieldListRule(scalarId, "1", "1");
        var inner = new FieldDefinition
        {
            Code = prefix + "_child", Name = "Child", Kind = "list", Rules = [scalar], Required = true
        };
        var first = await SendAsync<FieldSummary>(Fields, inner, Created).ConfigureAwait(false);
        var childId = $"{first.PublicId:D}@1";
        var extra = new FieldListRule(scalarId);
        var child = new FieldListRule(childId);
        var outer = new FieldDefinition
        {
            Code = prefix + "_outer", Name = "Parent", Kind = "list", Nested = true, Rules = [extra, child]
        };
        var second = await SendAsync<FieldSummary>(Fields, outer, Created).ConfigureAwait(false);

        var text = new SchemaTypeInput("text", "text");
        var scalarCode = JsonSerializer.SerializeToElement(scalarId);
        var childCode = JsonSerializer.SerializeToElement(childId);
        var innerTag = new SchemaTypeInput("inner_tag", "text", Enumeration: [scalarCode]);
        var outerTag = new SchemaTypeInput("outer_tag", "text", Enumeration: [scalarCode, childCode]);
        var innerType = new SchemaPropertyInput("type", "inner_tag", true);
        var outerType = new SchemaPropertyInput("type", "outer_tag", true);
        var value = new SchemaPropertyInput("value", "text", true);
        var members = new SchemaPropertyInput("children_1", "inner");
        var childRow = new SchemaTypeInput("child", "object", Properties: [innerType, value]);
        var row = new SchemaTypeInput("row", "object", Properties: [outerType, value, members]);
        var innerArray = new SchemaTypeInput("inner", "array", "child");
        var outerArray = new SchemaTypeInput("outer", "array", "row");
        var list = new SchemaPropertyInput("cards", "outer");
        var document = new SchemaTypeInput("doc", "object", Properties: [list]);
        var tag = new FormField("type", "Type");
        var entry = new FormField("value", "Value");
        var pin = new FieldReference(second.PublicId, "1");
        var bound = new FormField("cards", "Cards", FieldRef: pin);
        var pageForm = Form("doc", "document", [bound]);
        var childForm = Form("child", "element", [tag, entry]);
        var missing = new FormField("children_1", "Nested");
        var wrong = Form("row", "element", [tag, entry, missing]);
        var invalid = new Designer([pageForm, childForm, wrong], [], [], []);
        var types = new[] { text, innerTag, outerTag, childRow, row, innerArray, outerArray, document };
        var code = prefix + "_nested";
        var request = new CreateSchemaRequest(code, types, invalid);
        await RejectAsync(Models, request, BadRequest).ConfigureAwait(false);

        var nestedPin = new FieldReference(first.PublicId, "1");
        var control = missing with { FieldRef = nestedPin };
        var parent = Form("row", "element", [tag, entry, control]);
        var designer = new Designer([pageForm, childForm, parent], [], [], []);
        var create = request with { Designer = designer };
        var schema = await SendAsync<ModelSchemaDto>(Models, create, Created).ConfigureAwait(false);
        var pathToNested = $"{Fields}/{first.PublicId:D}/usages";
        var usages = await SendAsync<FieldUsage[]>(pathToNested, null, OK).ConfigureAwait(false);
        Check(usages.Length == 0, "Internal list rows must not appear as form placements.");
        var pageId = schema.Types.Single(type => type.Code == "doc").Id;
        var item = ListItem(scalarId, null);
        var nested = new ContentValueInput { Items = [item] };
        var empty = new ContentValueInput { Items = [] };
        var missingChild = Content(childId, null);
        var wrongChild = Content(scalarId, nested);
        var tooFew = Content(childId, empty);
        var valid = Content(childId, nested);
        await RejectAsync(Items, missingChild, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, wrongChild, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, tooFew, BadRequest).ConfigureAwait(false);
        var saved = await SendAsync<ContentRevisionDto>(Items, valid, Created).ConfigureAwait(false);

        var path = $"{Items}/{saved.ContentPublicId:D}/revisions";
        var changedType = new ContentValueInput { Value = scalarCode };
        var replacement = new ContentReplacement("/cards/0/type", changedType);
        var conflict = new CreateRevisionRequest("1", "1", [replacement]);
        await RejectAsync(path, conflict, BadRequest).ConfigureAwait(false);
        var longValue = new string('a', 31);
        var invalidChild = Change(longValue);
        await RejectAsync(path, invalidChild, BadRequest).ConfigureAwait(false);
        var corrected = Change("Updated");
        var updated = await SendAsync<ContentRevisionDto>(path, corrected, Created).ConfigureAwait(false);
        Check(updated.Version == "2", "Rejected nested list edits changed the revision sequence.");
        await VerifyNestedWidgetAsync(second, create, valid, item).ConfigureAwait(false);
        Console.WriteLine("PASS: optional nested list bindings, required branches and pinned scalar rules on partial edits.");

        CreateContentRequest Content(string target, ContentValueInput? children)
        {
            var properties = new Dictionary<string, ContentValueInput>
            {
                ["type"] = new() { Value = JsonSerializer.SerializeToElement(target) },
                ["value"] = new() { Value = JsonSerializer.SerializeToElement("") }
            };
            if (children is not null)
            {
                properties["children_1"] = children;
            }
            var input = new ContentValueInput { Properties = properties };
            var cards = new ContentValueInput { Items = [input] };
            var map = new Dictionary<string, ContentValueInput> { ["cards"] = cards };
            var root = new ContentValueInput { Properties = map };
            return new CreateContentRequest(schema.Id, pageId, root);
        }

        static CreateRevisionRequest Change(string text)
        {
            var input = new ContentValueInput { Value = JsonSerializer.SerializeToElement(text) };
            var change = new ContentReplacement("/cards/0/children_1/0/value", input);
            return new CreateRevisionRequest("1", "1", [change]);
        }
    }

    private static ContentValueInput ListItem(string target, Guid? id)
    {
        var values = new Dictionary<string, ContentValueInput>
        {
            ["type"] = new() { Value = JsonSerializer.SerializeToElement(target) },
            ["value"] = new() { Value = JsonSerializer.SerializeToElement("Article") }
        };
        if (id.HasValue)
        {
            values["static_id"] = new ContentValueInput { Value = JsonSerializer.SerializeToElement(id.Value) };
        }
        return new ContentValueInput { Properties = values };
    }

    private static FormType Form(string code, string role, FormField[] fields)
    {
        var group = new FormGroup("Group", fields);
        var tab = new FormTab("Tab", [group]);
        return new FormType(code, code, role, [], [], [tab]);
    }
}
