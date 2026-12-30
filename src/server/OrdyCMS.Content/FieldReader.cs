using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

public interface IFieldReader
{
    Task<FieldSummary[]> ListAsync(CancellationToken token);
    Task<FieldVersion[]> VersionsAsync(Guid publicId, CancellationToken token);
    Task<StaticFieldItem[]> StaticItemsAsync(string target, CancellationToken token);
    Task<FieldTarget[]> TargetsAsync(CancellationToken token);
    Task<FieldUsage[]> UsagesAsync(Guid publicId, CancellationToken token);
}

internal sealed class FieldReader : IFieldReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public FieldReader(IDbContextFactory<ContentDbContext> factory)
    {
        _factory = factory;
    }

    public async Task<FieldSummary[]> ListAsync(CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        return await FieldStore.ReadAsync(database, null, token).ConfigureAwait(false);
    }

    public async Task<FieldVersion[]> VersionsAsync(Guid publicId, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var modelId = await FieldStore.FindAsync(database, publicId, token).ConfigureAwait(false);
        var rows = await database.ModelVersions.AsNoTracking().Where(item => item.ModelDefinitionId == modelId)
            .OrderByDescending(item => item.Version)
            .Select(item => new { item.Id, item.Version, item.CreatedAt })
            .ToArrayAsync(token).ConfigureAwait(false);
        var ids = rows.Select(item => item.Id).ToArray();
        var definitions = await DesignStore.ReadDesignsAsync<FieldDefinition>(database, ids, token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var version = ContentIdentifiers.Format(row.Version);
            return new FieldVersion(version, row.CreatedAt, definitions[row.Id]);
        }).ToArray();
    }

    public async Task<FieldTarget[]> TargetsAsync(CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var schemas = await ReadFormsAsync(database, false, token).ConfigureAwait(false);
        var targets = new List<FieldTarget>();
        foreach (var schema in schemas)
        {
            foreach (var form in schema.Types.Where(form => form.Role is "element" or "document"))
            {
                var id = $"{schema.PublicId:D}@{schema.Version}:{form.Code}";
                var level = form.Role == "document" ? 1 : 2;
                var target = new FieldTarget(id, level, form.Label, form.Code);
                targets.Add(target);
            }
        }
        return targets.ToArray();
    }

    public async Task<StaticFieldItem[]> StaticItemsAsync(string target, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        return await StaticFieldItems.ListAsync(database, target, token).ConfigureAwait(false);
    }

    public async Task<FieldUsage[]> UsagesAsync(Guid publicId, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await FieldStore.FindAsync(database, publicId, token).ConfigureAwait(false);
        var schemas = await ReadFormsAsync(database, true, token).ConfigureAwait(false);
        var usages = new List<FieldUsage>();
        foreach (var schema in schemas)
        {
            var forms = schema.Types.ToDictionary(form => form.Code);
            foreach (var form in schema.Types)
            {
                var fields = FieldBindings.Placements(form, forms);
                foreach (var placement in fields.Where(item => item.Field.FieldRef!.PublicId == publicId))
                {
                    var field = placement.Field;
                    var usage = new FieldUsage(schema.PublicId, schema.Code, schema.Version,
                        form.Code, form.Label, field.Code, field.FieldRef!.Version, placement.Owner, placement.Path);
                    usages.Add(usage);
                }
            }
        }
        return usages.ToArray();
    }

    private static async Task<SchemaForms[]> ReadFormsAsync(
        ContentDbContext database,
        bool includeLatest,
        CancellationToken token)
    {
        var sites = SiteReader.Models(database).Select(site => site.Id);
        var rows = await FieldStore.SchemaVersions(database)
            .Where(item => !sites.Contains(item.ModelDefinitionId))
            .Where(item => item.ModelDesign != null)
            .Where(item => item.Id == item.ModelDefinition.ModelActivations.OrderByDescending(entry => entry.Sequence)
                    .Select(entry => entry.ModelVersionId).FirstOrDefault()
                || includeLatest && item.Version == item.ModelDefinition.ModelVersions.Max(entry => entry.Version))
            .OrderBy(item => item.ModelDefinition.Code).ThenByDescending(item => item.Version)
            .Select(item => new { item.Id, item.Version, item.ModelDefinition.PublicId, item.ModelDefinition.Code })
            .ToArrayAsync(token).ConfigureAwait(false);
        var ids = rows.Select(item => item.Id).ToArray();
        var forms = await DesignStore.ReadDesignsAsync<Designer>(database, ids, token).ConfigureAwait(false);
        var items = await FieldBindings.ListItemsAsync(database, forms, token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var version = ContentIdentifiers.Format(row.Version);
            var designer = forms[row.Id];
            var types = designer.Types.Where(form =>
            {
                var key = (row.Id, form.Code);
                return !items.Contains(key) && (designer.Page is null || designer.Page.Code == form.Code);
            }).ToArray();
            return new SchemaForms(row.PublicId, row.Code, version, types);
        }).ToArray();
    }

    private sealed record SchemaForms(Guid PublicId, string Code, string Version, FormType[] Types);
}
