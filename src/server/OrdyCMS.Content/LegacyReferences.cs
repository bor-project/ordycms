using Microsoft.EntityFrameworkCore;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class LegacyReferences
{
    private const string ListLinks = """
        WITH RECURSIVE list_links(array_id, target_id) AS NOT MATERIALIZED (
            SELECT entry.array_value_id, target.id
            FROM content.property_definition field
            JOIN content.property_definition tag ON tag.owner_type_id = field.owner_type_id
                AND tag.code = 'type' AND tag.is_required
            JOIN content.type_enumeration options ON options.type_definition_id = tag.value_type_id
            JOIN content.object_member member ON member.property_definition_id = field.id
            JOIN content.array_item entry ON entry.item_value_id = member.object_value_id
            JOIN content.data_value source ON source.id = member.member_value_id
            JOIN content.literal_text payload ON payload.literal_value_id = source.literal_value_id
            JOIN content.content_item target ON target.public_id = CASE
                WHEN pg_input_is_valid(btrim(payload.value), 'uuid') THEN btrim(payload.value)::uuid
            END
            WHERE field.code = 'static_id' AND NOT field.is_required
        ),
        """;

    internal static Task<long[]> OwnerRevisionsAsync(
        ContentDbContext database,
        long targetContentItemId,
        CancellationToken token)
    {
        const string sql = ListLinks + """
            ancestors(kind, id) AS (
                SELECT 'value', array_id FROM list_links WHERE target_id = {0}
                UNION
                SELECT 'layout', node.id
                FROM content.content_revision source
                JOIN content.design_node node ON node.source_revision_id = source.id
                WHERE source.content_item_id = {0}
                UNION
                SELECT parent.kind, parent.id
                FROM ancestors child
                CROSS JOIN LATERAL (
                    SELECT 'value', object_value_id FROM content.object_member
                    WHERE child.kind = 'value' AND member_value_id = child.id
                    UNION ALL
                    SELECT 'value', array_value_id FROM content.array_item
                    WHERE child.kind = 'value' AND item_value_id = child.id
                    UNION ALL
                    SELECT 'revision', content_revision_id FROM content.content_root
                    WHERE child.kind = 'value' AND root_value_id = child.id
                    UNION ALL
                    SELECT 'layout', id FROM content.design_node
                    WHERE child.kind = 'value' AND data_value_id = child.id
                    UNION ALL
                    SELECT 'layout', parent_id FROM content.design_edge
                    WHERE child.kind = 'layout' AND child_id = child.id
                    UNION ALL
                    SELECT 'revision', content_revision_id FROM content.revision_layout
                    WHERE child.kind = 'layout' AND root_node_id = child.id
                    UNION ALL
                    SELECT 'layout', id FROM content.design_node
                    WHERE child.kind = 'revision' AND source_revision_id = child.id
                ) parent(kind, id)
            )
            SELECT id AS "Value" FROM ancestors WHERE kind = 'revision'
            """;
        var query = database.Database.SqlQueryRaw<long>(sql, targetContentItemId);
        return query.ToArrayAsync(token);
    }

    internal static Task<long[]> TargetsAsync(
        ContentDbContext database,
        long revisionId,
        CancellationToken token)
    {
        const string sql = ListLinks + """
            reachable(kind, id) AS (
                SELECT 'revision'::text, revision.id
                FROM content.content_revision revision
                WHERE revision.id = {0} AND (
                    EXISTS (SELECT 1 FROM content.revision_layout WHERE content_revision_id = revision.id)
                    OR EXISTS (
                        SELECT 1 FROM content.model_type binding
                        JOIN content.property_definition field ON field.owner_type_id = binding.type_definition_id
                        WHERE binding.model_version_id = revision.model_version_id AND field.code = 'static_id'
                    )
                )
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
                    WHERE parent.kind = 'layout' AND id = parent.id AND source_revision_id IS NOT NULL
                    UNION ALL
                    SELECT 'value', member_value_id FROM content.object_member
                    WHERE parent.kind = 'value' AND object_value_id = parent.id
                    UNION ALL
                    SELECT 'value', item_value_id FROM content.array_item
                    WHERE parent.kind = 'value' AND array_value_id = parent.id
                ) child(kind, id)
            )
            SELECT source.content_item_id AS "Value"
            FROM reachable node
            JOIN content.content_revision source ON node.kind = 'revision' AND node.id = source.id
            WHERE node.id <> {0}
            UNION
            SELECT link.target_id FROM reachable node
            JOIN list_links link ON node.kind = 'value' AND link.array_id = node.id
            """;
        var query = database.Database.SqlQueryRaw<long>(sql, revisionId);
        return query.ToArrayAsync(token);
    }
}
