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
        return await DescribeAsync(database, query, token).ConfigureAwait(false);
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
        var results = await DescribeAsync(database, query, token).ConfigureAwait(false);
        return results.ToDictionary(row => row.PublicId);
    }

    private static async Task<StaticInstanceDto[]> DescribeAsync(
        ContentDbContext database,
        IQueryable<StaticInstance> instances,
        CancellationToken token)
    {
        var widgetPrefix = BlueprintCompiler.ModelPrefix("widget");
        var rows = await instances.Select(marker => marker.ContentRevision).Select(revision => new
        {
            revision.ContentItem.PublicId,
            revision.ModelVersionId,
            IsWidget = revision.ModelVersion.ModelDefinition.Code.StartsWith(widgetPrefix),
            revision.RevisionLayout!.Name,
            Texts = revision.ContentRoot!.RootValue.ObjectMemberObjectValues
                .Where(member => member.MemberValue.LiteralValue!.LiteralText != null
                    && member.MemberValue.LiteralValue.LiteralText.Value.Trim() != "")
                .OrderByDescending(member => member.PropertyDefinition.Code == "site_name")
                .ThenByDescending(member => member.PropertyDefinition.Code == "title" || member.PropertyDefinition.Code == "name")
                .ThenBy(member => member.PropertyDefinitionId)
                .Select(member => new
                {
                    member.PropertyDefinition.Code,
                    Text = member.MemberValue.LiteralValue!.LiteralText!.Value.Trim().Substring(0, 160)
                }).ToArray(),
            revision.Version,
            revision.ContentRoot!.RootValueId,
            IsPublished = revision.Id == revision.ContentItem.ContentActivations.OrderByDescending(row => row.Sequence)
                .Select(row => row.ContentRevisionId).FirstOrDefault()
        }).ToArrayAsync(token).ConfigureAwait(false);
        var visible = rows.DistinctBy(row => row.PublicId).ToArray();
        var ids = visible.Where(row => row.IsWidget && row.Name == null && row.Texts.Length > 0)
            .Select(row => row.ModelVersionId).Distinct().ToArray();
        var designs = await DesignStore.ReadDesignsAsync<Designer>(database, ids, token).ConfigureAwait(false);
        var labels = designs.ToDictionary(pair => pair.Key, pair => pair.Value.Blueprint!.Fields
            .Where(field => !field.Hidden && !field.HideEditor && field.Kind is "text" or "email" or "slug")
            .Select(field => field.Code).ToArray());
        return visible.Select(row =>
        {
            var name = row.Name;
            if (name == null && labels.TryGetValue(row.ModelVersionId, out var fields))
            {
                var values = row.Texts.ToDictionary(text => text.Code, text => text.Text);
                name = fields.Select(values.GetValueOrDefault).FirstOrDefault(text => text != null);
            }
            else if (!row.IsWidget)
            {
                name ??= row.Texts.FirstOrDefault()?.Text;
            }
            name ??= $"Экземпляр {row.PublicId.ToString("D")[..8]}";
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
            if (design?.Blueprint is { } blueprint)
            {
                var path = row.Slot?.Split('/') ?? [];
                var primary = blueprint.Kind == "site" && path.Length > 0
                    && path[0].StartsWith("children:", StringComparison.Ordinal);
                var page = primary ? path[0]["children:".Length..] : null;
                var position = primary ? path.Length == 1 ? null : string.Join('/', path, 1, path.Length - 1) : row.Slot;
                var pageTitle = int.TryParse(page, out var index) ? $"Страница {index + 1}" : null;
                var title = PlacementTitle(blueprint, path, primary);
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

    private static string? PlacementTitle(
        Blueprint root,
        string[] path,
        bool skipPage)
    {
        var labels = new List<string>();
        var current = new[] { root };
        foreach (var segment in path)
        {
            var location = segment.Split(':');
            if (location.Length != 2 || !int.TryParse(location[1], out var order))
            {
                return null;
            }
            var matches = current.SelectMany(BlueprintValues.Regions)
                .Where(region => region.Code == location[0]).ToArray();
            if (!skipPage)
            {
                var names = matches.Select(region => region.Name).Distinct().ToArray();
                var label = names.Length == 1 ? names[0] : "Виджет";
                var title = $"{label} {order + 1}";
                labels.Add(title);
            }
            skipPage = false;
            current = matches.SelectMany(region => region.Children)
                .DistinctBy(rule => rule.TypeCode).Select(rule => rule.Target!).ToArray();
        }
        return labels.Count == 0 ? null : string.Join(" / ", labels);
    }
}
