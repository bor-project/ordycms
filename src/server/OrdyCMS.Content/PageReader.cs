using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

public interface IPageReader
{
    Task<PageSummary[]> ListAsync(CancellationToken token);
}

internal sealed class PageReader : IPageReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public PageReader(IDbContextFactory<ContentDbContext> factory)
    {
        _factory = factory;
    }

    internal static IQueryable<ModelDefinition> Models(ContentDbContext database) =>
        database.ModelDefinitions.AsNoTracking().Where(model => model.Code.StartsWith(PageSchema.Prefix)
            && model.ModelVersions.Any(version => version.ModelDesign != null
                && version.ModelDesign.RootNode.DesignEdgeParents.Any(edge => edge.MemberName == "page")));

    public async Task<PageSummary[]> ListAsync(CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var query = Models(database);
        var rows = await DesignCatalog.ReadAsync<Designer>(database, query, token).ConfigureAwait(false);
        return rows.Select(Summary).ToArray();
    }

    private static PageSummary Summary(CatalogEntry<Designer> row)
    {
        var latest = row.Latest.Page!;
        var active = row.Active?.Page;
        var slots = Placements(latest);
        var activeSlots = active is null ? null : Placements(active);
        return new PageSummary(row.PublicId, latest.Code, latest.Name, row.LatestVersion,
            row.ActiveVersion, row.ActiveSequence, active?.Name, slots, activeSlots);
    }

    private static PageSlot[] Placements(PageDefinition page) =>
        page.Slots.Select(slot => slot with { Conditions = null }).ToArray();
}
