using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

public interface IWidgetReader
{
    Task<WidgetSummary[]> ListAsync(CancellationToken token);
}

internal sealed class WidgetReader : IWidgetReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public WidgetReader(IDbContextFactory<ContentDbContext> factory)
    {
        _factory = factory;
    }

    internal static IQueryable<ModelDefinition> Models(ContentDbContext database) =>
        database.ModelDefinitions.AsNoTracking().Where(model => model.Code.StartsWith(WidgetSchema.Prefix)
            && model.ModelVersions.Any(version => version.ModelDesign != null
                && version.ModelDesign.RootNode.DesignEdgeParents.Any(edge => edge.MemberName == "widget")));

    public async Task<WidgetSummary[]> ListAsync(CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var query = Models(database);
        var rows = await DesignCatalog.ReadAsync<Designer>(database, query, token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var form = WidgetSchema.Root(row.Latest);
            var activeName = row.Active is null ? null : WidgetSchema.Root(row.Active).Label;
            var count = form.Tabs[0].Groups[0].Fields.Count;
            return new WidgetSummary(row.PublicId, form.Code, row.LatestVersion, row.ActiveVersion,
                row.ActiveSequence, form.Label, count, activeName);
        }).ToArray();
    }
}
