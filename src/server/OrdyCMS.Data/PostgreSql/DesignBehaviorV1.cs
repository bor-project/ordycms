using Microsoft.EntityFrameworkCore.Migrations.Operations;
using OrdyCMS.Data.PostgreSql.Operations;

namespace OrdyCMS.Data.PostgreSql;

public static partial class ContentInitialBehaviorV1
{
    private static IEnumerable<MigrationOperation> DesignOperations()
    {
        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_design_edge",
            Returns = ContentFunctionType.Trigger,
            Body = """
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM content.design_node parent
                        JOIN content.design_node child ON child.id = NEW.child_id
                        WHERE parent.id = NEW.parent_id AND child.height < parent.height
                            AND NEW.position < parent.child_count
                            AND (parent.kind = 'object') = (NEW.member_name IS NOT NULL)
                    ) THEN
                        RAISE EXCEPTION 'Invalid member, depth or position for design node %.', NEW.parent_id USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                """
        };
        yield return SharedContentTrigger("design_edge", "design_edge_guard", "guard_design_edge");

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "check_design_node",
            Returns = ContentFunctionType.Trigger,
            Body = """
                BEGIN
                    IF NEW.child_count > 0 AND
                        (SELECT count(*) FROM content.design_edge WHERE parent_id = NEW.id) <> NEW.child_count THEN
                        RAISE EXCEPTION 'A design node requires all child edges in its creation transaction.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                """
        };
        yield return SharedContentTrigger("design_node", "design_node_validity", "check_design_node", true);

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_design_root",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_owner content.content_revision%ROWTYPE;
                BEGIN
                    IF TG_TABLE_NAME = 'model_design' THEN
                        PERFORM 1 FROM content.model_version WHERE id = NEW.model_version_id
                            AND created_transaction_id = pg_current_xact_id()::text::bigint
                            AND created_at = transaction_timestamp();
                    ELSE
                        SELECT * INTO v_owner FROM content.content_revision WHERE id = NEW.content_revision_id
                            AND created_transaction_id = pg_current_xact_id()::text::bigint
                            AND created_at = transaction_timestamp();
                    END IF;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'A design or layout belongs to the creation transaction of its version.' USING ERRCODE = '23514';
                    END IF;
                    IF NOT EXISTS (SELECT 1 FROM content.design_node WHERE id = NEW.root_node_id AND kind = 'object') THEN
                        RAISE EXCEPTION 'A design or layout requires an object root.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        WITH RECURSIVE tree(id) AS (
                            SELECT NEW.root_node_id
                            UNION
                            SELECT edge.child_id FROM tree JOIN content.design_edge edge ON tree.id = edge.parent_id
                        )
                        SELECT 1 FROM tree JOIN content.design_node node USING (id)
                        WHERE (node.child_count > 0 AND
                            (SELECT count(*) FROM content.design_edge WHERE parent_id = node.id) <> node.child_count)
                        OR (node.data_value_id IS NOT NULL AND NOT EXISTS (
                            SELECT 1 FROM content.data_value value
                            JOIN content.content_revision origin ON origin.id = value.content_revision_id
                            WHERE value.id = node.data_value_id AND origin.content_item_id = v_owner.content_item_id
                                AND origin.model_version_id = v_owner.model_version_id AND origin.version <= v_owner.version
                        )) OR (node.source_revision_id IS NOT NULL AND NOT EXISTS (
                            SELECT 1 FROM content.content_revision source
                            JOIN content.revision_layout layout ON layout.content_revision_id = source.id
                            WHERE source.id = node.source_revision_id AND source.content_item_id <> v_owner.content_item_id
                                AND source.model_version_id = v_owner.model_version_id AND layout.shared_type IS NOT NULL
                        ))
                    ) THEN
                        RAISE EXCEPTION 'Invalid layout value or shared area revision.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                """
        };
        yield return SharedContentTrigger("model_design", "model_design_guard", "guard_design_root");
        yield return SharedContentTrigger("revision_layout", "revision_layout_guard", "guard_design_root");
    }
}
