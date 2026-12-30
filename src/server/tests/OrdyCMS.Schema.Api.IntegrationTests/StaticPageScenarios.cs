using System.Net.Http.Json;
using System.Text.Json;
using OrdyCMS.Content.Contracts;
using static System.Net.HttpStatusCode;

internal sealed partial class DesignerScenarios
{
    private async Task CheckStaticPagesAsync(
        ModelSchemaDto page,
        ModelSchemaDto site,
        CreateContentRequest localPage,
        CreateContentRequest localSite)
    {
        var request = localPage with { IsStatic = true };
        var first = await SendAsync<ContentRevisionDto>(Items, request, Created).ConfigureAwait(false);
        var pagePath = $"{Items}/{first.ContentPublicId:D}";
        var revisions = pagePath + "/revisions";
        var activations = pagePath + "/activations";
        var usages = pagePath + "/usages";
        var removals = pagePath + "/removals";
        var pageOptions = $"{Models}/{page.ModelPublicId:D}/static?version={page.Version}&code={page.Designer!.Page!.Code}";
        var drafts = pageOptions + "&includeDrafts=true";
        var available = await SendAsync<StaticInstanceDto[]>(drafts, null, OK).ConfigureAwait(false);
        var choice = available.Single();
        var draft = first.IsStatic && choice.PublicId == first.ContentPublicId && !choice.IsPublished;
        Check(draft, "The static page draft is not available in the type catalog.");

        var link = new ContentValueInput { InstancePublicId = first.ContentPublicId };
        var fields = new Dictionary<string, ContentValueInput>(localSite.Root.Properties!) { ["home"] = link };
        var root = new ContentValueInput { Properties = fields };
        var siteRequest = localSite with { Root = root, IsStatic = true };
        await RejectAsync(Items, siteRequest, BadRequest).ConfigureAwait(false);
        await SelectAsync(first, "0").ConfigureAwait(false);
        var options = await SendAsync<StaticInstanceDto[]>(pageOptions, null, OK).ConfigureAwait(false);
        var publishedPage = options.Single();
        var listed = publishedPage.PublicId == first.ContentPublicId && publishedPage.IsPublished;
        Check(listed, "Published static pages are missing from the site picker.");
        var slots = new Dictionary<string, ContentValueInput>(localPage.Root.Properties!) { ["left"] = link };
        var invalidRoot = new ContentValueInput { Properties = slots };
        var wrongSlot = localPage with { Root = invalidRoot };
        await RejectAsync(Items, wrongSlot, BadRequest).ConfigureAwait(false);

        var owner = await SendAsync<ContentRevisionDto>(Items, siteRequest, Created).ConfigureAwait(false);
        var sitePath = $"{Items}/{owner.ContentPublicId:D}";
        var siteVersions = sitePath + "/revisions";
        var metadata = await SendAsync<ContentItemDto>(sitePath, null, OK).ConfigureAwait(false);
        var marked = owner.IsStatic && metadata.IsStatic && metadata.SiteName == "network";
        Check(marked, "A static site must keep its own name and static status.");
        var position = await ValueAtAsync(owner, "home").ConfigureAwait(false);
        var shared = position.InstancePublicId == first.ContentPublicId && position.Instance == publishedPage
            && position.Properties.Count == 0;
        Check(shared, "A site duplicated the page graph or lost its reference.");
        var initial = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var placement = initial.Single();
        var correct = placement.PublicId == owner.ContentPublicId
            && placement is { Page: "home", PageLabel: "Home", Slot: null, SlotLabel: null, IsPublished: false };
        Check(correct, "A draft site must expose its page placement without a widget slot.");
        var removeFirst = new RemoveContentRequest("1", "1");
        await RejectAsync(removals, removeFirst, Conflict).ConfigureAwait(false);
        await SelectAsync(owner, "0").ConfigureAwait(false);
        var siteOptions = $"{Models}/{site.ModelPublicId:D}/static?version={site.Version}&code={site.Designer!.Site!.Code}";
        var sites = await SendAsync<StaticInstanceDto[]>(siteOptions, null, OK).ConfigureAwait(false);
        var publishedSite = sites.Single();
        var named = publishedSite.PublicId == owner.ContentPublicId && publishedSite.Name == metadata.SiteName;
        Check(named, "The static site picker must use the existing site name.");
        Console.WriteLine("PASS: site and page flags, static page selection, draft placements and removal protection.");

        var demote = new CreateRevisionRequest("1", "1", [], IsStatic: false);
        var unmarked = await SendAsync<ContentRevisionDto>(revisions, demote, Created).ConfigureAwait(false);
        var plain = await SendAsync<ContentRevisionDto>(siteVersions, demote, Created).ConfigureAwait(false);
        var reused = !unmarked.IsStatic && !plain.IsStatic
            && unmarked.RootValueId == first.RootValueId && plain.RootValueId == owner.RootValueId;
        Check(reused, "Changing the static flag must preserve content roots.");
        var overlapping = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var unique = overlapping is [{ Page: "home", Slot: null }] && overlapping[0].PublicId == owner.ContentPublicId;
        Check(unique, "A placement present in the latest and published revisions must be reported once.");
        var clear = new ActivationRequest("2", "1");
        var withdraw = new ActivationRequest(null, "1");
        await RejectAsync(activations, clear, Conflict).ConfigureAwait(false);
        await RejectAsync(activations, withdraw, Conflict).ConfigureAwait(false);
        await SelectAsync(plain, "1").ConfigureAwait(false);
        var hidden = await SendAsync<StaticInstanceDto[]>(siteOptions, null, OK).ConfigureAwait(false);
        var excluded = hidden.Length == 0;
        Check(excluded, "A published nonstatic site is still listed as reusable.");

        var replace = new ContentReplacement("/home", localPage.Root);
        var detach = new CreateRevisionRequest("2", "2", [replace], IsStatic: true);
        var detached = await SendAsync<ContentRevisionDto>(siteVersions, detach, Created).ConfigureAwait(false);
        var local = await ValueAtAsync(detached, "home").ConfigureAwait(false);
        var independent = detached.IsStatic && local is { InstancePublicId: null, Properties.Count: 2 };
        Check(independent, "Detaching a page must restore local widget fields.");
        var active = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var retained = active is [{ Version: "2", IsPublished: true, Page: "home", Slot: null }];
        Check(retained, "An unpublished detachment hid a live page reference.");
        var removeSecond = new RemoveContentRequest("2", "1");
        await RejectAsync(removals, removeSecond, Conflict).ConfigureAwait(false);
        await SelectAsync(detached, "2").ConfigureAwait(false);
        var unused = await SendAsync<InstanceUsageDto[]>(usages, null, OK).ConfigureAwait(false);
        var free = unused.Length == 0;
        Check(free, "Historical site versions must not block removal.");
        await SelectAsync(unmarked, "1").ConfigureAwait(false);
        var promote = new CreateRevisionRequest("2", "2", [], IsStatic: true);
        var restored = await SendAsync<ContentRevisionDto>(revisions, promote, Created).ConfigureAwait(false);
        var historicalPath = revisions + "/2";
        var historical = await SendAsync<ContentRevisionDto>(historicalPath, null, OK).ConfigureAwait(false);
        var separate = !historical.IsStatic && restored.IsStatic && restored.RootValueId == first.RootValueId;
        Check(separate, "Restoring a static page must not rewrite earlier flags or copy its data.");
        await SelectAsync(restored, "2").ConfigureAwait(false);
        Console.WriteLine("PASS: versioned site and page status, deduplicated usages, live detachment and graph reuse.");

        var staleVersion = new RemoveContentRequest("2", "3");
        var staleSelection = new RemoveContentRequest("3", "2");
        await RejectAsync(removals, staleVersion, Conflict).ConfigureAwait(false);
        await RejectAsync(removals, staleSelection, Conflict).ConfigureAwait(false);
        await RemovePublishedAsync(pagePath, drafts).ConfigureAwait(false);
        var siteActivations = sitePath + "/activations";
        var rollback = new ActivationRequest("1", "3");
        await RejectAsync(siteActivations, rollback, Conflict).ConfigureAwait(false);
        var lookup = $"{Sites}/published?domain={metadata.Domain}";
        var live = await SendAsync<ContentRevisionDto>(lookup, null, OK).ConfigureAwait(false);
        var preserved = live.Id == detached.Id;
        Check(preserved, "Trying to restore a removed page changed the live site.");
        await RemovePublishedAsync(sitePath, siteOptions).ConfigureAwait(false);
        await SendAsync<JsonElement>(lookup, null, NotFound).ConfigureAwait(false);
        var byType = $"{Sites}/{site.ModelPublicId:D}/instances";
        var instances = await SendAsync<SiteInstance[]>(byType, null, OK).ConfigureAwait(false);
        var missing = instances.All(item => item.PublicId != owner.ContentPublicId);
        Check(missing, "The removed site is still visible in the site directory.");
        Console.WriteLine("PASS: removal checks both version counters, withdraws published instances and prevents stale restoration.");
    }

    private async Task RemovePublishedAsync(string path, string catalog)
    {
        var removals = path + "/removals";
        var request = new RemoveContentRequest("3", "3");
        using var response = await _client.PostAsJsonAsync(removals, request, _token).ConfigureAwait(false);
        var removed = response.StatusCode == NoContent;
        var message = $"Removal at {path} returned {response.StatusCode}.";
        Check(removed, message);
        await SendAsync<JsonElement>(path, null, NotFound).ConfigureAwait(false);
        var rows = await SendAsync<StaticInstanceDto[]>(catalog, null, OK).ConfigureAwait(false);
        var hidden = rows.Length == 0;
        Check(hidden, "A removed instance was still available in the static picker.");
    }
}
