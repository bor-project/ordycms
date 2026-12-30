using Microsoft.EntityFrameworkCore;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class RevisionGraph
{
    internal const string Descendants = """
                UNION
                SELECT child.kind, child.id
                FROM reachable parent
                CROSS JOIN LATERAL (
                    SELECT 'value', root_value_id FROM content.content_root
                    WHERE parent.kind = 'revision' AND content_revision_id = parent.id
                    UNION ALL
                    SELECT 'layout', root_node_id FROM content.revision_layout
                    WHERE parent.kind = 'revision' AND content_revision_id = parent.id
                    UNION ALL
                    SELECT 'layout', child_id FROM content.design_edge
                    WHERE parent.kind = 'layout' AND parent_id = parent.id
                    UNION ALL
                    SELECT 'value', data_value_id FROM content.design_node
                    WHERE parent.kind = 'layout' AND id = parent.id AND data_value_id IS NOT NULL
                    UNION ALL
                    SELECT 'revision', source_revision_id FROM content.design_node
                    WHERE parent.kind = 'layout' AND id = parent.id AND source_revision_id IS NOT NULL AND {1}
                    UNION ALL
                    SELECT 'value', member_value_id FROM content.object_member
                    WHERE parent.kind = 'value' AND object_value_id = parent.id
                    UNION ALL
                    SELECT 'value', item_value_id FROM content.array_item
                    WHERE parent.kind = 'value' AND array_value_id = parent.id
                ) child(kind, id)
            )
            """;

    internal static IQueryable<long> Values(ContentDbContext database, long revisionId)
    {
        const string sql = """
            SELECT nodes.id AS "Value" FROM (
                WITH RECURSIVE reachable(kind, id) AS (
                    SELECT 'revision'::text, {0}::bigint
            """ + "\n" + Descendants + "\n" + """
                SELECT id FROM reachable WHERE kind = 'value'
            ) nodes
            """;
        return database.Database.SqlQueryRaw<long>(sql, revisionId, false);
    }
}
