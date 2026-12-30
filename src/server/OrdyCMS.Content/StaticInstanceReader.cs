using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

public interface IStaticInstanceReader
{
    Task<StaticInstanceDto[]> ListAsync(
        Guid publicId,
        string version,
        string? code,
        bool includeDrafts,
        CancellationToken token);

    Task<InstanceUsageDto[]> UsagesAsync(Guid publicId, CancellationToken token);
}

internal sealed class StaticInstanceReader : IStaticInstanceReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public StaticInstanceReader(IDbContextFactory<ContentDbContext> factory)
    {
        _factory = factory;
    }

    public async Task<StaticInstanceDto[]> ListAsync(
        Guid publicId,
        string version,
        string? code,
        bool includeDrafts,
        CancellationToken token)
    {
        var number = ContentIdentifiers.Positive(version, nameof(version));
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var candidates = includeDrafts
            ? database.StaticInstances.AsNoTracking().Where(marker =>
                marker.ContentRevision.ContentItem.ContentRemoval == null
                && (marker.ContentRevision.Version == marker.ContentRevision.ContentItem.ContentRevisions.Max(row => row.Version)
                    || marker.ContentRevisionId == marker.ContentRevision.ContentItem.ContentActivations
                        .OrderByDescending(entry => entry.Sequence).Select(entry => entry.ContentRevisionId).FirstOrDefault()))
            : InstancePublication.Published(database);
        var query = candidates.Where(marker => marker.ContentRevision.ModelVersion.ModelDefinition.PublicId == publicId
            && marker.ContentRevision.ModelVersion.Version == number
            && (code == null || (marker.ContentRevision.RevisionLayout!.SharedType ?? marker.ContentRevision.TypeDefinition.Code) == code))
            .OrderByDescending(marker => marker.ContentRevision.ContentItemId)
            .ThenByDescending(marker => marker.ContentRevision.Version);
        return await DescribeAsync(query, token).ConfigureAwait(false);
    }

    internal static async Task<Dictionary<Guid, StaticInstanceDto>> ResolveAsync(
        ContentDbContext database,
        Guid[] ids,
        CancellationToken token)
    {
        if (ids.Length == 0)
        {
            return [];
        }
        var query = InstancePublication.Published(database)
            .Where(marker => ids.Contains(marker.ContentRevision.ContentItem.PublicId));
        var results = await DescribeAsync(query, token).ConfigureAwait(false);
        return results.ToDictionary(row => row.PublicId);
    }

    private static async Task<StaticInstanceDto[]> DescribeAsync(
        IQueryable<StaticInstance> instances,
        CancellationToken token)
    {
        var rows = await instances.Select(marker => marker.ContentRevision).Select(revision => new
        {
            revision.ContentItem.PublicId,
            Name = revision.RevisionLayout!.Name ?? revision.ContentRoot!.RootValue.ObjectMemberObjectValues
                .Where(member => member.MemberValue.LiteralValue!.LiteralText != null
                    && member.MemberValue.LiteralValue.LiteralText.Value.Trim() != "")
                .OrderByDescending(member => member.PropertyDefinition.Code == "site_name")
                .ThenByDescending(member => member.PropertyDefinition.Code == "title" || member.PropertyDefinition.Code == "name")
                .ThenBy(member => member.PropertyDefinitionId)
                .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value.Trim().Substring(0, 160))
                .FirstOrDefault(),
            revision.Version,
            revision.ContentRoot!.RootValueId,
            IsPublished = revision.Id == revision.ContentItem.ContentActivations.OrderByDescending(row => row.Sequence)
                .Select(row => row.ContentRevisionId).FirstOrDefault()
        }).ToArrayAsync(token).ConfigureAwait(false);
        return rows.DistinctBy(row => row.PublicId).Select(row =>
        {
            var name = row.Name ?? $"Экземпляр {row.PublicId.ToString("D")[..8]}";
            var version = ContentIdentifiers.Format(row.Version);
            var root = ContentIdentifiers.Format(row.RootValueId);
            return new StaticInstanceDto(row.PublicId, name, version, root, row.IsPublished);
        }).ToArray();
    }

    public async Task<InstanceUsageDto[]> UsagesAsync(Guid publicId, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var itemId = await database.ContentItems.AsNoTracking()
            .Where(item => item.ContentRemoval == null && item.PublicId == publicId)
            .Select(item => (long?)item.Id).SingleOrDefaultAsync(token).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "Экземпляр не найден.");
        var usages = await InstancePublication.UsagesAsync(database, itemId, true, token).ConfigureAwait(false);
        var query = from usage in usages
                    join revision in database.ContentRevisions on usage.RevisionId equals revision.Id
                    orderby revision.ContentItemId, revision.Version descending, usage.Page, usage.Slot
                    select new
                    {
                        revision.ContentItem.PublicId,
                        revision.Version,
                        revision.ModelVersionId,
                        IsPublished = revision.Id == revision.ContentItem.ContentActivations.OrderByDescending(row => row.Sequence)
                            .Select(row => row.ContentRevisionId).FirstOrDefault(),
                        Name = revision.RevisionLayout!.Name ?? revision.ContentRoot!.RootValue.ObjectMemberObjectValues
                            .Where(member => member.PropertyDefinition.Code == "site_name" || member.PropertyDefinition.Code == "title")
                            .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value)
                            .FirstOrDefault(),
                        usage.Page,
                        usage.Slot
                    };
        var rows = await query.ToArrayAsync(token).ConfigureAwait(false);
        var ids = rows.Select(row => row.ModelVersionId).Distinct().ToArray();
        var designs = await DesignStore.ReadDesignsAsync<Designer>(database, ids, token).ConfigureAwait(false);
        return rows.OrderByDescending(row => row.IsPublished).DistinctBy(row => (row.PublicId, row.Page, row.Slot)).Select(row =>
        {
            var version = ContentIdentifiers.Format(row.Version);
            var design = designs.GetValueOrDefault(row.ModelVersionId);
            var primaryPage = design?.Blueprint?.Kind == "site" && row.Page is null
                && row.Slot?.StartsWith("children:", StringComparison.Ordinal) == true;
            if (design?.Blueprint is { } blueprint)
            {
                var page = primaryPage ? row.Slot!["children:".Length..] : row.Page;
                var position = primaryPage ? null : row.Slot;
                var pageTitle = int.TryParse(page, out var index) ? $"Страница {index + 1}" : null;
                var part = position?.Split(':');
                var region = page is null ? blueprint.Regions?.FirstOrDefault(area => area.Code == part?[0]) : null;
                var regionName = region?.Name ?? "Виджет";
                var title = part?.Length == 2 && int.TryParse(part[1], out var order) ? $"{regionName} {order + 1}" : null;
                var owner = row.Name ?? blueprint.Name;
                return new InstanceUsageDto(row.PublicId, version, owner, page, position, pageTitle, title, row.IsPublished);
            }
            var sitePage = design?.Site is not null && row.Page is null;
            var pageCode = sitePage ? row.Slot : row.Page;
            var slotCode = sitePage ? null : row.Slot;
            var node = design?.Site?.Nodes.FirstOrDefault(page => page.Code == pageCode);
            var slots = node?.Slots ?? design?.Page?.Slots;
            var slot = slots?.FirstOrDefault(entry => entry.Code == slotCode);
            var name = row.Name ?? design?.Page?.Name ?? $"Экземпляр {row.PublicId.ToString("D")[..8]}";
            var label = slot?.Label ?? slotCode;
            return new InstanceUsageDto(row.PublicId, version, name, pageCode, slotCode, node?.Label, label, row.IsPublished);
        }).ToArray();
    }
}
