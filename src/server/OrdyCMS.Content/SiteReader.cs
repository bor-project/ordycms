using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

public interface ISiteReader
{
    Task<SiteSummary[]> ListAsync(CancellationToken token);
    Task<SiteInstance[]> InstancesAsync(Guid publicId, CancellationToken token);
    Task<ContentRevisionDto> PublishedAsync(string domain, CancellationToken token);
}

internal sealed class SiteReader : ISiteReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;
    private readonly IContentReader _content;

    /// <summary>
    /// ctor
    /// </summary>
    public SiteReader(IDbContextFactory<ContentDbContext> factory, IContentReader content)
    {
        _factory = factory;
        _content = content;
    }

    internal static IQueryable<ModelDefinition> Models(ContentDbContext database) =>
        database.ModelDefinitions.AsNoTracking().Where(model => model.Code.StartsWith(SiteSchema.Prefix)
            && model.ModelVersions.Any(version => version.ModelDesign != null
                && version.ModelDesign.RootNode.DesignEdgeParents.Any(edge => edge.MemberName == "site")));

    public async Task<SiteSummary[]> ListAsync(CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var query = Models(database);
        var rows = await DesignCatalog.ReadAsync<Designer>(database, query, token).ConfigureAwait(false);
        return rows.Select(Summary).ToArray();
    }

    private static SiteSummary Summary(CatalogEntry<Designer> row)
    {
        var latest = row.Latest.Site!;
        var active = row.Active?.Site;
        var nodes = Placements(latest);
        var activeNodes = active is null ? null : Placements(active);
        return new SiteSummary(row.PublicId, latest.Code, latest.Name, row.LatestVersion,
            row.ActiveVersion, row.ActiveSequence, active?.Name, nodes, activeNodes);
    }

    private static SiteNode[] Placements(SiteDefinition site) =>
        site.Nodes.Select(node => node with { Slots = null }).ToArray();

    public async Task<SiteInstance[]> InstancesAsync(Guid publicId, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var modelId = await Models(database).Where(model => model.PublicId == publicId)
            .Select(model => (long?)model.Id).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (modelId is null)
        {
            throw new ContentRequestException(ContentError.NotFound, "Тип сайта не найден.");
        }
        var query = database.ContentItems.AsNoTracking()
            .Where(item => item.ContentRemoval == null && item.ContentRevisions.OrderByDescending(row => row.Version)
                .Select(row => row.ModelVersion.ModelDefinitionId).FirstOrDefault() == modelId)
            .OrderByDescending(item => item.Id);
        var rows = await ContentReader.ItemRows(query).ToArrayAsync(token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var latest = row.Latest!;
            var version = ContentIdentifiers.Format(latest.Version);
            var typeVersion = ContentIdentifiers.Format(latest.TypeVersion);
            var active = row.ActiveVersion.HasValue ? ContentIdentifiers.Format(row.ActiveVersion.Value) : null;
            return new SiteInstance(row.PublicId, latest.SiteName!, latest.Domain!, version, typeVersion, active);
        }).ToArray();
    }

    internal static IQueryable<DomainRow> Domains(ContentDbContext database)
    {
        var siteModels = Models(database).Select(model => model.Id)
            .Union(database.ModelDefinitions.Where(model => model.Code.StartsWith("ordy_type_site_")).Select(model => model.Id));
        return database.ContentRoots.AsNoTracking()
            .Where(root => siteModels.Contains(root.ContentRevision.ModelVersion.ModelDefinitionId))
            .Select(root => new DomainRow
            {
                ContentRevisionId = root.ContentRevisionId,
                ContentItemId = root.ContentRevision.ContentItemId,
                PublicId = root.ContentRevision.ContentItem.PublicId,
                Version = root.ContentRevision.Version,
                Domain = root.RootValue.ObjectMemberObjectValues.Where(member => member.PropertyDefinition.Code == "domain")
                    .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault(),
                ActiveId = root.ContentRevision.ContentItem.ContentActivations.OrderByDescending(entry => entry.Sequence)
                    .Select(entry => entry.ContentRevisionId).FirstOrDefault()
            });
    }

    public async Task<ContentRevisionDto> PublishedAsync(string domain, CancellationToken token)
    {
        var host = domain.Trim().ToLowerInvariant();
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var site = await Domains(database).Where(row => row.Domain == host && row.ContentRevisionId == row.ActiveId)
            .Select(row => new { row.PublicId, row.Version })
            .SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (site is null)
        {
            throw new ContentRequestException(ContentError.NotFound, "На этом домене нет опубликованного сайта.");
        }
        var version = ContentIdentifiers.Format(site.Version);
        return await _content.GetRevisionAsync(site.PublicId, version, token).ConfigureAwait(false);
    }

    internal sealed record DomainRow
    {
        public long ContentRevisionId { get; init; }
        public long ContentItemId { get; init; }
        public Guid PublicId { get; init; }
        public long Version { get; init; }
        public string? Domain { get; init; }
        public long? ActiveId { get; init; }
    }
}
