using Microsoft.EntityFrameworkCore.Migrations.Operations;
using OrdyCMS.Data.PostgreSql.Operations;

namespace OrdyCMS.Data.PostgreSql;

public static partial class ContentInitialBehaviorV1
{
    private static IEnumerable<MigrationOperation> InstanceOperations()
    {
        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_static_instance",
            Returns = ContentFunctionType.Trigger,
            Body = """
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM content.content_revision revision
                        WHERE revision.id = NEW.content_revision_id
                            AND revision.created_transaction_id = pg_current_xact_id()::text::bigint
                            AND revision.created_at = transaction_timestamp()
                    ) THEN
                        RAISE EXCEPTION 'A static marker belongs to the creation transaction of its revision.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                """
        };
        yield return SharedContentTrigger("static_instance", "static_instance_guard", "guard_static_instance");

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_instance_reference",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_kind text;
                    v_projection text;
                BEGIN
                    SELECT CASE WHEN edge.member_name = 'blueprint' THEN split_part(model.code, '_', 3) ELSE edge.member_name END,
                           CASE WHEN edge.member_name = 'blueprint' THEN 'child' ELSE edge.member_name END || '_' || target.model_version_id
                    INTO v_kind, v_projection
                    FROM content.content_revision target
                    JOIN content.static_instance marker ON marker.content_revision_id = target.id
                    JOIN content.type_definition root ON root.id = target.type_definition_id
                    JOIN content.model_version version ON version.id = target.model_version_id
                    JOIN content.model_definition model ON model.id = version.model_definition_id
                    JOIN content.model_design design ON design.model_version_id = version.id
                    JOIN content.design_edge edge ON edge.parent_id = design.root_node_id AND edge.member_name IN ('widget', 'page', 'blueprint')
                    JOIN content.design_node node ON node.id = edge.child_id AND node.kind = 'object'
                    WHERE root.value_kind_code = 'object'
                        AND ((edge.member_name <> 'blueprint' AND model.code = 'ordy_' || edge.member_name || '_' || root.code)
                            OR (edge.member_name = 'blueprint' AND model.code IN ('ordy_type_widget_' || root.code, 'ordy_type_page_' || root.code)))
                        AND NOT EXISTS (SELECT 1 FROM content.content_removal WHERE content_item_id = target.content_item_id)
                        AND target.id = (
                            SELECT activation.content_revision_id FROM content.content_activation activation
                            WHERE activation.content_item_id = NEW.target_content_item_id
                            ORDER BY activation.sequence DESC LIMIT 1
                        );
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Select a published static widget or page.' USING ERRCODE = '23514';
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM content.data_value value
                        JOIN content.type_definition slot ON slot.id = value.type_definition_id
                        JOIN content.content_revision revision ON revision.id = value.content_revision_id
                        JOIN content.type_definition root ON root.id = revision.type_definition_id
                        JOIN content.model_version version ON version.id = revision.model_version_id
                        JOIN content.model_definition model ON model.id = version.model_definition_id
                        JOIN content.model_design design ON design.model_version_id = version.id
                        JOIN content.design_edge edge ON edge.parent_id = design.root_node_id AND edge.member_name IN ('page', 'site', 'blueprint')
                        JOIN content.design_node node ON node.id = edge.child_id AND node.kind = 'object'
                        WHERE value.id = NEW.data_value_id
                            AND revision.created_transaction_id = pg_current_xact_id()::text::bigint
                            AND revision.created_at = transaction_timestamp()
                            AND revision.content_item_id <> NEW.target_content_item_id
                            AND ((edge.member_name <> 'blueprint' AND (v_kind = 'widget' OR edge.member_name = 'site')
                                    AND model.code = 'ordy_' || edge.member_name || '_' || root.code)
                                OR (edge.member_name = 'blueprint' AND (model.code = 'ordy_type_site_' || root.code
                                    OR (v_kind = 'widget' AND model.code IN (
                                        'ordy_type_page_' || root.code, 'ordy_type_widget_' || root.code)))))
                            AND slot.value_kind_code = 'object'
                            AND slot.code = CASE WHEN root.code = v_projection THEN v_projection || '_' ELSE v_projection END
                    ) THEN
                        RAISE EXCEPTION 'Select a matching static instance for a new widget, page or site slot.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                """
        };
        yield return SharedContentTrigger("instance_reference", "instance_reference_guard", "guard_instance_reference");
    }
}
