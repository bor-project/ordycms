using System.Net.Http.Json;
using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    public async Task RunStaticWidgetsAsync(PageFixture fixture)
    {
        var oldPage = fixture.Published;
        var slot = oldPage.Designer!.Page!.Slots[0] with { Version = "2" };
        var widgetModel = $"{Models}/{slot.PublicId:D}/versions/{slot.Version}";
        var widget = await SendAsync<ModelSchemaDto>(widgetModel, null, OK).ConfigureAwait(false);
        var run = Guid.NewGuid();
        var pageCode = $"shared_{run:N}";
        var other = slot with { Code = "right", Label = "Right" };
        var design = new PageDefinition(pageCode, "Contacts", [slot, other]);
        var page = await SendAsync<ModelSchemaDto>(Pages, design, Created).ConfigureAwait(false);
        var pageActivation = $"{Models}/{page.ModelPublicId:D}/activations";
        var publish = new ActivationRequest("1", "0");
        await SendAsync<ActivationDto>(pageActivation, publish, OK).ConfigureAwait(false);
        var siteCode = $"network_{run:N}";
        var home = new SiteNode("home", "Home", page.ModelPublicId, "1", null, "");
        var about = new SiteNode("about", "About", page.ModelPublicId, "1", "home", "about");
        var tree = new SiteDefinition(siteCode, "Network", [home, about]);
        var site = await SendAsync<ModelSchemaDto>(Sites, tree, Created).ConfigureAwait(false);
        var siteActivation = $"{Models}/{site.ModelPublicId:D}/activations";
        await SendAsync<ActivationDto>(siteActivation, publish, OK).ConfigureAwait(false);

        var contact = Contact("first@example.org");
        var local = Contact("local@example.org");
        var widgetCode = widget.Designer!.Widget!.Code;
        var type = widget.Types.Single(t => t.Code == widgetCode);
        var privateRequest = new CreateContentRequest(widget.Id, type.Id, contact);
        var privateWidget = await SendAsync<ContentRevisionDto>(Items, privateRequest, Created).ConfigureAwait(false);
        await SelectAsync(privateWidget, "0").ConfigureAwait(false);
        var request = privateRequest with { IsStatic = true };
        var first = await SendAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        var source = $"{Items}/{first.ContentPublicId:D}";
        var revisions = source + "/revisions";
        var activations = source + "/activations";
        var usages = source + "/usages";
        var catalog = $"{Models}/{slot.PublicId:D}/static?version={slot.Version}";
        var firstPath = revisions + "/1";
        var saved = await SendAsync<ContentRevisionDto>(firstPath, null, OK).ConfigureAwait(false);
        var header = await SendAsync<ContentItemDto>(source, null, OK).ConfigureAwait(false);
        var marked = first.IsStatic && saved.IsStatic && header.IsStatic && !privateWidget.IsStatic;
        Check(marked, "The static flag must be independent of any widget name.");
        var rows = await SendAsync<StaticInstanceDto[]>(catalog, null, OK).ConfigureAwait(false);
        var unavailableOptions = rows.Length == 0;
        Check(unavailableOptions, "Draft and private widgets must be excluded from the picker.");
        var drafts = $"{catalog}&includeDrafts=true&code={widgetCode}";
        var draftRows = await SendAsync<StaticInstanceDto[]>(drafts, null, OK).ConfigureAwait(false);
        var draft = draftRows.Single();
        var visible = !draft.IsPublished && draft.PublicId == first.ContentPublicId && draft.Name == "first@example.org";
        Check(visible, "The draft picker must use the widget's own text and exclude local instances.");
        var link = new ContentValueInput { InstancePublicId = first.ContentPublicId };
        var ordinary = new ContentValueInput { InstancePublicId = privateWidget.ContentPublicId };
        var absent = new ContentValueInput { InstancePublicId = Guid.NewGuid() };
        var mixed = new ContentValueInput { InstancePublicId = first.ContentPublicId, Properties = local.Properties };
        var shared = PageRequest(page, link);
        await RejectAsync(Items, shared, BadRequest).ConfigureAwait(false);
        await SelectAsync(first, "0").ConfigureAwait(false);
        foreach (var invalid in new[] { ordinary, absent, mixed })
        {
            var bad = PageRequest(page, invalid);
            await RejectAsync(Items, bad, BadRequest).ConfigureAwait(false);
        }
        var wrongVersion = PageRequest(oldPage, link);
        await RejectAsync(Items, wrongVersion, BadRequest).ConfigureAwait(false);
        var unrelatedWidget = await CreateUnrelatedWidgetAsync().ConfigureAwait(false);
        var wrongType = PageRequest(oldPage, unrelatedWidget);
        await RejectAsync(Items, wrongType, BadRequest).ConfigureAwait(false);
        var badRoot = privateRequest with { Root = link };
        await RejectAsync(Items, badRoot, BadRequest).ConfigureAwait(false);
        var earlier = $"{Models}/{slot.PublicId:D}/static?version=1";
        var unrelated = await SendAsync<StaticInstanceDto[]>(earlier, null, OK).ConfigureAwait(false);
        var filtered = unrelated.Length == 0;
        Check(filtered, "The picker included a widget from another schema version.");
        Console.WriteLine("PASS: static widget names, publication, slot versions and invalid reference inputs.");

        var article = await SendAsync<ContentRevisionDto>(Items, shared, Created).ConfigureAwait(false);
        var homeSlots = Slots(link, local);
        var aboutSlots = Slots(local, link);
        var oneSite = SiteRequest("one", homeSlots, aboutSlots);
        var twoSite = SiteRequest("two", homeSlots, aboutSlots);
        var one = await SendAsync<ContentRevisionDto>(Items, oneSite, Created).ConfigureAwait(false);
        var two = await SendAsync<ContentRevisionDto>(Items, twoSite, Created).ConfigureAwait(false);
        var pending = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var unpublished = pending.Length == 5 && pending.All(row => !row.IsPublished);
        Check(unpublished, "The usage list must distinguish draft placements.");
        await SelectAsync(article, "0").ConfigureAwait(false);
        await SelectAsync(one, "0").ConfigureAwait(false);
        await SelectAsync(two, "0").ConfigureAwait(false);
        var live = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var expected = new (Guid Id, string? Page, string? Slot)[]
        {
            (article.ContentPublicId, null, "left"),
            (one.ContentPublicId, "home", "left"),
            (one.ContentPublicId, "about", "right"),
            (two.ContentPublicId, "home", "left"),
            (two.ContentPublicId, "about", "right")
        };
        var positions = live.Select(row => (row.PublicId, row.Page, row.Slot)).ToHashSet();
        var matched = live.Length == expected.Length && positions.SetEquals(expected)
            && live.All(row => row.IsPublished && row.Version == "1");
        Check(matched, "Placements did not identify every published page, site and slot.");
        var path = "/" + fixture.Email;
        var value = Literal("second@example.org");
        var edit = new ContentReplacement(path, value);
        var changes = new[] { edit };
        var revise = new { baseVersion = "1", expectedLatestVersion = "1", changes };
        var second = await SendAsync<ContentRevisionDto>(revisions, revise, Created).ConfigureAwait(false);
        var retained = second.IsStatic && second.RootValueId != first.RootValueId;
        Check(retained, "Omitting the flag must preserve static status when editing a field.");
        await VerifyDeliveryAsync(first, "first@example.org").ConfigureAwait(false);
        await SelectAsync(second, "1").ConfigureAwait(false);
        await VerifyDeliveryAsync(second, "second@example.org").ConfigureAwait(false);
        Console.WriteLine("PASS: five placements across standalone and site pages follow only the published widget root.");

        var clear = new CreateRevisionRequest("2", "2", [], IsStatic: false);
        var hidden = await SendAsync<ContentRevisionDto>(revisions, clear, Created).ConfigureAwait(false);
        var cleared = !hidden.IsStatic && hidden.RootValueId == second.RootValueId;
        Check(cleared, "Removing static status must reuse the widget graph.");
        var metadata = await SendAsync<ContentItemDto>(source, null, OK).ConfigureAwait(false);
        var isolated = metadata is { IsStatic: false, ActiveVersion: "2", LatestVersion: "3" };
        Check(isolated, "The widget header does not distinguish its draft from its active revision.");
        var demote = new ActivationRequest(hidden.Version, "2");
        var withdraw = new ActivationRequest(null, "2");
        await RejectAsync(activations, demote, Conflict).ConfigureAwait(false);
        await RejectAsync(activations, withdraw, Conflict).ConfigureAwait(false);

        var articlePath = $"{Items}/{article.ContentPublicId:D}/revisions";
        var nestedPath = "/left/" + fixture.Email;
        var overwrite = new ContentReplacement(nestedPath, value);
        var changeShared = new CreateRevisionRequest("1", "1", [overwrite]);
        await RejectAsync(articlePath, changeShared, BadRequest).ConfigureAwait(false);
        var replace = new ContentReplacement("/left", local);
        var detach = new CreateRevisionRequest("1", "1", [replace]);
        var detached = await SendAsync<ContentRevisionDto>(articlePath, detach, Created).ConfigureAwait(false);
        await SelectAsync(detached, "1").ConfigureAwait(false);
        var before = await ValueAtAsync(article, "right").ConfigureAwait(false);
        var after = await ValueAtAsync(detached, "right").ConfigureAwait(false);
        var editable = await ValueAtAsync(detached, "left").ConfigureAwait(false);
        var independent = before.Id == after.Id && editable is { InstancePublicId: null, Properties.Count: 2 };
        Check(independent, "Detaching a widget copied its sibling or kept a reference.");
        var remove = new ActivationRequest(null, "1");
        var onePath = $"{Items}/{one.ContentPublicId:D}/activations";
        var twoPath = $"{Items}/{two.ContentPublicId:D}/activations";
        await SendAsync<ActivationDto>(onePath, remove, OK).ConfigureAwait(false);
        await RejectAsync(activations, withdraw, Conflict).ConfigureAwait(false);
        await SendAsync<ActivationDto>(twoPath, remove, OK).ConfigureAwait(false);
        var remaining = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var draftsOnly = remaining.Length == 4 && remaining.All(row => !row.IsPublished && row.PublicId != article.ContentPublicId);
        Check(draftsOnly, "Withdrawing a site must retain its draft usages but exclude historical placements.");
        var removals = source + "/removals";
        var removeWidget = new RemoveContentRequest("3", "2");
        await RejectAsync(removals, removeWidget, Conflict).ConfigureAwait(false);
        Console.WriteLine("PASS: publication protection, immutable static slots and independent detachment.");

        var publishPage = $"{Items}/{article.ContentPublicId:D}/activations";
        var restore = new ActivationRequest("1", "2");
        var activatePage = _client.PostAsJsonAsync(publishPage, restore, _token);
        var withdrawWidget = _client.PostAsJsonAsync(activations, withdraw, _token);
        await Task.WhenAll(activatePage, withdrawWidget).ConfigureAwait(false);
        using var pageResult = await activatePage.ConfigureAwait(false);
        using var widgetResult = await withdrawWidget.ConfigureAwait(false);
        var serialized = pageResult.StatusCode == OK && widgetResult.StatusCode == Conflict
            || pageResult.StatusCode == Conflict && widgetResult.StatusCode == OK;
        Check(serialized, "Concurrent activation and withdrawal left an unresolved publication.");
        if (pageResult.StatusCode == OK)
        {
            await SelectAsync(detached, "3").ConfigureAwait(false);
            await SendAsync<ActivationDto>(activations, withdraw, OK).ConfigureAwait(false);
        }
        var unavailable = await ValueAtAsync(article, "left").ConfigureAwait(false);
        var unresolved = unavailable.InstancePublicId == first.ContentPublicId && unavailable.Instance is null;
        Check(unresolved, "The historic link vanished or still resolves after withdrawal.");
        var republish = new ActivationRequest("1", "2");
        await RejectAsync(onePath, republish, Conflict).ConfigureAwait(false);
        await SelectAsync(hidden, "3").ConfigureAwait(false);
        await RejectAsync(onePath, republish, Conflict).ConfigureAwait(false);
        Console.WriteLine("PASS: publication races cannot break a live widget link or restore a stale reference.");

        var localPage = PageRequest(page, local);
        var localSite = SiteRequest("network", localPage.Root, localPage.Root);
        await CheckStaticPagesAsync(page, site, localPage, localSite).ConfigureAwait(false);

        async Task<ContentValueInput> CreateUnrelatedWidgetAsync()
        {
            var code = $"badge_{run:N}";
            var field = widget.Designer!.Types.Single(entry => entry.Code == widgetCode)
                .Tabs[0].Groups[0].Fields.Single(item => item.Code == fixture.Flag);
            var form = Form(code, "element", [field]);
            var badge = new WidgetDefinition(code, []);
            var designer = new Designer([form], [], [], [], badge);
            var flag = new SchemaPropertyInput(fixture.Flag, "flag");
            var root = new SchemaTypeInput(code, "object", Properties: [flag]);
            var boolean = new SchemaTypeInput("flag", "boolean");
            var modelCode = "ordy_widget_" + code;
            var create = new CreateSchemaRequest(modelCode, [root, boolean], designer);
            var model = await SendAsync<ModelSchemaDto>(Models, create, Created).ConfigureAwait(false);
            var url = $"{Models}/{model.ModelPublicId:D}/activations";
            await SendAsync<ActivationDto>(url, publish, OK).ConfigureAwait(false);
            var id = model.Types.Single(t => t.Code == code).Id;
            var properties = new Dictionary<string, ContentValueInput> { [fixture.Flag] = Literal(true) };
            var input = new ContentValueInput { Properties = properties };
            var item = new CreateContentRequest(model.Id, id, input, IsStatic: true);
            var revision = await SendAsync<ContentRevisionDto>(Items, item, Created).ConfigureAwait(false);
            await SelectAsync(revision, "0").ConfigureAwait(false);
            return new ContentValueInput { InstancePublicId = revision.ContentPublicId };
        }

        async Task VerifyDeliveryAsync(ContentRevisionDto active, string expectedEmail)
        {
            var options = await SendAsync<StaticInstanceDto[]>(catalog, null, OK).ConfigureAwait(false);
            var selected = options.Single();
            var current = selected.PublicId == active.ContentPublicId && selected.Version == active.Version
                && selected.Name == expectedEmail && selected.IsPublished && selected.RootValueId == active.RootValueId;
            Check(current, "The published picker returned an incorrect widget version.");
            var field = await ValueAtAsync(active, fixture.Email).ConfigureAwait(false);
            var delivered = field.Literal?.Value is JsonElement email && email.GetString() == expectedEmail;
            Check(delivered, "The published widget root did not provide the selected email.");
            var position = await ValueAtAsync(article, "left").ConfigureAwait(false);
            CheckLink(position, selected);
            foreach (var (prefix, owner) in new[] { ("one", one), ("two", two) })
            {
                var lookup = $"{Sites}/published?domain={prefix}-{run:N}.example.org";
                var liveSite = await SendAsync<ContentRevisionDto>(lookup, null, OK).ConfigureAwait(false);
                var unchanged = liveSite.Id == owner.Id && liveSite.RootValueId == owner.RootValueId;
                Check(unchanged, "Publishing a widget changed a published site revision.");
                var landing = await ValueAtAsync(liveSite, "home", "left").ConfigureAwait(false);
                var details = await ValueAtAsync(liveSite, "about", "right").ConfigureAwait(false);
                CheckLink(landing, selected);
                CheckLink(details, selected);
            }
        }

        static void CheckLink(ContentValueDto value, StaticInstanceDto expectedWidget)
        {
            var linked = value is { Properties.Count: 0, Items.Count: 0, Literal: null }
                && value.InstancePublicId == expectedWidget.PublicId && value.Instance == expectedWidget;
            Check(linked, "A static slot duplicated the fields or resolved the wrong widget.");
        }

        CreateContentRequest SiteRequest(
            string name,
            ContentValueInput firstPage,
            ContentValueInput secondPage)
        {
            var domain = $"{name}-{run:N}.example.org";
            var root = site.Types.Single(t => t.Code == siteCode);
            var fields = new Dictionary<string, ContentValueInput>
            {
                ["site_name"] = Literal(name),
                ["domain"] = Literal(domain),
                ["home"] = firstPage,
                ["about"] = secondPage
            };
            var input = new ContentValueInput { Properties = fields };
            return new CreateContentRequest(site.Id, root.Id, input);
        }

        CreateContentRequest PageRequest(ModelSchemaDto model, ContentValueInput left)
        {
            var root = model.Types.Single(t => t.Code == model.Designer!.Page!.Code);
            var input = Slots(left, local);
            return new CreateContentRequest(model.Id, root.Id, input);
        }

        static ContentValueInput Slots(ContentValueInput left, ContentValueInput right)
        {
            var fields = new Dictionary<string, ContentValueInput> { ["left"] = left, ["right"] = right };
            return new ContentValueInput { Properties = fields };
        }

        ContentValueInput Contact(string email)
        {
            var fields = new Dictionary<string, ContentValueInput>
            {
                [fixture.Flag] = Literal(false),
                [fixture.Email] = Literal(email)
            };
            return new ContentValueInput { Properties = fields };
        }

        static ContentValueInput Literal(object value)
        {
            var literal = JsonSerializer.SerializeToElement(value);
            return new ContentValueInput { Value = literal };
        }
    }

    private async Task SelectAsync(ContentRevisionDto revision, string sequence)
    {
        var path = $"{Items}/{revision.ContentPublicId:D}/activations";
        var select = new ActivationRequest(revision.Version, sequence);
        await SendAsync<ActivationDto>(path, select, OK).ConfigureAwait(false);
    }

    private async Task<ContentValueDto> ValueAtAsync(
        ContentRevisionDto revision,
        params string[] path)
    {
        var prefix = $"{Items}/{revision.ContentPublicId:D}/values?ids=";
        var root = prefix + revision.RootValueId;
        var rows = await SendAsync<ContentValueDto[]>(root, null, OK).ConfigureAwait(false);
        var current = rows.Single();
        foreach (var code in path)
        {
            var valueId = current.Items.Count > 0 && int.TryParse(code, out var index)
                ? current.Items.Single(item => item.Position == index).ValueId
                : current.Properties.Single(property => property.Code == code).ValueId;
            var address = prefix + valueId;
            var values = await SendAsync<ContentValueDto[]>(address, null, OK).ConfigureAwait(false);
            current = values.Single();
        }
        return current;
    }
}
