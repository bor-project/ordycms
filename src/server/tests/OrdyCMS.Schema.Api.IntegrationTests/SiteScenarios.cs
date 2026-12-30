using System.Net.Http.Json;
using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private const string Sites = Api + "/sites";

    public async Task RunSiteCatalogAsync(PageFixture fixture)
    {
        var run = Guid.NewGuid();
        var code = $"site_{run:N}";
        var page = fixture.Published;
        var home = new SiteNode("home", "Home", page.ModelPublicId, page.Version, null, "");
        var about = new SiteNode("about", "About", page.ModelPublicId, page.Version, "home", "about-us");
        var nested = about with { Code = "team", Label = "Team", Parent = "about" };
        var site = new SiteDefinition(code, "Company", [home, about, nested]);
        var old = about with { Version = fixture.Alternate };
        var widget = page.Designer!.Page!.Slots[0];
        var longSlug = new string('a', 81);
        var invalid = new SiteDefinition[]
        {
            site with { Nodes = [] },
            site with { Nodes = [about] },
            site with { Nodes = [home, home with { Code = "other" }] },
            site with { Nodes = [home with { Slug = "home" }] },
            site with { Nodes = [home, about with { Slug = "" }] },
            site with { Nodes = [home, about with { Slug = "A//B" }] },
            site with { Nodes = [home, about with { Slug = "a--b" }] },
            site with { Nodes = [home, about with { Slug = longSlug }] },
            site with { Nodes = [home, about, nested with { Parent = "home" }] },
            site with { Nodes = [home, about with { Code = "site_name" }] },
            site with { Nodes = [home, about with { Code = "domain" }] },
            site with { Nodes = [home, about with { Code = "home" }] },
            site with { Nodes = [home, about with { Parent = "missing" }] },
            site with { Nodes = [home, about with { Parent = "team" }, nested] },
            site with { Nodes = [home, about with { Parent = "about" }] },
            site with { Nodes = [home, about with { PublicId = widget.PublicId }] },
            site with { Nodes = [home, old] }
        };
        foreach (var rejected in invalid)
        {
            await RejectAsync(Sites, rejected, BadRequest).ConfigureAwait(false);
        }
        var branch = new List<SiteNode> { home };
        for (var i = 1; i < 13; i++)
        {
            var node = about with { Code = $"node_{i}", Parent = branch[^1].Code };
            branch.Add(node);
        }
        var deep = site with { Nodes = branch };
        await RejectAsync(Sites, deep, BadRequest).ConfigureAwait(false);
        var wide = Enumerable.Range(1, 64).Select(i => about with { Code = $"node_{i}", Slug = $"item-{i}" });
        var large = site with { Nodes = [home, .. wide] };
        await RejectAsync(Sites, large, BadRequest).ConfigureAwait(false);

        var fake = home with { TypeCode = "forged", Slots = [] };
        var request = site with { Nodes = [fake, about, nested] };
        var created = await SendAsync<ModelSchemaDto>(Sites, request, Created).ConfigureAwait(false);
        await RejectAsync(Sites, site, Conflict).ConfigureAwait(false);
        var nodes = created.Designer!.Site!.Nodes;
        var same = nodes.Count == 3 && nodes.All(node => node.TypeCode == nodes[0].TypeCode && node.TypeCode != "forged"
            && node.Slots is { Count: 2 } && node.Slots[0].Conditions is { Count: 1 });
        Check(same, "Repeated nodes must share the same authoritative page definition.");
        var root = created.Types.Single(t => t.Code == code);
        var structure = root.Properties.Count == 5 && root.Properties.All(p => p.IsRequired);
        Check(structure, "Site metadata and all page positions must be required at the root.");
        var id = created.ModelPublicId;
        var versions = $"{Sites}/{id:D}/versions";
        var activations = $"{Models}/{id:D}/activations";
        var generic = $"{Models}/{id:D}/versions";
        var spoofed = new CreateSchemaVersionRequest("1", "1", [], created.Designer);
        await RejectAsync(generic, spoofed, BadRequest).ConfigureAwait(false);
        var models = await SendAsync<ContentPage<ModelSummaryDto>>(Models, null, OK).ConfigureAwait(false);
        var separate = models.Items.All(model => model.PublicId != id);
        Check(separate, "Sites must stay out of the regular schema list.");
        var publish = new ActivationRequest("1", "0");
        await SendAsync<ActivationDto>(activations, publish, OK).ConfigureAwait(false);
        var pagePath = $"{Models}/{page.ModelPublicId:D}";
        var header = await SendAsync<ModelSummaryDto>(pagePath, null, OK).ConfigureAwait(false);
        var pageActivations = pagePath + "/activations";
        var replace = new ActivationRequest(fixture.Alternate, header.ActiveSequence);
        await SendAsync<ActivationDto>(pageActivations, replace, OK).ConfigureAwait(false);
        var extra = about with { Code = "extra", Slug = "extra" };
        var unavailable = site with { Nodes = [home, extra] };
        var retired = new CreateSiteVersionRequest("1", "1", unavailable);
        await RejectAsync(versions, retired, BadRequest).ConfigureAwait(false);
        var moved = nested with { Parent = "home", Slug = "team" };
        var draft = site with { Name = "Updated", Nodes = [home, moved, about] };
        var revise = new CreateSiteVersionRequest("1", "1", draft);
        var second = await SendAsync<ModelSchemaDto>(versions, revise, Created).ConfigureAwait(false);
        await RejectAsync(versions, revise, Conflict).ConfigureAwait(false);
        var ids = created.Types.ToDictionary(type => type.Code, type => type.Id);
        var reused = second.Types.All(type => ids[type.Code] == type.Id);
        Check(reused, "Rearranging navigation copied unmodified types.");
        var catalog = await SendAsync<SiteSummary[]>(Sites, null, OK).ConfigureAwait(false);
        var row = catalog.Single(item => item.PublicId == id);
        var independent = row is { LatestVersion: "2", ActiveVersion: "1", Name: "Updated", ActiveName: "Company" }
            && row.Nodes[1].Code == "team" && row.ActiveNodes?[1].Code == "about";
        Check(independent, "Saving the draft site changed its published tree.");
        var changed = site with { Nodes = [home, old, nested] };
        var update = new CreateSiteVersionRequest("2", "2", changed);
        var third = await SendAsync<ModelSchemaDto>(versions, update, Created).ConfigureAwait(false);
        var current = third.Designer!.Site!.Nodes;
        var historicalPath = generic + "/1";
        var original = await SendAsync<ModelSchemaDto>(historicalPath, null, OK).ConfigureAwait(false);
        var pinned = current[0].Version == page.Version && current[1].Version == fixture.Alternate
            && current[0].TypeCode != current[1].TypeCode && original.Designer!.Site!.Nodes.All(n => n.Version == page.Version);
        Check(pinned, "Updating one node rewrote another node or an earlier site version.");
        Console.WriteLine("PASS: site tree, route validation, published page references, independent versions and shared types.");

        await CheckSiteInstancesAsync(original, third, fixture).ConfigureAwait(false);
    }

    private async Task CheckSiteInstancesAsync(
        ModelSchemaDto original,
        ModelSchemaDto mixed,
        PageFixture fixture)
    {
        var visible = Contact(true, "first@example.org");
        var hidden = Contact(false, "not-an-email");
        var missing = Contact(true, null);
        var run = Guid.NewGuid();
        var domain = $"s-{run:N}.example.org";
        var first = Instance(original, "Company", domain, hidden);
        var initial = await SendAsync<ContentRevisionDto>(Items, first, Created).ConfigureAwait(false);
        var required = Instance(original, "Company", domain, missing);
        var response = await RejectAsync(Items, required, BadRequest).ConfigureAwait(false);
        var message = response.GetProperty("title").GetString();
        var identifiable = message is not null && message.Contains("About", StringComparison.Ordinal)
            && message.Contains("Right", StringComparison.Ordinal);
        Check(identifiable, "The validation message must identify both the page and the widget.");
        var third = Instance(mixed, "Mixed", domain, missing);
        var competitor = await SendAsync<ContentRevisionDto>(Items, third, Created).ConfigureAwait(false);
        var reversed = Instance(mixed, "Mixed", domain, hidden);
        await RejectAsync(Items, reversed, BadRequest).ConfigureAwait(false);
        var longLabel = new string('s', 64);
        var label = new string('s', 63);
        var end = new string('e', 61);
        var maxDomain = $"{label}.{label}.{label}.{end}";
        var maxName = new string('s', 160);
        var boundary = Instance(original, maxName, maxDomain, visible);
        await SendAsync<ContentRevisionDto>(Items, boundary, Created).ConfigureAwait(false);
        var badDomains = new[]
        {
            "", "test", ".test", "test.", "a..b", "foo.local/path", "example.org:8080", "a_.b", "A.b", "a.рф",
            "https://example.org", " a.b", "-a.b", "a-.b", "a.b-", longLabel + ".org", maxDomain + "a"
        };
        foreach (var invalid in badDomains)
        {
            var rejected = Instance(original, "Company", invalid, visible);
            await RejectAsync(Items, rejected, BadRequest).ConfigureAwait(false);
        }
        var badNames = new[] { "", "  ", " Company", "Company ", maxName + "s" };
        foreach (var invalid in badNames)
        {
            var rejected = Instance(original, invalid, domain, visible);
            await RejectAsync(Items, rejected, BadRequest).ConfigureAwait(false);
        }
        var revisions = $"{Items}/{initial.ContentPublicId:D}/revisions";
        var reveal = Scalar(true);
        var flag = "/about/right/" + fixture.Flag;
        var show = new ContentReplacement(flag, reveal);
        var invalidEdit = new CreateRevisionRequest("1", "1", [show]);
        await RejectAsync(revisions, invalidEdit, BadRequest).ConfigureAwait(false);
        var invalidDomain = Scalar("not a valid domain");
        var wrongDomain = new ContentReplacement("/domain", invalidDomain);
        var bad = new CreateRevisionRequest("1", "1", [wrongDomain]);
        await RejectAsync(revisions, bad, BadRequest).ConfigureAwait(false);
        var email = "/about/right/" + fixture.Email;
        var value = Scalar("updated@example.org");
        var correct = new ContentReplacement(email, value);
        var edit = new CreateRevisionRequest("1", "1", [show, correct]);
        var updated = await SendAsync<ContentRevisionDto>(revisions, edit, Created).ConfigureAwait(false);
        var path = $"{Items}/{initial.ContentPublicId:D}/values?ids={initial.RootValueId},{updated.RootValueId}";
        var roots = await SendAsync<ContentValueDto[]>(path, null, OK).ConfigureAwait(false);
        var before = roots.Single(row => row.Id == initial.RootValueId).Properties.ToDictionary(p => p.Code, p => p.ValueId);
        var after = roots.Single(row => row.Id == updated.RootValueId).Properties.ToDictionary(p => p.Code, p => p.ValueId);
        var shared = updated.Version == "2" && before["about"] != after["about"]
            && before["team"] == after["team"] && before["home"] == after["home"];
        Check(shared, "A nested site edit rewrote other pages or a failed edit consumed a revision.");
        Console.WriteLine("PASS: site metadata, independent widget rules per page, deep edits and unchanged sibling pages.");
        await CheckSitePublicationAsync(original, initial, competitor, domain).ConfigureAwait(false);

        ContentValueInput Contact(bool show, string? email)
        {
            var fields = new Dictionary<string, ContentValueInput> { [fixture.Flag] = Scalar(show) };
            if (email is not null)
            {
                fields[fixture.Email] = Scalar(email);
            }
            return new ContentValueInput { Properties = fields };
        }

        static ContentValueInput Scalar(object input)
        {
            var literal = JsonSerializer.SerializeToElement(input);
            return new ContentValueInput { Value = literal };
        }

        ContentValueInput Pair(ContentValueInput right)
        {
            var slots = new Dictionary<string, ContentValueInput> { ["left"] = visible, ["right"] = right };
            return new ContentValueInput { Properties = slots };
        }

        CreateContentRequest Instance(
            ModelSchemaDto schema,
            string name,
            string host,
            ContentValueInput right)
        {
            var root = schema.Types.Single(t => t.Code == schema.Designer!.Site!.Code);
            var fields = new Dictionary<string, ContentValueInput>
            {
                ["site_name"] = Scalar(name),
                ["domain"] = Scalar(host),
                ["home"] = Pair(hidden),
                ["about"] = Pair(right),
                ["team"] = Pair(visible)
            };
            var input = new ContentValueInput { Properties = fields };
            return new CreateContentRequest(schema.Id, root.Id, input);
        }
    }

    private async Task CheckSitePublicationAsync(
        ModelSchemaDto schema,
        ContentRevisionDto initial,
        ContentRevisionDto competitor,
        string domain)
    {
        var first = $"{Items}/{initial.ContentPublicId:D}/activations";
        var second = $"{Items}/{competitor.ContentPublicId:D}/activations";
        var lookup = $"{Sites}/published?domain={domain}";
        await SendAsync<JsonElement>(lookup, null, NotFound).ConfigureAwait(false);
        var publish = new ActivationRequest("1", "0");
        var a = _client.PostAsJsonAsync(first, publish, _token);
        var b = _client.PostAsJsonAsync(second, publish, _token);
        await Task.WhenAll(a, b).ConfigureAwait(false);
        using var left = await a.ConfigureAwait(false);
        using var right = await b.ConfigureAwait(false);
        var serialized = left.StatusCode == OK && right.StatusCode == Conflict
            || left.StatusCode == Conflict && right.StatusCode == OK;
        Check(serialized, "Concurrent claims published two sites at the same domain.");
        var remove = new ActivationRequest(null, "1");
        if (right.StatusCode == OK)
        {
            await SendAsync<ActivationDto>(second, remove, OK).ConfigureAwait(false);
            await SendAsync<ActivationDto>(first, publish, OK).ConfigureAwait(false);
        }
        var live = await SendAsync<ContentRevisionDto>(lookup, null, OK).ConfigureAwait(false);
        var retained = live.Id == initial.Id && live.Version == "1";
        Check(retained, "A domain did not return the exact published site revision.");
        var item = $"{Items}/{initial.ContentPublicId:D}";
        var info = await SendAsync<ContentItemDto>(item, null, OK).ConfigureAwait(false);
        var metadata = info.Domain == domain && info.SiteName == "Company";
        Check(metadata, "A site item omitted its current name or domain.");
        var listPath = $"{Items}?after={info.Id}";
        var rows = await SendAsync<ContentPage<ContentItemDto>>(listPath, null, OK).ConfigureAwait(false);
        var other = rows.Items.Single(row => row.PublicId == competitor.ContentPublicId);
        var named = other.SiteName == "Mixed" && other.Domain == domain;
        Check(named, "Site metadata was missing in the content list.");
        var instances = $"{Sites}/{schema.ModelPublicId:D}/instances";
        var catalog = await SendAsync<SiteInstance[]>(instances, null, OK).ConfigureAwait(false);
        var instance = catalog.Single(row => row.PublicId == initial.ContentPublicId);
        var listed = instance.Domain == domain && instance is { Version: "2", TypeVersion: "1", ActiveVersion: "1" };
        Check(listed, "The site instance list conflated draft, published and model versions.");

        var republish = new ActivationRequest("2", "1");
        await SendAsync<ActivationDto>(first, republish, OK).ConfigureAwait(false);
        var destination = $"new.{domain}";
        var literal = JsonSerializer.SerializeToElement(destination);
        var value = new ContentValueInput { Value = literal };
        var replace = new ContentReplacement("/domain", value);
        var revision = new CreateRevisionRequest("2", "2", [replace]);
        var revisions = item + "/revisions";
        var updated = await SendAsync<ContentRevisionDto>(revisions, revision, Created).ConfigureAwait(false);
        var next = $"{Sites}/published?domain={destination}";
        await SendAsync<JsonElement>(next, null, NotFound).ConfigureAwait(false);
        var old = await SendAsync<ContentRevisionDto>(lookup, null, OK).ConfigureAwait(false);
        var unchanged = old.ContentPublicId == initial.ContentPublicId && old.Version == "2";
        Check(unchanged, "Editing a draft implicitly changed the published domain.");
        var switchVersion = new ActivationRequest(updated.Version, "2");
        await SendAsync<ActivationDto>(first, switchVersion, OK).ConfigureAwait(false);
        await SendAsync<JsonElement>(lookup, null, NotFound).ConfigureAwait(false);
        var moved = await SendAsync<ContentRevisionDto>(next, null, OK).ConfigureAwait(false);
        var selected = moved.Id == updated.Id;
        Check(selected, "Publishing a new domain failed to move the published site.");
        var sequence = right.StatusCode == OK ? "2" : "0";
        var useOld = new ActivationRequest("1", sequence);
        await SendAsync<ActivationDto>(second, useOld, OK).ConfigureAwait(false);
        var rollback = new ActivationRequest("1", "3");
        await RejectAsync(first, rollback, Conflict).ConfigureAwait(false);
        var withdraw = new ActivationRequest(null, "3");
        await SendAsync<ActivationDto>(first, withdraw, OK).ConfigureAwait(false);
        await SendAsync<JsonElement>(next, null, NotFound).ConfigureAwait(false);
        var restored = await SendAsync<ContentRevisionDto>(lookup, null, OK).ConfigureAwait(false);
        var assigned = restored.Id == competitor.Id;
        Check(assigned, "Failed domain rollback affected the current owner.");
        Console.WriteLine("PASS: serialized site domain publication, lookup, draft isolation, domain change and withdrawal.");
    }
}
