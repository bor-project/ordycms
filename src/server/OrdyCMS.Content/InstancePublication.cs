using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal static class InstancePublication
{
    internal static IQueryable<StaticInstance> Published(ContentDbContext database) =>
        database.StaticInstances.AsNoTracking().Where(marker => marker.ContentRevision.ContentItem.ContentRemoval == null
            && marker.ContentRevisionId == marker.ContentRevision
            .ContentItem.ContentActivations.OrderByDescending(row => row.Sequence)
            .Select(row => row.ContentRevisionId).FirstOrDefault());

    internal static async Task LockTargetsAsync(ContentDbContext database, long[] ids, CancellationToken token)
    {
        var command = (FormattableString)$"SELECT pg_advisory_xact_lock_shared(-id) FROM content.content_item WHERE id = ANY({ids}) ORDER BY id";
        await database.Database.ExecuteSqlAsync(command, token).ConfigureAwait(false);
    }

    internal static async Task ValidateAsync(
        ContentDbContext database,
        long itemId,
        long? revisionId,
        CancellationToken token)
    {
        var published = Published(database);
        var previous = await published.Where(widget => widget.ContentRevision.ContentItemId == itemId)
            .Select(widget => (long?)widget.ContentRevision.ModelVersionId).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (previous.HasValue)
        {
            var compatible = revisionId.HasValue && await database.StaticInstances.AnyAsync(widget =>
                widget.ContentRevisionId == revisionId && widget.ContentRevision.ModelVersionId == previous, token)
                .ConfigureAwait(false);
            if (!compatible)
            {
                var usages = await UsagesAsync(database, itemId, false, token).ConfigureAwait(false);
                if (await usages.AnyAsync(token).ConfigureAwait(false))
                {
                    throw Conflict("Экземпляр используется в опубликованных объектах. Отвяжите его от них и опубликуйте изменения.");
                }
            }
        }
        if (!revisionId.HasValue)
        {
            return;
        }

        await ValidateTargetsAsync(database, revisionId.Value, token).ConfigureAwait(false);
    }

    internal static async Task ValidateTargetsAsync(
        ContentDbContext database,
        long revisionId,
        CancellationToken token)
    {
        var reachable = RevisionGraph.Values(database, revisionId);
        var ids = await database.InstanceReferences.AsNoTracking()
            .Where(link => reachable.Contains(link.DataValueId))
            .Select(link => link.TargetContentItemId).Distinct().ToArrayAsync(token).ConfigureAwait(false);
        var legacy = await LegacyReferences.TargetsAsync(database, revisionId, token).ConfigureAwait(false);
        if (ids.Length == 0 && legacy.Length == 0)
        {
            return;
        }
        var keys = ids.Union(legacy).ToArray();
        await LockTargetsAsync(database, keys, token).ConfigureAwait(false);
        var published = Published(database);
        var count = await published.CountAsync(marker => ids.Contains(marker.ContentRevision.ContentItemId), token)
            .ConfigureAwait(false);
        if (count != ids.Length || await database.ContentRemovals.AnyAsync(row => legacy.Contains(row.ContentItemId), token)
            .ConfigureAwait(false))
        {
            throw Conflict("Статический экземпляр недоступен. Замените его или опубликуйте снова.");
        }
    }

    internal static async Task<IQueryable<Placement>> UsagesAsync(
        ContentDbContext database,
        long itemId,
        bool includeDrafts,
        CancellationToken token)
    {
        var roots = database.ContentRoots.AsNoTracking()
            .Where(root => root.ContentRevision.ContentItem.ContentRemoval == null)
            .Where(root => root.ContentRevisionId == root.ContentRevision.ContentItem.ContentActivations
                .OrderByDescending(entry => entry.Sequence).Select(entry => entry.ContentRevisionId).FirstOrDefault()
                || includeDrafts && root.ContentRevision.Version == root.ContentRevision.ContentItem.ContentRevisions
                    .Max(revision => revision.Version));
        var references = database.InstanceReferences.AsNoTracking().Where(row => row.TargetContentItemId == itemId);
        var placements = Placements(database, itemId);
        var lists = from root in roots
                    join placement in placements on root.ContentRevisionId equals placement.RevisionId
                    select new Placement
                    {
                        RevisionId = root.ContentRevisionId,
                        TargetId = placement.TargetId,
                        Page = placement.Page,
                        Slot = placement.Slot
                    };
        var links = LegacySlots(roots, references).Concat(lists);
        var owners = await LegacyReferences.OwnerRevisionsAsync(database, itemId, token).ConfigureAwait(false);
        if (owners.Length == 0)
        {
            return links;
        }
        var older = roots.Where(root => owners.Contains(root.ContentRevisionId)).Select(root => new Placement
        {
            RevisionId = root.ContentRevisionId,
            TargetId = itemId,
            Page = null,
            Slot = null
        });
        return links.Concat(older);
    }

    private static IQueryable<Placement> Placements(ContentDbContext database, long itemId)
    {
        const string sql = """
            WITH RECURSIVE owners(value_id, path) AS (
                SELECT data_value_id, ''::text
                FROM content.instance_reference
                WHERE target_content_item_id = {0}
                UNION ALL
                SELECT parent.object_value_id, field.code || ':' || list.position ||
                    CASE WHEN child.path = '' THEN '' ELSE '/' || child.path END
                FROM owners child
                JOIN content.object_member entry ON entry.member_value_id = child.value_id
                JOIN content.array_item list ON list.item_value_id = entry.object_value_id
                JOIN content.object_member parent ON parent.member_value_id = list.array_value_id
                JOIN content.property_definition field ON field.id = parent.property_definition_id
            )
            SELECT root.content_revision_id AS "RevisionId", {0}::bigint AS "TargetId",
                NULL::text AS "Page", owners.path AS "Slot"
            FROM owners
            JOIN content.content_root root ON root.root_value_id = owners.value_id
            WHERE owners.path <> ''
            """;
        return database.Database.SqlQueryRaw<Placement>(sql, itemId);
    }

    private static IQueryable<Placement> LegacySlots(
        IQueryable<ContentRoot> roots,
        IQueryable<InstanceReference> references)
    {
        var children = roots.SelectMany(root => root.RootValue.ObjectMemberObjectValues, (root, member) => new
        {
            root.ContentRevisionId,
            member.MemberValueId,
            member.MemberValue,
            member.PropertyDefinition.Code
        });
        var direct = from slot in children
                     join target in references on slot.MemberValueId equals target.DataValueId
                     select new Placement
                     {
                         RevisionId = slot.ContentRevisionId,
                         TargetId = target.TargetContentItemId,
                         Page = null,
                         Slot = slot.Code
                     };
        var nested = from page in children
                     from slot in page.MemberValue.ObjectMemberObjectValues
                     join target in references on slot.MemberValueId equals target.DataValueId
                     select new Placement
                     {
                         RevisionId = page.ContentRevisionId,
                         TargetId = target.TargetContentItemId,
                         Page = page.Code,
                         Slot = slot.PropertyDefinition.Code
                     };
        return direct.Concat(nested);
    }

    internal sealed record Placement
    {
        public long RevisionId { get; init; }
        public long TargetId { get; init; }
        public string? Page { get; init; }
        public string? Slot { get; init; }
    }

    private static ContentRequestException Conflict(string message) => new(ContentError.Conflict, message);
}
