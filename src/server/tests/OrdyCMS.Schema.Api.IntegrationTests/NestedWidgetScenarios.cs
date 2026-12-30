using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    public async Task RunNestedWidgetsAsync()
    {
        var id = Guid.NewGuid();
        var parentCode = $"panel_{id:N}";
        var itemCode = $"note_{id:N}";
        var pageCode = $"article_{id:N}";
        var siteCode = $"news_{id:N}";
        var title = new FieldDefinition { Name = "Title", Code = "title", Kind = "text", Required = true };
        var panel = new Blueprint("widget", parentCode, "Panel", [title], [], [], 0, 0);
        var draft = await SendAsync<ModelSchemaDto>(Blueprints, panel, Created).ConfigureAwait(false);
        var parentId = draft.ModelPublicId;
        var secondPanel = panel with { Code = $"second_{id:N}" };
        var other = await SendAsync<ModelSchemaDto>(Blueprints, secondPanel, Created).ConfigureAwait(false);
        var question = title with { Name = "Question", Code = "question", Required = false };
        var note = panel with
        {
            Fields = [question, title],
            Code = itemCode, Name = "Note", IsPrivate = true, AllowedParents = [parentId, other.ModelPublicId]
        };
        var invalidParents = new[]
        {
            note with { AllowedParents = [] },
            note with { AllowedParents = [Guid.NewGuid()] },
            note with { AllowedParents = [parentId, parentId] },
            note with { IsPrivate = false }
        };
        foreach (var invalid in invalidParents)
        {
            await RejectAsync(Blueprints, invalid, BadRequest).ConfigureAwait(false);
        }

        var item = await SendAsync<ModelSchemaDto>(Blueprints, note, Created).ConfigureAwait(false);
        await PublishBlueprintAsync(item).ConfigureAwait(false);
        var pin = new ChildRule(item.ModelPublicId, "1", false, false);
        var entries = new RegionRule("entries", "Notes", 12, [pin], 1, 2);
        var secondary = new RegionRule("secondary", "More notes", 12, [pin], 0, 1);
        var composition = panel with { Fields = [], Regions = [entries, secondary] };
        var revisions = $"{Blueprints}/{parentId:D}/versions";
        var unrelated = composition with { Code = $"unrelated_{id:N}" };
        var forged = pin with { Target = note with { IsPrivate = false, AllowedParents = [] } };
        var privatePage = new Blueprint("page", pageCode, "Article", [], [], [forged], 1, 1);
        await RejectAsync(Blueprints, unrelated, BadRequest).ConfigureAwait(false);
        await RejectAsync(Blueprints, privatePage, BadRequest).ConfigureAwait(false);
        var invalidLists = new[]
        {
            composition with { Regions = [entries, entries] },
            composition with { Regions = [entries with { Code = "children" }] },
            composition with { Regions = [entries with { Width = 6 }] },
            panel with { Regions = [entries with { Code = "title" }] },
            composition with { IsPrivate = true, AllowedParents = [parentId] }
        };
        foreach (var invalid in invalidLists)
        {
            var change = new CreateBlueprintVersionRequest("1", "1", invalid);
            await RejectAsync(revisions, change, BadRequest).ConfigureAwait(false);
        }

        var request = new CreateBlueprintVersionRequest("1", "1", composition);
        var parent = await SendAsync<ModelSchemaDto>(revisions, request, Created).ConfigureAwait(false);
        var root = parent.Types.Single(type => type.Code == parentCode);
        var listOnly = root.Properties.Count == 2 && root.Properties.All(field => field.Code is "entries" or "secondary");
        Check(listOnly, "A widget containing only named lists must not require a page skeleton.");
        await PublishBlueprintAsync(parent).ConfigureAwait(false);
        var owner = new ChildRule(parentId, parent.Version, true, true);
        var containsOwner = new RegionRule("panels", "Panels", 12, [owner], 1, 1);
        var self = composition with { Regions = [containsOwner] };
        var selfCycle = new CreateBlueprintVersionRequest("2", "2", self);
        await RejectAsync(revisions, selfCycle, BadRequest).ConfigureAwait(false);
        var itemVersions = $"{Blueprints}/{item.ModelPublicId:D}/versions";
        var backEdge = note with { Regions = [containsOwner] };
        var indirectCycle = new CreateBlueprintVersionRequest("1", "1", backEdge);
        await RejectAsync(itemVersions, indirectCycle, BadRequest).ConfigureAwait(false);

        var article = privatePage with { Children = [owner] };
        var page = await SendAsync<ModelSchemaDto>(Blueprints, article, Created).ConfigureAwait(false);
        await PublishBlueprintAsync(page).ConfigureAwait(false);
        var pageAsParent = note with { AllowedParents = [page.ModelPublicId] };
        var invalidParent = new CreateBlueprintVersionRequest("1", "1", pageAsParent);
        await RejectAsync(itemVersions, invalidParent, BadRequest).ConfigureAwait(false);
        var pages = new ChildRule(page.ModelPublicId, page.Version, true, false);
        var main = new RegionRule("children", "Page", 12, [], 0, 0);
        var siteSchema = new Blueprint("site", siteCode, "News", [], [], [pages], 1, 2, [main]);
        var forbiddenSidebar = siteSchema with { Regions = [main, entries] };
        await RejectAsync(Blueprints, forbiddenSidebar, BadRequest).ConfigureAwait(false);
        var site = await SendAsync<ModelSchemaDto>(Blueprints, siteSchema, Created).ConfigureAwait(false);
        await PublishBlueprintAsync(site).ConfigureAwait(false);
        var projected = site.Designer!.Blueprint!.Children.Single().Target!.Children.Single().Target!;
        var projectedRules = projected.Regions!.SelectMany(region => region.Children).ToArray();
        var hasPins = projectedRules.Length == 2 && projectedRules.All(rule =>
            rule.PublicId == item.ModelPublicId && rule.Version == "1" && rule.Target?.IsPrivate == true
            && site.Types.Count(type => type.Code == rule.TypeCode) == 1);
        Check(hasPins, "A site must project private descendants and preserve both list rules.");
        var ruleJson = JsonSerializer.SerializeToElement(projectedRules[1], JsonSerializerOptions.Web);
        var instanceOnly = !ruleJson.TryGetProperty("allowStatic", out _);
        Check(instanceOnly, "Static status belongs to an instance and must not appear in the child rule.");

        var next = note with { AllowedParents = [other.ModelPublicId] };
        var restrict = new CreateBlueprintVersionRequest("1", "1", next);
        var updated = await SendAsync<ModelSchemaDto>(itemVersions, restrict, Created).ConfigureAwait(false);
        var catalog = await SendAsync<BlueprintSummary[]>(Blueprints + "?kind=widget", null, OK).ConfigureAwait(false);
        var summary = catalog.Single(row => row.PublicId == item.ModelPublicId);
        var unchanged = summary.IsPrivate && summary.ActiveIsPrivate && summary.ActiveVersion == "1"
            && summary.AllowedParents is [var allowed] && allowed == other.ModelPublicId
            && summary.ActiveAllowedParents.Contains(parentId);
        Check(unchanged, "The widget catalog must distinguish draft and published parent permissions.");
        var activations = $"{Models}/{item.ModelPublicId:D}/activations";
        var activate = new ActivationRequest(updated.Version, "1");
        await SendAsync<ActivationDto>(activations, activate, OK).ConfigureAwait(false);
        var newPin = pin with { Version = updated.Version };
        var newList = entries with { Children = [newPin] };
        var incompatible = composition with { Regions = [newList] };
        var forbidden = new CreateBlueprintVersionRequest("2", "2", incompatible);
        await RejectAsync(revisions, forbidden, BadRequest).ConfigureAwait(false);
        var alternate = secondPanel with { Regions = [newList] };
        var alternateRequest = new CreateBlueprintVersionRequest("1", "1", alternate);
        var alternatePath = $"{Blueprints}/{other.ModelPublicId:D}/versions";
        await SendAsync<ModelSchemaDto>(alternatePath, alternateRequest, Created).ConfigureAwait(false);
        Console.WriteLine("PASS: direct parent restrictions, pinned private widgets, isolated drafts and cyclic schema rejection.");

        await CheckNestedInstancesAsync(site, parent, item, id).ConfigureAwait(false);
        await CheckWidgetDepthAsync(parent, id).ConfigureAwait(false);
    }

    private async Task CheckWidgetDepthAsync(ModelSchemaDto parent, Guid id)
    {
        var current = parent;
        for (var depth = 3; depth <= 9; depth++)
        {
            var code = $"level{depth}_{id:N}";
            var child = new ChildRule(current.ModelPublicId, current.Version, true, true);
            var list = new RegionRule("blocks", "Blocks", 12, [child], 1, 1);
            var widget = new Blueprint("widget", code, "Container", [], [], [], 0, 0, [list]);
            if (depth == 9)
            {
                await RejectAsync(Blueprints, widget, BadRequest).ConfigureAwait(false);
                break;
            }
            current = await SendAsync<ModelSchemaDto>(Blueprints, widget, Created).ConfigureAwait(false);
            await PublishBlueprintAsync(current).ConfigureAwait(false);
        }
        Console.WriteLine("PASS: eight nested widget levels are allowed and the ninth is rejected.");
    }

    private async Task CheckNestedInstancesAsync(
        ModelSchemaDto site,
        ModelSchemaDto parent,
        ModelSchemaDto item,
        Guid id)
    {
        var itemCode = item.Designer!.Blueprint!.Code;
        var parentCode = parent.Designer!.Blueprint!.Code;
        var siteCode = site.Designer!.Blueprint!.Code;
        var pageCode = site.Designer.Blueprint.Children.Single().Target!.Code;
        var siteId = site.Types.Single(type => type.Code == siteCode).Id;
        var parentId = parent.Types.Single(type => type.Code == parentCode).Id;
        var noteId = item.Types.Single(type => type.Code == itemCode).Id;
        var alias = parent.Designer.Blueprint.Regions![0].Children[0].TypeCode;
        var projectedId = parent.Types.Single(type => type.Code == alias).Id;

        var local = Title("Local");
        var direct = new CreateContentRequest(item.Id, noteId, local);
        var standalone = direct with { IsStatic = true };
        var projected = new CreateContentRequest(parent.Id, projectedId, local);
        await RejectAsync(Items, direct, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, standalone, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, projected, BadRequest).ConfigureAwait(false);

        var values = new Dictionary<string, ContentValueInput>
        {
            ["title"] = Scalar("Second field"),
            ["question"] = Scalar("Shared")
        };
        var reusable = new ContentValueInput { Properties = values, MakeStatic = true };
        var empty = ParentRequest([], []);
        var invalid = ParentRequest([], [reusable]);
        var overLimit = ParentRequest([reusable, local, local], []);
        await RejectAsync(Items, empty, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, invalid, BadRequest).ConfigureAwait(false);
        await RejectAsync(Items, overLimit, BadRequest).ConfigureAwait(false);
        var picker = $"{Models}/{item.ModelPublicId:D}/static?version=1&code={itemCode}";
        var none = await SendAsync<StaticInstanceDto[]>(picker, null, OK).ConfigureAwait(false);
        var rolledBack = none.Length == 0;
        Check(rolledBack, "An invalid list must not leak a private static instance.");

        var siteRequest = SiteRequest(reusable, local);
        var first = await SendAsync<ContentRevisionDto>(Items, siteRequest, Created).ConfigureAwait(false);
        var published = await SendAsync<StaticInstanceDto[]>(picker, null, OK).ConfigureAwait(false);
        var shared = published.Single();
        var visible = shared.IsPublished && shared.Name == "Shared";
        Check(visible, "A private child must be listed under its pinned version using the first visible text field in schema order.");
        var link = new ContentValueInput { InstancePublicId = shared.PublicId };
        var wrongType = ParentRequest([local], []) with { IsStatic = true };
        var wrongInstance = await SendAsync<ContentRevisionDto>(Items, wrongType, Created).ConfigureAwait(false);
        await SelectAsync(wrongInstance, "0").ConfigureAwait(false);
        var wrongLink = new ContentValueInput { InstancePublicId = wrongInstance.ContentPublicId };
        var invalidSelection = ParentRequest([local], [wrongLink]);
        await RejectAsync(Items, invalidSelection, BadRequest).ConfigureAwait(false);

        var address = $"{Items}/{first.ContentPublicId:D}/revisions";
        var entries = new[] { "children", "0", pageCode, "children", "0", parentCode, "entries" };
        var path = $"/children/0/{pageCode}/children/0/{parentCode}/entries/1/{itemCode}/title";
        var title = Scalar("Updated");
        var edit = new ContentReplacement(path, title);
        var change = new CreateRevisionRequest("1", "1", [edit]);
        var second = await SendAsync<ContentRevisionDto>(address, change, Created).ConfigureAwait(false);
        var before = await ValueAtAsync(first, entries).ConfigureAwait(false);
        var after = await ValueAtAsync(second, entries).ConfigureAwait(false);
        var isolated = first.ModelVersionId == site.Id && second.ModelVersionId == site.Id
            && before.Id != after.Id && before.Items[0].ValueId == after.Items[0].ValueId
            && before.Items[1].ValueId != after.Items[1].ValueId;
        Check(isolated, "Editing one nested item should copy only that item and its ancestors.");

        var source = $"{Items}/{shared.PublicId:D}";
        var removal = source + "/removals";
        var remove = new RemoveContentRequest("1", "1");
        await RejectAsync(removal, remove, Conflict).ConfigureAwait(false);
        var activations = source + "/activations";
        var withdraw = new ActivationRequest(null, "1");
        await SendAsync<ActivationDto>(activations, withdraw, OK).ConfigureAwait(false);
        var publishOwner = $"{Items}/{first.ContentPublicId:D}/activations";
        var publish = new ActivationRequest(second.Version, "0");
        await RejectAsync(publishOwner, publish, Conflict).ConfigureAwait(false);
        var restore = new ActivationRequest(shared.Version, "2");
        await SendAsync<ActivationDto>(activations, restore, OK).ConfigureAwait(false);
        await SelectAsync(second, "0").ConfigureAwait(false);
        var allowed = ParentRequest([link], [local]);
        var another = await SendAsync<ContentRevisionDto>(Items, allowed, Created).ConfigureAwait(false);
        var ownerRevisions = $"{Items}/{another.ContentPublicId:D}/revisions";
        var secondaryPath = $"/secondary/0/{itemCode}";
        var makeStatic = local with { MakeStatic = true };
        var promote = new ContentReplacement(secondaryPath, makeStatic);
        var promotion = new CreateRevisionRequest("1", "1", [promote]);
        var promoted = await SendAsync<ContentRevisionDto>(ownerRevisions, promotion, Created).ConfigureAwait(false);
        var original = await ValueAtAsync(another, "secondary", "0", itemCode).ConfigureAwait(false);
        var converted = await ValueAtAsync(promoted, "secondary", "0", itemCode).ConfigureAwait(false);
        var newInstance = converted.Instance ?? throw new InvalidOperationException("Missing promoted instance.");
        var independent = original.InstancePublicId is null && original.Properties.Count == 1
            && newInstance.PublicId != shared.PublicId && newInstance.IsPublished && newInstance.Name == "Local";
        Check(independent, "Converting a local note must publish a new static instance and preserve the original revision.");
        var promotedUsages = $"{Items}/{newInstance.PublicId:D}/usages";
        var drafts = await SendAsync<InstanceUsageDto[]>(promotedUsages, null, OK).ConfigureAwait(false);
        var pending = drafts is [{ IsPublished: false, Slot: "secondary:0", Version: "2" }]
            && drafts[0].PublicId == another.ContentPublicId;
        Check(pending, "The second list must report its draft placement before the parent is published.");
        await SelectAsync(promoted, "0").ConfigureAwait(false);
        var owners = await SendAsync<InstanceUsageDto[]>(promotedUsages, null, OK).ConfigureAwait(false);
        var placed = owners is [{ IsPublished: true, Slot: "secondary:0", Version: "2" }]
            && owners[0].PublicId == another.ContentPublicId;
        Check(placed, "The new static instance must report its exact position in the second list.");

        var selectExisting = new ContentReplacement(secondaryPath, link);
        var selection = new CreateRevisionRequest("2", "2", [selectExisting]);
        var selected = await SendAsync<ContentRevisionDto>(ownerRevisions, selection, Created).ConfigureAwait(false);
        await SelectAsync(selected, "1").ConfigureAwait(false);
        var remaining = await SendAsync<InstanceUsageDto[]>(promotedUsages, null, OK).ConfigureAwait(false);
        var detached = remaining.Length == 0;
        Check(detached, "After replacement the historical placement must not count as a current usage.");
        var location = source + "/usages";
        var usages = await SendAsync<InstanceUsageDto[]>(location, null, OK).ConfigureAwait(false);
        var positions = usages.Where(row => row.PublicId == another.ContentPublicId && row.Version == "3")
            .Select(row => row.Slot).ToHashSet();
        var exact = usages.Length == 3 && usages.All(row => row.IsPublished)
            && usages.Any(row => row.PublicId == first.ContentPublicId && row.Version == "2"
                && row.Page == "0" && row.Slot == "children:0/entries:0")
            && positions.Contains("entries:0") && positions.Contains("secondary:0");
        Check(exact, "Usages must locate the private instance on the published site and in both widget lists.");
        var blocked = new ActivationRequest(null, "3");
        await RejectAsync(activations, blocked, Conflict).ConfigureAwait(false);
        var stillUsed = new RemoveContentRequest("1", "3");
        await RejectAsync(removal, stillUsed, Conflict).ConfigureAwait(false);

        var revisions = source + "/revisions";
        var newTitle = Scalar("Republished");
        var replace = new ContentReplacement("/title", newTitle);
        var update = new CreateRevisionRequest("1", "1", [replace]);
        var draft = await SendAsync<ContentRevisionDto>(revisions, update, Created).ConfigureAwait(false);
        var nestedPath = new[] { "children", "0", pageCode, "children", "0", parentCode, "entries", "0", itemCode };
        var previous = await ValueAtAsync(second, nestedPath).ConfigureAwait(false);
        var pinned = draft.IsStatic && draft.ModelVersionId == item.Id && previous.Instance == shared;
        Check(pinned, "Editing a shared child must leave published placements intact until publication.");
        await SelectAsync(draft, "3").ConfigureAwait(false);
        var current = await ValueAtAsync(second, nestedPath).ConfigureAwait(false);
        var reused = await ValueAtAsync(selected, "entries", "0", itemCode).ConfigureAwait(false);
        var secondary = await ValueAtAsync(selected, "secondary", "0", itemCode).ConfigureAwait(false);
        var resolved = current.Id == previous.Id && current.Instance?.RootValueId == draft.RootValueId
            && current.Instance == reused.Instance && current.Instance == secondary.Instance;
        Check(resolved, "Both owners must follow the newly published child without copying their values.");
        Console.WriteLine("PASS: static creation and reuse across lists, immutable edits, deep usages and publication guards.");

        CreateContentRequest ParentRequest(ContentValueInput[] values, ContentValueInput[] extraNotes)
        {
            var fields = new Dictionary<string, ContentValueInput>
            {
                ["entries"] = Notes(values),
                ["secondary"] = Notes(extraNotes)
            };
            var input = new ContentValueInput { Properties = fields };
            return new CreateContentRequest(parent.Id, parentId, input);
        }

        ContentValueInput Notes(ContentValueInput[] values)
        {
            var rows = values.Select(value =>
            {
                var cell = new Dictionary<string, ContentValueInput> { [itemCode] = value };
                return new ContentValueInput { Properties = cell };
            }).ToArray();
            return new ContentValueInput { Items = rows };
        }

        CreateContentRequest SiteRequest(ContentValueInput firstNote, ContentValueInput secondNote)
        {
            var host = $"nested-{id:N}.example.org";
            var panel = ParentRequest([firstNote, secondNote], []);
            var section = new Dictionary<string, ContentValueInput> { [parentCode] = panel.Root };
            var widget = new ContentValueInput { Properties = section };
            var fields = new Dictionary<string, ContentValueInput>
            {
                ["children"] = new() { Items = [widget] },
                ["skeleton"] = Skeleton()
            };
            var route = new Dictionary<string, ContentValueInput>
            {
                [pageCode] = new() { Properties = fields },
                ["path"] = Scalar("/")
            };
            var row = new ContentValueInput { Properties = route };
            var values = new Dictionary<string, ContentValueInput>
            {
                ["site_name"] = Scalar("News"),
                ["domain"] = Scalar(host),
                ["skeleton"] = Skeleton(),
                ["children"] = new() { Items = [row] }
            };
            var root = new ContentValueInput { Properties = values };
            return new CreateContentRequest(site.Id, siteId, root);
        }

        static ContentValueInput Skeleton()
        {
            var parts = new Dictionary<string, ContentValueInput>
            {
                ["key"] = Scalar("children"),
                ["width"] = Scalar("12")
            };
            var row = new ContentValueInput { Properties = parts };
            return new ContentValueInput { Items = [row] };
        }

        static ContentValueInput Scalar(string text)
        {
            var value = JsonSerializer.SerializeToElement(text);
            return new ContentValueInput { Value = value };
        }
    }
}
