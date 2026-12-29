using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal static class FieldStore
{
    internal const string Prefix = "ordy_field_";

    internal static IQueryable<ModelDefinition> Schemas(ContentDbContext database) =>
        database.ModelDefinitions.AsNoTracking().Where(model => !model.Code.StartsWith(Prefix)
            || model.ModelVersions.Any(version => version.ModelTypes.Any()));

    internal static IQueryable<ModelVersion> SchemaVersions(ContentDbContext database) =>
        database.ModelVersions.AsNoTracking().Where(version => !version.ModelDefinition.Code.StartsWith(Prefix)
            || version.ModelTypes.Any());

    internal static IQueryable<ModelDefinition> Fields(ContentDbContext database) =>
        database.ModelDefinitions.AsNoTracking().Where(model => model.Code.StartsWith(Prefix)
            && !model.ModelVersions.Any(version => version.ModelTypes.Any())
            && model.ModelVersions.Any(version => version.ModelDesign != null));

    internal static async Task<long> FindAsync(
        ContentDbContext database,
        Guid publicId,
        CancellationToken token)
    {
        return await Fields(database).Where(model => model.PublicId == publicId)
            .Select(model => (long?)model.Id).SingleOrDefaultAsync(token).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "Поле не найдено.");
    }

    internal static async Task<FieldSummary[]> ReadAsync(
        ContentDbContext database,
        Guid? publicId,
        CancellationToken token)
    {
        var query = Fields(database);
        if (publicId.HasValue)
        {
            query = query.Where(model => model.PublicId == publicId);
        }

        var rows = await DesignCatalog.ReadAsync<FieldDefinition>(database, query, token).ConfigureAwait(false);
        return rows.Select(row => new FieldSummary(row.PublicId, row.Latest.Code, row.LatestVersion,
            row.ActiveVersion, row.ActiveSequence, row.Latest, row.Active)).ToArray();
    }

    internal static async Task<Dictionary<(Guid, long), long>> ResolveVersionsAsync(
        ContentDbContext database,
        (Guid PublicId, long Version)[] versions,
        bool fields,
        CancellationToken token)
    {
        var publicIds = versions.Select(version => version.PublicId).ToArray();
        var numbers = versions.Select(version => version.Version).ToArray();
        var query = (FormattableString)$"""
            SELECT v.id AS "Id", m.public_id AS "PublicId", v.version AS "Version", m.code AS "Code",
                   EXISTS (SELECT 1 FROM content.model_type mt WHERE mt.model_version_id = v.id) AS "HasTypes"
            FROM unnest({publicIds}, {numbers}) AS p(public_id, version)
            JOIN content.model_definition m ON p.public_id = m.public_id
            JOIN content.model_version v ON m.id = v.model_definition_id AND p.version = v.version
            """;
        var rows = await database.Database.SqlQuery<Target>(query).ToArrayAsync(token).ConfigureAwait(false);
        var valid = rows.Length == versions.Length
            && rows.All(row => (!row.HasTypes && row.Code.StartsWith(Prefix, StringComparison.Ordinal)) == fields);
        if (!valid)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите существующую версию нужного типа.");
        }
        return rows.ToDictionary(row => (row.PublicId, row.Version), row => row.Id);
    }

    private sealed record Target(long Id, Guid PublicId, long Version, string Code, bool HasTypes);
}
