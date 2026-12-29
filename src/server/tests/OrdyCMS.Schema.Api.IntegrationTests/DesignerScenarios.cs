using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private readonly HttpClient _client;
    private readonly CancellationToken _token;
    private const string Api = "/api/content";
    private const string Items = Api + "/items";
    private const string Models = Api + "/models";

    /// <summary>
    /// ctor
    /// </summary>
    public DesignerScenarios(HttpClient client, CancellationToken token)
    {
        _client = client;
        _token = token;
    }

    public async Task RunAsync()
    {
        var request = Schema();
        var model = await SendAsync<ModelSchemaDto>(Models, request, Created).ConfigureAwait(false);
        var design = model.Designer ?? throw new InvalidOperationException("Missing designer.");
        var ids = model.Types.ToDictionary(type => type.Code, type => type.Id);
        var page = model.Types.Single(type => type.Code == "page");
        var flat = page.Properties.Select(field => field.Code).SequenceEqual(["seo", "title"]);
        Check(flat, "Composition fields must be flattened.");
        var path = $"{Models}/{model.ModelPublicId}/versions";
        var form = design.Types[0];
        var reversed = form.Tabs.Reverse().ToArray();
        var forms = design.Types.ToArray();
        forms[0] = form with { Tabs = reversed };
        var changed = design with { Types = forms };
        var version = new CreateSchemaVersionRequest("1", "1", request.Types, changed);
        var second = await SendAsync<ModelSchemaDto>(path, version, Created).ConfigureAwait(false);
        var same = second.Types.All(type => ids[type.Code] == type.Id);
        var readPath = $"{Api}/model-versions/{second.Id}";
        var read = await SendAsync<ModelSchemaDto>(readPath, null, OK).ConfigureAwait(false);
        Check(same && read.Designer?.Types[0].Tabs[0].Label == "Blocks", "Reordering tabs changed data types or lost form order.");
        await RejectAsync(path, version, Conflict).ConfigureAwait(false);
        forms[1] = forms[1] with { Compositions = ["meta"] };
        var invalid = version with { ExpectedLatestVersion = "2" };
        await RejectAsync(path, invalid, BadRequest).ConfigureAwait(false);
        forms[1] = design.Types[1];
        var duplicate = new SchemaPropertyInput("seo", "text");
        var types = request.Types.ToArray();
        types[0] = types[0] with { Properties = [.. types[0].Properties!, duplicate] };
        var collision = new FormField("seo", "SEO");
        var group = new FormGroup("More", [collision]);
        var tab = new FormTab("More", [group]);
        forms[0] = form with { Tabs = [.. form.Tabs, tab] };
        invalid = invalid with { Types = types };
        await RejectAsync(path, invalid, BadRequest).ConfigureAwait(false);
        Console.WriteLine("PASS: named editors, composition conflicts, form order and schema identity.");

        var exactly = new string('t', 80);
        var root = Title(exactly);
        var intro = Block("intro", "copy", "Text");
        var show = Block("show", "card", "Exhibitions");
        var calendar = Block("calendar", "card", "Calendar");
        var main = new AreaInput("main", [intro, show]);
        var aside = new AreaInput("aside", [calendar]);
        var layout = Page(main, aside);
        var create = new CreateContentRequest(model.Id, ids["page"], root, layout);
        var first = await SendAsync<ContentRevisionDto>(Items, create, Created).ConfigureAwait(false);
        var firstPath = $"{Items}/{first.ContentPublicId}";
        var heading = await SendAsync<ContentItemDto>(firstPath, null, OK).ConfigureAwait(false);
        Check(heading.Name == exactly && heading.SharedType is null, "The material name did not reflect the title.");
        var revisions = $"{Items}/{first.ContentPublicId}/revisions";
        var old = first.Layout!.Areas[0].Blocks[0].Areas;
        var movedText = Reuse(old[0].Blocks[0]);
        var movedShow = Reuse(old[0].Blocks[1]);
        var movedCalendar = Reuse(old[1].Blocks[0]);
        var left = main with { Blocks = [movedText] };
        var right = aside with { Blocks = [movedCalendar, movedShow] };
        var moved = Page(left, right, first.Layout);
        var save = new CreateRevisionRequest("1", "1", [], moved);
        var next = await SendAsync<ContentRevisionDto>(revisions, save, Created).ConfigureAwait(false);
        var exact = revisions + "/2";
        var loaded = await SendAsync<ContentRevisionDto>(exact, null, OK).ConfigureAwait(false);
        var slots = loaded.Layout!.Areas[0].Blocks[0].Areas;
        Check(loaded.RootValueId == first.RootValueId && slots[0].Blocks.Count == 1 && slots[1].Blocks.Count == 2 &&
            slots[1].Blocks[1].ContentValueId == old[0].Blocks[1].ContentValueId &&
            slots[1].Blocks[0].ContentValueId == old[1].Blocks[0].ContentValueId &&
            slots[0].Blocks[0].ContentValueId == old[0].Blocks[0].ContentValueId,
            "Moving an occurrence copied data or lost position.");
        await RejectAsync(revisions, save, Conflict).ConfigureAwait(false);
        var keep = new CreateRevisionRequest("2", "2", []);
        var reused = await SendAsync<ContentRevisionDto>(revisions, keep, Created).ConfigureAwait(false);
        Check(reused.Layout!.Areas[0].Blocks[0].Areas[1].Blocks.Count == 2 && next.Version == "2",
            "Omitting layout did not reuse the original branch.");
        var activationPath = $"{Items}/{first.ContentPublicId}/activations";
        var activation = new ActivationRequest("1", "0");
        await SendAsync<ActivationDto>(activationPath, activation, OK).ConfigureAwait(false);
        await RejectAsync(activationPath, activation, Conflict).ConfigureAwait(false);
        var empty = main with { Blocks = [] };
        var extra = Block("third", "card", "Third");
        var wrong = aside with { Blocks = [intro with { OccurrenceId = "bad" }] };
        var full = aside with { Blocks = [show, calendar, extra] };
        var badSize = main with { Blocks = [intro with { Width = 99 }] };
        var repeated = main with { Blocks = [show, show] };
        foreach (var rejected in new[] { Page(empty, aside), Page(main, wrong), Page(main with { Blocks = [intro] }, full), Page(badSize, aside), Page(repeated, aside) })
        {
            var candidate = create with { Layout = rejected };
            await RejectAsync(Items, candidate, BadRequest).ConfigureAwait(false);
        }
        var over = new string('x', 81);
        var tooLong = Title(over);
        var badRoot = create with { Root = tooLong };
        await RejectAsync(Items, badRoot, BadRequest).ConfigureAwait(false);
        var element = create with { TypeDefinitionId = ids["part"], Layout = null };
        await RejectAsync(Items, element, BadRequest).ConfigureAwait(false);
        Console.WriteLine("PASS: typed blocks, limits, exact moves, immutable branches, selection and HTTP conflicts.");

        await SharedAsync(model.Id, ids, create, left, calendar).ConfigureAwait(false);
        await ListAsync(model.Id, ids).ConfigureAwait(false);
    }

    private async Task SharedAsync(
        string model,
        Dictionary<string, string> ids,
        CreateContentRequest page,
        AreaInput left,
        BlockInput card)
    {
        var root = new AreaInput("root", [card]);
        var menu = new LayoutInput([root], "side", "Menu");
        var empty = Empty();
        var create = new CreateContentRequest(model, ids["ordy_shared_area"], empty, menu);
        var shared = await SendAsync<ContentRevisionDto>(Items, create, Created).ConfigureAwait(false);
        var source = new AreaSource(shared.ContentPublicId, "1");
        var slot = new AreaInput("aside", [], source);
        var local = Block("text", "copy", "Local");
        var own = left with { Blocks = [local] };
        var pinned = Page(own, slot);
        var use = page with { Layout = pinned };
        var one = await SendAsync<ContentRevisionDto>(Items, use, Created).ConfigureAwait(false);
        var other = Block("text", "copy", "Other");
        var otherArea = own with { Blocks = [other] };
        var another = Page(otherArea, slot);
        var useAgain = use with { Layout = another };
        var two = await SendAsync<ContentRevisionDto>(Items, useAgain, Created).ConfigureAwait(false);
        var path = $"{Items}/{shared.ContentPublicId}/revisions";
        var changedCard = Block("updated", "card", "Events");
        var updatedRoot = root with { Blocks = [changedCard] };
        var updated = menu with { Areas = [updatedRoot] };
        var save = new CreateRevisionRequest("1", "1", [], updated);
        var second = await SendAsync<ContentRevisionDto>(path, save, Created).ConfigureAwait(false);
        var activate = new ActivationRequest("2", "0");
        var activations = $"{Items}/{shared.ContentPublicId}/activations";
        await SendAsync<ActivationDto>(activations, activate, OK).ConfigureAwait(false);
        var choices = $"{Api}/model-versions/{model}/shared-areas";
        var options = await SendAsync<SharedAreaDto[]>(choices, null, OK).ConfigureAwait(false);
        var active = options.Single(option => option.Active);
        Check(options.Length == 2 && active.Version == "2" && active.Name == "Menu", "Shared version picker is incomplete.");
        var item = $"{Items}/{shared.ContentPublicId}";
        var summary = await SendAsync<ContentItemDto>(item, null, OK).ConfigureAwait(false);
        Check(summary.Name == "Menu" && summary.SharedType == "side", "Missing shared area header.");
        var updatedSlot = slot with { Source = source with { Version = "2" } };
        var reused = Reuse(one.Layout!.Areas[0].Blocks[0].Areas[0].Blocks[0]);
        var unchanged = own with { Blocks = [reused] };
        var newPage = Page(unchanged, updatedSlot, one.Layout);
        var pin = save with { Layout = newPage };
        var pagePath = $"{Items}/{one.ContentPublicId}/revisions";
        var latest = await SendAsync<ContentRevisionDto>(pagePath, pin, Created).ConfigureAwait(false);
        var beforePath = pagePath + "/1";
        var before = await SendAsync<ContentRevisionDto>(beforePath, null, OK).ConfigureAwait(false);
        var otherPath = $"{Items}/{two.ContentPublicId}/revisions/1";
        var original = await SendAsync<ContentRevisionDto>(otherPath, null, OK).ConfigureAwait(false);
        var firstAreas = before.Layout!.Areas[0].Blocks[0].Areas;
        var otherAreas = original.Layout!.Areas[0].Blocks[0].Areas;
        var current = latest.Layout!.Areas[0].Blocks[0].Areas;
        Check(firstAreas[0].Blocks[0].ContentValueId != otherAreas[0].Blocks[0].ContentValueId &&
            current[0].Blocks[0].ContentValueId == firstAreas[0].Blocks[0].ContentValueId &&
            firstAreas[1].SourceRevisionId == shared.Id && otherAreas[1].SourceRevisionId == shared.Id &&
            current[1].SourceRevisionId == second.Id && current[1].Blocks.Count == 0 &&
            current[1].Source?.PublicId == shared.ContentPublicId, "Local and pinned shared areas are not independent.");

        var missing = slot with { Source = source with { Version = "99" } };
        var missingPage = Page(own, missing);
        var invalid = page with { Layout = missingPage };
        await RejectAsync(Items, invalid, BadRequest).ConfigureAwait(false);
        var incompatible = slot with { Code = "main" };
        var wrongPage = Page(incompatible, slot);
        invalid = page with { Layout = wrongPage };
        await RejectAsync(Items, invalid, BadRequest).ConfigureAwait(false);
        var reference = slot with { Code = "root" };
        var nested = menu with { Areas = [reference] };
        var otherMenu = create with { Layout = nested };
        var nestedResult = await SendAsync<ContentRevisionDto>(Items, otherMenu, Created).ConfigureAwait(false);
        var cycleSource = new AreaSource(nestedResult.ContentPublicId, "1");
        var cycle = reference with { Source = cycleSource };
        var loop = menu with { Areas = [cycle] };
        var invalidRevision = new CreateRevisionRequest("2", "2", [], loop);
        await RejectAsync(path, invalidRevision, BadRequest).ConfigureAwait(false);
        var cursor = nestedResult;
        for (var level = 3; level <= 13; level++)
        {
            var previous = new AreaSource(cursor.ContentPublicId, "1");
            var branch = reference with { Source = previous };
            var chain = menu with { Areas = [branch] };
            var attempt = create with { Layout = chain };
            if (level == 13)
            {
                await RejectAsync(Items, attempt, BadRequest).ConfigureAwait(false);
            }
            else
            {
                cursor = await SendAsync<ContentRevisionDto>(Items, attempt, Created).ConfigureAwait(false);
            }
        }
        var header = await SendAsync<ContentItemDto>(item, null, OK).ConfigureAwait(false);
        Check(header.LatestVersion == "2", "A rejected cycle left a partial revision.");
        Console.WriteLine("PASS: independent areas, pinned sources on two pages, exact activation, missing versions, types and cycles.");
    }

    private async Task ListAsync(string model, Dictionary<string, string> ids)
    {
        var card = Block("one", "card", "A");
        var placeholder = Empty();
        var copy = Block("two", "card", "B") with { ReuseOccurrenceId = "one", Content = placeholder };
        var paragraph = Block("three", "copy", "Text");
        var feed = new AreaInput("feed", [card, paragraph, copy]);
        var layout = new LayoutInput([feed]);
        var empty = Empty();
        var request = new CreateContentRequest(model, ids["news"], empty, layout);
        var saved = await SendAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        var blocks = saved.Layout!.Areas[0].Blocks;
        Check(blocks[0].ContentValueId == blocks[2].ContentValueId && blocks[0].SettingsValueId != blocks[2].SettingsValueId,
            "Repeated block data or occurrence settings were copied incorrectly.");
        var edited = Reuse(blocks[0]);
        var replacement = Title("Edited");
        edited = edited with { Content = replacement };
        var other = Reuse(blocks[2]);
        var reordered = feed with { Blocks = [other, edited] };
        var changed = layout with { Areas = [reordered] };
        var save = new CreateRevisionRequest("1", "1", [], changed);
        var revisions = $"{Items}/{saved.ContentPublicId}/revisions";
        var next = await SendAsync<ContentRevisionDto>(revisions, save, Created).ConfigureAwait(false);
        var result = next.Layout!.Areas[0].Blocks;
        Check(result[0].ContentValueId == blocks[0].ContentValueId && result[0].SettingsValueId == blocks[2].SettingsValueId
            && result[1].ContentValueId != result[0].ContentValueId && result[1].OccurrenceId == "one",
            "Editing a repeated widget changed another occurrence.");
        Console.WriteLine("PASS: mixed list, reordering and copy-on-write of repeated occurrences with independent settings.");
    }

    private static CreateSchemaRequest Schema()
    {
        var limit = JsonSerializer.SerializeToElement("80");
        var maxLength = new SchemaRuleInput("max_length", limit);
        var title = new SchemaPropertyInput("title", "text", true, [maxLength]);
        var seo = new SchemaPropertyInput("seo", "text");
        var page = new SchemaTypeInput("page", "object", Properties: [title]);
        var meta = new SchemaTypeInput("meta", "object", Properties: [seo]);
        var part = new SchemaTypeInput("part", "object", Properties: [title]);
        var news = new SchemaTypeInput("news", "object");
        var text = new SchemaTypeInput("text", "text");
        var box = new SchemaTypeInput("box", "object");
        var editor = new FieldEditor("line", "Single line", "text", "text");
        var heading = Tab("Header", "title", null, "line");
        var body = Tab("Blocks", "body", "grid");
        var metadata = Tab("SEO", "seo");
        var list = Tab("List", "feed", "list");
        var document = new FormType("page", "Page", "document", ["meta"], ["news"], [heading, body]);
        var common = new FormType("meta", "Meta", "composition", [], [], [metadata]);
        var entry = new FormType("part", "Part", "element", [], [], [heading]);
        var stream = new FormType("news", "News", "document", ["meta"], [], [list]);
        var frame = new FormType("box", "Box", "element", [], [], []);
        var main = new AreaSlot("main", "Main", "main", 8, 1);
        var aside = new AreaSlot("aside", "Aside", "side", 4, 1);
        var columns = new BlockType("columns", "Columns", "Grid", "grid", null, "box", null, [12], 1, 2, [main, aside]);
        var card = new BlockType("card", "Card", "Widgets", "card", "absent", "part", "part", [1], 1, 3, []);
        var copy = new BlockType("copy", "Copy", "Widgets", "copy", null, "part", null, [1], 1, 3, []);
        var container = new AreaRule("columns", null, 1, 1);
        var widgets = new AreaRule(null, "Widgets", 0, 6);
        var cards = new AreaRule("card", null, 0, 2);
        var grid = new AreaType("grid", "Body", "grid", 12, 1, 1, [container]);
        var left = new AreaType("main", "Main", "grid", 8, 1, 6, [widgets]);
        var side = new AreaType("side", "Aside", "grid", 4, 0, 2, [cards]);
        var feed = new AreaType("list", "Feed", "list", 1, 0, 6, [widgets, cards]);
        var designer = new Designer([document, common, entry, stream, frame], [editor], [columns, card, copy], [grid, left, side, feed]);
        var code = $"designer_{Guid.NewGuid():N}";
        return new CreateSchemaRequest(code, [page, meta, part, news, text, box], designer);
    }

    private static FormTab Tab(string label, string code, string? area = null, string? editor = null)
    {
        var field = new FormField(code, label, editor, area);
        var group = new FormGroup(label, [field]);
        return new FormTab(label, [group]);
    }

    private static LayoutInput Page(AreaInput main, AreaInput aside, LayoutDto? origin = null)
    {
        var value = origin is null ? Empty() : new ContentValueInput { ReuseValueId = origin.Areas[0].Blocks[0].ContentValueId };
        var container = new BlockInput("container", "columns", 12, 1, value, null, [main, aside]);
        var body = new AreaInput("body", [container]);
        return new LayoutInput([body]);
    }

    private static BlockInput Reuse(BlockDto dto)
    {
        var value = new ContentValueInput { ReuseValueId = dto.ContentValueId };
        var settings = dto.SettingsValueId is null ? null : new ContentValueInput { ReuseValueId = dto.SettingsValueId };
        return new BlockInput(dto.OccurrenceId, dto.Block, dto.Width, dto.Rows, value, settings, []);
    }

    private static BlockInput Block(string id, string type, string label)
    {
        var content = Title(label);
        var settings = type == "card" ? Title(id) : null;
        return new BlockInput(id, type, 1, 1, content, settings, []);
    }

    private static ContentValueInput Empty() => new() { Properties = new Dictionary<string, ContentValueInput>() };

    private static ContentValueInput Title(string text)
    {
        var value = new ContentValueInput { Value = JsonSerializer.SerializeToElement(text) };
        return new ContentValueInput { Properties = new Dictionary<string, ContentValueInput> { ["title"] = value } };
    }

    private Task<JsonElement> RejectAsync(string path, object body, HttpStatusCode expected) =>
        SendAsync<JsonElement>(path, body, expected);

    private async Task<T> SendAsync<T>(string path, object? body, HttpStatusCode expected)
    {
        using var response = body is null
            ? await _client.GetAsync(path, _token).ConfigureAwait(false)
            : await _client.PostAsJsonAsync(path, body, _token).ConfigureAwait(false);
        if (response.StatusCode != expected)
        {
            var message = await response.Content.ReadAsStringAsync(_token).ConfigureAwait(false);
            throw new InvalidOperationException($"{path} expected {expected}, received {response.StatusCode}. {message}");
        }
        return await response.Content.ReadFromJsonAsync<T>(_token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Empty designer response.");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidOperationException(message);
        }
    }
}
