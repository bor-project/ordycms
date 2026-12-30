using Microsoft.EntityFrameworkCore;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed record CatalogEntry<T>(
    Guid PublicId,
    string LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    T Latest,
    T? Active) where T : class;

internal static class DesignCatalog
{
    internal static async Task<CatalogEntry<T>[]> ReadAsync<T>(
        ContentDbContext database,
        IQueryable<ModelDefinition> query,
        CancellationToken token) where T : class
    {
        var rows = await query.OrderByDescending(model => model.Id)
            .Select(model => new
            {
                model.PublicId,
                LatestId = model.ModelVersions.OrderByDescending(item => item.Version)
                    .Select(item => item.Id).First(),
                Latest = model.ModelVersions.Max(item => item.Version),
                ActiveId = model.ModelActivations.OrderByDescending(item => item.Sequence)
                    .Select(item => item.ModelVersionId).FirstOrDefault(),
                Active = model.ModelActivations.OrderByDescending(item => item.Sequence)
                    .Select(item => item.ModelVersion == null ? (long?)null : item.ModelVersion.Version).FirstOrDefault(),
                Sequence = model.ModelActivations.Max(item => (long?)item.Sequence) ?? 0L
            }).ToArrayAsync(token).ConfigureAwait(false);
        var ids = rows.Select(row => row.LatestId).Concat(rows.Where(row => row.ActiveId.HasValue)
            .Select(row => row.ActiveId!.Value)).Distinct().ToArray();
        var definitions = await DesignStore.ReadDesignsAsync<T>(database, ids, token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var latest = definitions[row.LatestId];
            var active = row.ActiveId.HasValue ? definitions[row.ActiveId.Value] : null;
            var latestVersion = ContentIdentifiers.Format(row.Latest);
            var activeVersion = row.Active.HasValue ? ContentIdentifiers.Format(row.Active.Value) : null;
            var sequence = ContentIdentifiers.Format(row.Sequence);
            return new CatalogEntry<T>(row.PublicId, latestVersion, activeVersion, sequence, latest, active);
        }).ToArray();
    }

    internal static async Task RequirePublishedAsync(
        ContentDbContext database,
        HashSet<(Guid PublicId, string Version)> pins,
        string message,
        CancellationToken token,
        bool failOnContention = false)
    {
        if (pins.Count == 0)
        {
            return;
        }

        var ids = pins.Select(pin => pin.PublicId).Distinct().ToArray();
        if (failOnContention)
        {
            var command = (FormattableString)$"""
                SELECT pg_try_advisory_xact_lock_shared(id) AS "Value"
                FROM content.model_definition WHERE public_id = ANY({ids}) ORDER BY id
                """;
            var locks = await database.Database.SqlQuery<bool>(command).ToArrayAsync(token).ConfigureAwait(false);
            if (locks.Contains(false))
            {
                throw new ContentRequestException(ContentError.Conflict,
                    "Вложенный виджет сейчас изменяется. Повторите сохранение через несколько секунд.");
            }
        }
        else
        {
            var command = (FormattableString)$"""
                SELECT pg_advisory_xact_lock_shared(id)
                FROM content.model_definition WHERE public_id = ANY({ids}) ORDER BY id
                """;
            await database.Database.ExecuteSqlAsync(command, token).ConfigureAwait(false);
        }
        var rows = await database.ModelDefinitions.AsNoTracking().Where(model => ids.Contains(model.PublicId))
            .Select(model => new
            {
                model.PublicId,
                Active = model.ModelActivations.OrderByDescending(row => row.Sequence)
                    .Select(row => row.ModelVersion == null ? (long?)null : row.ModelVersion.Version).FirstOrDefault()
            }).ToArrayAsync(token).ConfigureAwait(false);
        var published = rows.Where(row => row.Active.HasValue)
            .Select(row => (row.PublicId, ContentIdentifiers.Format(row.Active!.Value)));
        if (!pins.IsSubsetOf(published))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, message);
        }
    }
}
