using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed partial class ContentWriter
{
    private async Task<ContentRevisionDto> SaveNewAsync(
        ContentDbContext database,
        long modelId,
        long typeId,
        ContentValueInput input,
        bool isStatic,
        LayoutInput? layout,
        CancellationToken token,
        bool nested = false)
    {
        var item = new ContentItem();
        var revision = new ContentRevision { ContentItem = item, ModelVersionId = modelId, TypeDefinitionId = typeId };
        var builder = new ContentGraphBuilder(database, revision, 0, _options);
        builder.Bindings.IsStatic = isStatic;
        var value = await builder.BuildAsync(input, typeId, 0, token).ConfigureAwait(false);
        var root = AddRoot(database, revision, value);
        var layouts = new LayoutBuilder(database, builder, revision, _options);
        var savedLayout = await layouts.SaveAsync(layout, null, token, nested).ConfigureAwait(false);
        await InstancePublication.ValidateTargetsAsync(database, revision.Id, token).ConfigureAwait(false);
        await layouts.Media.BindAsync(database, revision.Id, _media, token).ConfigureAwait(false);
        var result = Describe(revision, item.PublicId, root.RootValueId);
        return result with { Layout = savedLayout, IsStatic = isStatic };
    }

    private async Task<ContentValueInput> CreateNestedAsync(
        ContentDbContext database,
        long modelId,
        ContentValueInput input,
        string path,
        CancellationToken token)
    {
        if (!HasStatic(input))
        {
            return input;
        }
        var designer = await DesignStore.ReadDesignAsync<Designer>(database, modelId, token).ConfigureAwait(false);
        var root = designer?.Blueprint ?? throw InvalidPlacement();
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        var remaining = _options.MaxNodes;
        return await VisitAsync(input).ConfigureAwait(false);

        async Task<ContentValueInput> VisitAsync(ContentValueInput node)
        {
            if (--remaining < 0 || parts.Count > _options.MaxDepth)
            {
                throw InvalidPlacement();
            }
            if (node.Properties is { } members)
            {
                var properties = new Dictionary<string, ContentValueInput>();
                foreach (var (name, value) in members)
                {
                    if (value is null)
                    {
                        throw InvalidPlacement();
                    }
                    parts.Add(name);
                    properties[name] = await VisitAsync(value).ConfigureAwait(false);
                    parts.RemoveAt(parts.Count - 1);
                }
                node = node with { Properties = properties };
            }
            if (node.Items is { } entries)
            {
                var items = new List<ContentValueInput>();
                foreach (var item in entries)
                {
                    if (item is null)
                    {
                        throw InvalidPlacement();
                    }
                    var index = items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    parts.Add(index);
                    var next = await VisitAsync(item).ConfigureAwait(false);
                    items.Add(next);
                    parts.RemoveAt(parts.Count - 1);
                }
                node = node with { Items = items };
            }
            if (!node.MakeStatic)
            {
                return node;
            }
            if (node.Properties is null || node.InstancePublicId is not null || node.ReuseValueId is not null)
            {
                throw InvalidPlacement();
            }
            var child = ResolveChild(root, parts);
            var version = ContentIdentifiers.Positive(child.Version, nameof(child.Version));
            var projection = await database.ModelTypes.AsNoTracking()
                .Where(row => row.ModelVersion.ModelDefinition.PublicId == child.PublicId
                    && row.ModelVersion.Version == version && row.TypeDefinition.Code == child.Target!.Code)
                .Select(row => new { row.ModelVersionId, row.TypeDefinitionId })
                .SingleOrDefaultAsync(token).ConfigureAwait(false) ?? throw InvalidPlacement();
            var content = node with { MakeStatic = false };
            var instance = await SaveNewAsync(database, projection.ModelVersionId, projection.TypeDefinitionId,
                content, true, null, token, nested: true).ConfigureAwait(false);
            var revisionId = ContentIdentifiers.Positive(instance.Id, nameof(instance.Id));
            var itemId = await database.ContentRevisions.Where(row => row.Id == revisionId)
                .Select(row => row.ContentItemId).SingleAsync(token).ConfigureAwait(false);
            if (_media is not null)
            {
                await _media.ValidatePublicationAsync(database, revisionId, token).ConfigureAwait(false);
            }
            var publication = new ContentActivation { ContentItemId = itemId, ContentRevisionId = revisionId };
            database.ContentActivations.Add(publication);
            await database.SaveChangesAsync(token).ConfigureAwait(false);
            return new ContentValueInput { InstancePublicId = instance.ContentPublicId };
        }
    }

    private static bool HasStatic(ContentValueInput? input) =>
        input is not null && (input.MakeStatic || input.Properties?.Values.Any(HasStatic) == true
            || input.Items?.Any(HasStatic) == true);

    private static ChildRule ResolveChild(Blueprint parent, List<string> parts)
    {
        if (parts.Count == 0 || parts.Count % 3 != 0)
        {
            throw InvalidPlacement();
        }
        var result = default(ChildRule);
        for (var index = 0; index < parts.Count; index += 3)
        {
            var groups = BlueprintValues.Regions(parent);
            var group = groups.SingleOrDefault(region => region.Code == parts[index]) ?? throw InvalidPlacement();
            result = group.Children.SingleOrDefault(child => child.Target!.Code == parts[index + 2])
                ?? throw InvalidPlacement();
            parent = result.Target!;
        }
        return result ?? throw InvalidPlacement();
    }

    private static ContentRequestException InvalidPlacement() =>
        new(ContentError.InvalidRequest, "Статическим можно сделать виджет или страницу из разрешённого списка.");
}
