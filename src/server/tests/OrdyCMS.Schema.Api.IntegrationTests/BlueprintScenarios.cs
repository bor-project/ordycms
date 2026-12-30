using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private const string Blueprints = Api + "/blueprints";

    public async Task RunBlueprintsAsync()
    {
        await CheckFieldTypesAsync().ConfigureAwait(false);
        await CheckWidgetStateAsync().ConfigureAwait(false);

        var id = Guid.NewGuid();
        var widgetCode = $"poll_{id:N}";
        var pageCode = $"page_{id:N}";
        var siteCode = $"journal_{id:N}";
        var title = new FieldDefinition { Name = "Question", Code = "title", Kind = "text", Required = true, Min = "2" };
        var widget = new Blueprint("widget", widgetCode, "Reader poll", [title], [], [], 0, 0);
        var invalidField = title with { Kind = "missing" };
        var invalidWidget = widget with { Fields = [invalidField] };
        await RejectAsync(Blueprints, invalidWidget, BadRequest).ConfigureAwait(false);

        var poll = await SendAsync<ModelSchemaDto>(Blueprints, widget, Created).ConfigureAwait(false);
        var permit = new ChildRule(poll.ModelPublicId, "1", true, true, "forged");
        var page = new Blueprint("page", pageCode, "Article", [], [], [permit], 0, 2);
        await RejectAsync(Blueprints, page, BadRequest).ConfigureAwait(false);
        await PublishBlueprintAsync(poll).ConfigureAwait(false);
        var repeated = page with { Children = [permit, permit] };
        var inconsistent = page with { Min = 2 };
        await RejectAsync(Blueprints, repeated, BadRequest).ConfigureAwait(false);
        await RejectAsync(Blueprints, inconsistent, BadRequest).ConfigureAwait(false);
        var article = await SendAsync<ModelSchemaDto>(Blueprints, page, Created).ConfigureAwait(false);
        var pinned = article.Designer!.Blueprint!;
        var resolved = pinned.Children.Single();
        var normalized = resolved.TypeCode == $"child_{poll.Id}" && resolved.Target?.Code == widgetCode
            && pinned.Regions?.Single() is { Code: "children", Width: 12 };
        Check(normalized, "The page must pin its published widget and a default content region.");
        await PublishBlueprintAsync(article).ConfigureAwait(false);
        var pages = new ChildRule(article.ModelPublicId, "1", true, false);
        var main = new RegionRule("children", "Page", 9, [], 0, 0);
        var optional = permit with { Required = false };
        var aside = new RegionRule("aside", "Sidebar", 3, [optional], 0, 1);
        var definition = new Blueprint("site", siteCode, "Journal", [], [], [pages], 1, 3, [main, aside]);
        var invalidSite = definition with { Children = [permit] };
        var collision = aside with { Code = "skeleton" };
        var ambiguous = definition with { Regions = [main, collision] };
        await RejectAsync(Blueprints, invalidSite, BadRequest).ConfigureAwait(false);
        await RejectAsync(Blueprints, ambiguous, BadRequest).ConfigureAwait(false);
        var site = await SendAsync<ModelSchemaDto>(Blueprints, definition, Created).ConfigureAwait(false);
        await PublishBlueprintAsync(site).ConfigureAwait(false);
        var projection = site.Types.Count(type => type.Code == resolved.TypeCode) == 1;
        Check(projection, "The page and site region must share a single widget projection.");
        var rename = definition with { Name = "Journal draft" };
        var revision = new CreateBlueprintVersionRequest("1", "1", rename);
        var versions = $"{Blueprints}/{site.ModelPublicId:D}/versions";
        var draft = await SendAsync<ModelSchemaDto>(versions, revision, Created).ConfigureAwait(false);
        var reused = site.Types.Select(type => type.Id).SequenceEqual(draft.Types.Select(type => type.Id));
        Check(reused, "A label change copied unchanged types.");
        var types = await SendAsync<BlueprintSummary[]>(Blueprints + "?kind=site", null, OK).ConfigureAwait(false);
        var item = types.Single(type => type.PublicId == site.ModelPublicId);
        var current = item.LatestVersion == "2" && item.ActiveVersion == "1"
            && item.Name == rename.Name && item.ActiveName == definition.Name
            && item.ActiveChildren.Contains(poll.ModelPublicId) && item.Children.Contains(article.ModelPublicId);
        Check(current, "A draft changed the published site blueprint or lost its nested type references.");
        Console.WriteLine("PASS: code-defined properties, permitted child versions, region projections and independent publication.");

        var rootType = site.Types.Single(type => type.Code == siteCode);
        var titleValue = Title("Which book?");
        var firstPoll = titleValue with { MakeStatic = true };
        var shortTitle = Title("X");
        var domain = $"journal-{id:N}.example.org";
        var other = $"news-{id:N}.example.org";
        var missing = Request(domain, "9", []);
        var duplicate = Request(domain, "9", [titleValue, titleValue]);
        var tooShort = Request(domain, "9", [shortTitle]);
        var badLayout = Request(domain, "13", [firstPoll]);
        var noHome = Request(domain, "9", [firstPoll], "/news");
        foreach (var rejected in new[] { missing, duplicate, tooShort, badLayout, noHome })
        {
            await RejectAsync(Items, rejected, BadRequest).ConfigureAwait(false);
        }
        var picker = $"{Models}/{poll.ModelPublicId:D}/static?version=1&code={widgetCode}";
        var empty = await SendAsync<StaticInstanceDto[]>(picker, null, OK).ConfigureAwait(false);
        var rolledBack = empty.Length == 0;
        Check(rolledBack, "An invalid parent left a static widget behind.");
        var firstRequest = Request(domain, "9", [firstPoll]);
        var first = await SendAsync<ContentRevisionDto>(Items, firstRequest, Created).ConfigureAwait(false);
        var entries = await SendAsync<StaticInstanceDto[]>(picker, null, OK).ConfigureAwait(false);
        var shared = entries.Single();
        var created = shared.IsPublished && shared.Name == "Which book?";
        Check(created, "The nested widget must be selectable by other parents.");
        var link = new ContentValueInput { InstancePublicId = shared.PublicId };
        var secondRequest = Request(other, "8", [link]);
        var second = await SendAsync<ContentRevisionDto>(Items, secondRequest, Created).ConfigureAwait(false);
        var source = $"{Items}/{shared.PublicId:D}";
        var remove = new RemoveContentRequest("1", "1");
        var removals = source + "/removals";
        await RejectAsync(removals, remove, Conflict).ConfigureAwait(false);
        await SelectAsync(first, "0").ConfigureAwait(false);
        await SelectAsync(second, "0").ConfigureAwait(false);
        await RejectAsync(removals, remove, Conflict).ConfigureAwait(false);
        var usages = source + "/usages";
        var owners = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var linked = owners.Length == 2 && owners.All(row => row.IsPublished && row.Page == "0" && row.Slot == "children:0")
            && owners.Any(row => row.PublicId == first.ContentPublicId) && owners.Any(row => row.PublicId == second.ContentPublicId);
        Check(linked, "Both published pages must point to the same widget and expose its exact positions.");
        await VerifySiteAsync(domain, first, "9").ConfigureAwait(false);
        await VerifySiteAsync(other, second, "8").ConfigureAwait(false);
        Console.WriteLine("PASS: parent validation and rollback, nested static creation, usage links, deletion guards and per-site layout.");

        CreateContentRequest Request(
            string host,
            string width,
            ContentValueInput[] widgets,
            string path = "/")
        {
            var slots = widgets.Select(value =>
            {
                var fields = new Dictionary<string, ContentValueInput> { [widgetCode] = value };
                return new ContentValueInput { Properties = fields };
            }).ToArray();
            var body = new Dictionary<string, ContentValueInput>
            {
                ["children"] = new() { Items = slots },
                ["skeleton"] = SkeletonRow("12", false)
            };
            var row = new Dictionary<string, ContentValueInput>
            {
                [pageCode] = new() { Properties = body },
                ["path"] = Scalar(path)
            };
            var selected = new ContentValueInput { Properties = row };
            var values = new Dictionary<string, ContentValueInput>
            {
                ["site_name"] = Scalar("Journal"),
                ["domain"] = Scalar(host),
                ["skeleton"] = SkeletonRow(width, true),
                ["children"] = new() { Items = [selected] },
                ["aside"] = new() { Items = [] }
            };
            var root = new ContentValueInput { Properties = values };
            return new CreateContentRequest(site.Id, rootType.Id, root);
        }

        static ContentValueInput SkeletonRow(string width, bool sidebar)
        {
            var body = Region("children", width);
            if (!sidebar)
            {
                return new ContentValueInput { Items = [body] };
            }
            var aside = Region("aside", "3");
            return new ContentValueInput { Items = [body, aside] };
        }

        static ContentValueInput Region(string key, string width)
        {
            var fields = new Dictionary<string, ContentValueInput> { ["key"] = Scalar(key), ["width"] = Scalar(width) };
            return new ContentValueInput { Properties = fields };
        }

        static ContentValueInput Scalar(string value)
        {
            var data = JsonSerializer.SerializeToElement(value);
            return new ContentValueInput { Value = data };
        }

        async Task VerifySiteAsync(
            string host,
            ContentRevisionDto expected,
            string width)
        {
            var address = $"{Sites}/published?domain={host}";
            var actual = await SendAsync<ContentRevisionDto>(address, null, OK).ConfigureAwait(false);
            var active = actual.Id == expected.Id && actual.ModelVersionId == site.Id;
            Check(active, "The domain resolved to the wrong revision.");
            var value = await ValueAtAsync(actual, "skeleton").ConfigureAwait(false);
            var placement = value.Items[0].ValueId;
            var prefix = $"{Items}/{actual.ContentPublicId:D}/values?ids=";
            var rowPath = prefix + placement;
            var row = await SendAsync<ContentValueDto[]>(rowPath, null, OK).ConfigureAwait(false);
            var widthId = row.Single().Properties.Single(field => field.Code == "width").ValueId;
            var widthPath = prefix + widthId;
            var result = await SendAsync<ContentValueDto[]>(widthPath, null, OK).ConfigureAwait(false);
            var ownWidth = result.Single().Literal?.Value.ToString() == width;
            Check(ownWidth, "Two instances of one site type must retain independent region widths.");
        }
    }

    private async Task PublishBlueprintAsync(ModelSchemaDto schema)
    {
        var address = $"{Models}/{schema.ModelPublicId:D}/activations";
        var request = new ActivationRequest(schema.Version, "0");
        await SendAsync<ActivationDto>(address, request, OK).ConfigureAwait(false);
    }
}
