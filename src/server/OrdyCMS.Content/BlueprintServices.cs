using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

public interface IBlueprintReader
{
    Task<BlueprintSummary[]> ListAsync(string kind, CancellationToken token);
}

public interface IBlueprintWriter
{
    Task<ModelSchemaDto> CreateBlueprintAsync(Blueprint blueprint, CancellationToken token);

    Task<ModelSchemaDto> ReviseBlueprintAsync(
        Guid publicId,
        CreateBlueprintVersionRequest request,
        CancellationToken token);
}

internal sealed class BlueprintReader : IBlueprintReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public BlueprintReader(IDbContextFactory<ContentDbContext> factory)
    {
        _factory = factory;
    }

    public async Task<BlueprintSummary[]> ListAsync(string kind, CancellationToken token)
    {
        var prefix = BlueprintCompiler.ModelPrefix(kind);
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        var query = database.ModelDefinitions.AsNoTracking().Where(model => model.Code.StartsWith(prefix)
            && model.ModelVersions.Any(version => version.ModelDesign != null
                && version.ModelDesign.RootNode.DesignEdgeParents.Any(edge => edge.MemberName == "blueprint")));
        var rows = await DesignCatalog.ReadAsync<Designer>(database, query, token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var latest = row.Latest.Blueprint!;
            var active = row.Active?.Blueprint;
            var children = Children(latest);
            var activeChildren = Children(active);
            var parents = latest.AllowedParents ?? [];
            var activeParents = active?.AllowedParents ?? [];
            var activeIsPrivate = active?.IsPrivate ?? false;
            return new BlueprintSummary(row.PublicId, latest.Code, latest.Name, row.LatestVersion,
                row.ActiveVersion, row.ActiveSequence, active?.Name, children, activeChildren,
                latest.IsPrivate, parents, activeIsPrivate, activeParents);
        }).ToArray();
    }

    private static Guid[] Children(Blueprint? blueprint)
    {
        if (blueprint is null)
        {
            return [];
        }
        return BlueprintCompiler.Rules(blueprint).Select(item => item.PublicId).Distinct().ToArray();
    }
}
