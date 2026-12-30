using Microsoft.EntityFrameworkCore.Migrations.Operations;
using OrdyCMS.Data.PostgreSql.Operations;

namespace OrdyCMS.Data.PostgreSql;

public static partial class ContentInitialBehaviorV1
{
    private static IEnumerable<MigrationOperation> SharedContentOperations()
    {
        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_content_revision",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_version bigint;
                BEGIN
                    PERFORM 1 FROM content.model_version WHERE id = NEW.model_version_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The model version must be visible.' USING ERRCODE = '23503';
                    END IF;
                    PERFORM 1 FROM content.content_item WHERE id = NEW.content_item_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The content item must be visible.' USING ERRCODE = '23503';
                    END IF;
                    PERFORM pg_advisory_xact_lock(-NEW.content_item_id);
                    SELECT coalesce(max(version), 0) + 1 INTO v_version
                    FROM content.content_revision WHERE content_item_id = NEW.content_item_id;
                    NEW.version := v_version;
                    NEW.created_at := transaction_timestamp();
                    NEW.created_transaction_id := pg_current_xact_id()::text::bigint;
                    RETURN NEW;
                END;
                """
        };
        yield return SharedContentTrigger("content_revision", "content_revision_guard", "guard_content_revision");

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_content_graph",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_new_revision bigint;
                    v_new_owner bigint;
                    v_target bigint;
                    v_target_revision bigint;
                    v_owner_revision content.content_revision%ROWTYPE;
                    v_source_revision content.content_revision%ROWTYPE;
                BEGIN
                    IF TG_TABLE_NAME = 'content_root' THEN
                        v_new_revision := NEW.content_revision_id;
                        v_target := NEW.root_value_id;
                    ELSIF TG_TABLE_NAME = 'data_value' THEN
                        v_new_revision := NEW.content_revision_id;
                    ELSE
                        IF TG_TABLE_NAME = 'object_member' THEN
                            v_new_owner := NEW.object_value_id;
                            v_target := NEW.member_value_id;
                        ELSE
                            v_new_owner := NEW.array_value_id;
                            v_target := NEW.item_value_id;
                        END IF;
                        SELECT content_revision_id INTO v_new_revision FROM content.data_value WHERE id = v_new_owner;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'The value owner must be visible.' USING ERRCODE = '23503';
                        END IF;
                    END IF;
                    SELECT * INTO v_owner_revision FROM content.content_revision WHERE id = v_new_revision;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The content revision must be visible before writing its graph.' USING ERRCODE = '23503';
                    END IF;
                    IF v_owner_revision.created_transaction_id <> pg_current_xact_id()::text::bigint OR
                        v_owner_revision.created_at <> transaction_timestamp() THEN
                        RAISE EXCEPTION 'Values can be appended only in their revision creation transaction.' USING ERRCODE = '23514';
                    END IF;
                    IF v_target IS NOT NULL THEN
                        SELECT content_revision_id INTO v_target_revision FROM content.data_value WHERE id = v_target;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'The referenced value must be visible.' USING ERRCODE = '23503';
                        END IF;
                        IF v_target_revision <> v_new_revision THEN
                            SELECT * INTO v_source_revision FROM content.content_revision WHERE id = v_target_revision;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'The referenced value revision must be visible.' USING ERRCODE = '23503';
                            END IF;
                            IF v_source_revision.content_item_id <> v_owner_revision.content_item_id OR
                                v_source_revision.version >= v_owner_revision.version THEN
                                RAISE EXCEPTION 'Shared values require an earlier revision of the same content item.' USING ERRCODE = '23514';
                            END IF;
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                """
        };
        foreach (var table in new[] { "content_root", "data_value", "object_member", "array_item" })
        {
            yield return SharedContentTrigger(table, table + "_guard", "guard_content_graph");
        }

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "assert_content_revision",
            Arguments = [new ContentFunctionArgument("p_revision_id", ContentFunctionType.Bigint)],
            Returns = ContentFunctionType.Void,
            Body = """
                DECLARE
                    v_revision content.content_revision%ROWTYPE;
                    v_root bigint;
                    v_constraint record;
                    v_mutable_values bigint[];
                BEGIN
                    SELECT * INTO v_revision FROM content.content_revision WHERE id = p_revision_id;
                    IF NOT FOUND THEN RETURN; END IF;
                    IF v_revision.created_transaction_id <> pg_current_xact_id()::text::bigint OR
                        v_revision.created_at <> transaction_timestamp() THEN
                        RETURN;
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM content.model_type
                        WHERE model_version_id = v_revision.model_version_id AND type_definition_id = v_revision.type_definition_id
                    ) THEN
                        RAISE EXCEPTION 'The root type must belong to the selected model version.' USING ERRCODE = '23514';
                    END IF;
                    SELECT root_value_id INTO v_root FROM content.content_root WHERE content_revision_id = p_revision_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Content revisions require exactly one root.' USING ERRCODE = '23514';
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM content.data_value value
                        JOIN content.content_revision origin ON origin.id = value.content_revision_id
                        WHERE value.id = v_root AND value.type_definition_id = v_revision.type_definition_id AND (
                            origin.id = p_revision_id OR
                            (origin.content_item_id = v_revision.content_item_id AND origin.version < v_revision.version)
                        )
                    ) THEN
                        RAISE EXCEPTION 'The root requires its exact type and a compatible immutable value.' USING ERRCODE = '23514';
                    END IF;
                    WITH RECURSIVE layout_nodes(id) AS (
                        SELECT root_node_id FROM content.revision_layout WHERE content_revision_id = p_revision_id
                        UNION
                        SELECT edge.child_id FROM layout_nodes JOIN content.design_edge edge ON edge.parent_id = layout_nodes.id
                    ), roots(id) AS (
                        SELECT v_root
                        UNION
                        SELECT node.data_value_id FROM layout_nodes JOIN content.design_node node USING (id)
                        WHERE node.data_value_id IS NOT NULL
                    ), reachable(id) AS (
                        SELECT value.id FROM roots JOIN content.data_value value ON value.id = roots.id
                        JOIN content.content_revision origin ON origin.id = value.content_revision_id
                        WHERE origin.created_transaction_id = pg_current_xact_id()::text::bigint
                            AND origin.created_at = transaction_timestamp()
                        UNION
                        SELECT child.id FROM reachable
                        JOIN LATERAL (
                            SELECT member_value_id AS child_id FROM content.object_member WHERE object_value_id = reachable.id
                            UNION ALL
                            SELECT item_value_id FROM content.array_item WHERE array_value_id = reachable.id
                        ) edge ON true
                        JOIN content.data_value child ON child.id = edge.child_id
                        JOIN content.content_revision origin ON origin.id = child.content_revision_id
                        WHERE origin.created_transaction_id = pg_current_xact_id()::text::bigint
                            AND origin.created_at = transaction_timestamp()
                    ) SELECT coalesce(array_agg(id), ARRAY[]::bigint[]) INTO v_mutable_values FROM reachable;
                    IF EXISTS (
                        SELECT 1 FROM content.data_value value
                        JOIN content.type_definition type ON type.id = value.type_definition_id
                        JOIN content.value_kind kind ON kind.code = type.value_kind_code
                        LEFT JOIN content.literal_value literal ON literal.id = value.literal_value_id
                        WHERE value.id = ANY(v_mutable_values) AND (
                            NOT EXISTS (
                                SELECT 1 FROM content.model_type membership
                                WHERE membership.model_version_id = v_revision.model_version_id AND membership.type_definition_id = type.id
                            ) OR
                            (kind.is_scalar AND (literal.id IS NULL OR literal.value_kind_code <> type.value_kind_code)) OR
                            (NOT kind.is_scalar AND literal.id IS NOT NULL)
                        )
                    ) THEN
                        RAISE EXCEPTION 'Mutable values require selected model types and matching scalar payloads.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.object_member member
                        JOIN content.data_value owner ON owner.id = member.object_value_id
                        JOIN content.type_definition owner_type ON owner_type.id = owner.type_definition_id
                        JOIN content.property_definition property ON property.id = member.property_definition_id
                        JOIN content.data_value child ON child.id = member.member_value_id
                        JOIN content.content_revision origin ON origin.id = child.content_revision_id
                        WHERE owner.id = ANY(v_mutable_values) AND (
                            EXISTS (SELECT 1 FROM content.instance_reference ref WHERE ref.data_value_id = owner.id) OR
                            owner_type.value_kind_code <> 'object' OR property.owner_type_id <> owner.type_definition_id OR
                            child.type_definition_id <> property.value_type_id OR
                            NOT EXISTS (
                                SELECT 1 FROM content.model_type membership
                                WHERE membership.model_version_id = v_revision.model_version_id AND membership.type_definition_id = child.type_definition_id
                            ) OR NOT (
                                origin.id = owner.content_revision_id OR
                                (origin.content_item_id = v_revision.content_item_id AND origin.version < (
                                    SELECT version FROM content.content_revision WHERE id = owner.content_revision_id
                                ))
                            )
                        )
                    ) OR EXISTS (
                        SELECT 1 FROM content.array_item item
                        JOIN content.data_value owner ON owner.id = item.array_value_id
                        JOIN content.type_definition owner_type ON owner_type.id = owner.type_definition_id
                        LEFT JOIN content.array_definition definition ON definition.type_definition_id = owner_type.id
                        JOIN content.data_value child ON child.id = item.item_value_id
                        JOIN content.content_revision origin ON origin.id = child.content_revision_id
                        WHERE owner.id = ANY(v_mutable_values) AND (
                            owner_type.value_kind_code <> 'array' OR definition.type_definition_id IS NULL OR
                            child.type_definition_id <> definition.item_type_id OR
                            NOT EXISTS (
                                SELECT 1 FROM content.model_type membership
                                WHERE membership.model_version_id = v_revision.model_version_id AND membership.type_definition_id = child.type_definition_id
                            ) OR NOT (
                                origin.id = owner.content_revision_id OR
                                (origin.content_item_id = v_revision.content_item_id AND origin.version < (
                                    SELECT version FROM content.content_revision WHERE id = owner.content_revision_id
                                ))
                            )
                        )
                    ) THEN
                        RAISE EXCEPTION 'Object and array edges require exact schema types and compatible value origins.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.data_value value
                        JOIN content.property_definition property ON property.owner_type_id = value.type_definition_id AND property.is_required
                        WHERE value.id = ANY(v_mutable_values)
                            AND NOT EXISTS (SELECT 1 FROM content.instance_reference ref WHERE ref.data_value_id = value.id)
                            AND NOT EXISTS (
                                SELECT 1 FROM content.object_member member
                                WHERE member.object_value_id = value.id AND member.property_definition_id = property.id
                            )
                    ) THEN
                        RAISE EXCEPTION 'Required object properties must have values.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.array_item item JOIN content.data_value value ON value.id = item.array_value_id
                        WHERE value.id = ANY(v_mutable_values) GROUP BY item.array_value_id
                        HAVING min(item.position) <> 0 OR max(item.position)::bigint <> count(*) - 1
                    ) THEN
                        RAISE EXCEPTION 'Array positions must be contiguous and start at zero.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.data_value value
                        JOIN content.type_enumeration enumeration ON enumeration.type_definition_id = value.type_definition_id
                        WHERE value.id = ANY(v_mutable_values) AND NOT EXISTS (
                            SELECT 1 FROM content.enumeration_item item
                            WHERE item.type_definition_id = value.type_definition_id AND content.literal_equals(item.literal_value_id, value.literal_value_id)
                        )
                    ) THEN
                        RAISE EXCEPTION 'The value is not an enumeration option.' USING ERRCODE = '23514';
                    END IF;
                    FOR v_constraint IN
                        SELECT value.id AS value_id, rule.constraint_code, rule.argument_value_id
                        FROM content.data_value value JOIN content.type_constraint rule ON rule.type_definition_id = value.type_definition_id
                        WHERE value.id = ANY(v_mutable_values)
                        UNION ALL
                        SELECT member.member_value_id, rule.constraint_code, rule.argument_value_id
                        FROM content.object_member member JOIN content.data_value owner ON owner.id = member.object_value_id
                        JOIN content.property_constraint rule ON rule.property_definition_id = member.property_definition_id
                        WHERE owner.id = ANY(v_mutable_values)
                    LOOP
                        IF content.value_satisfies_constraint(v_constraint.value_id, v_constraint.constraint_code, v_constraint.argument_value_id) IS DISTINCT FROM true THEN
                            RAISE EXCEPTION 'Value % violates constraint %.', v_constraint.value_id, v_constraint.constraint_code USING ERRCODE = '23514';
                        END IF;
                    END LOOP;
                    IF EXISTS (
                        WITH RECURSIVE edges(parent_id, child_id) AS (
                            SELECT member.object_value_id, member.member_value_id FROM content.object_member member
                            JOIN content.data_value owner ON owner.id = member.object_value_id
                            JOIN content.data_value child ON child.id = member.member_value_id
                            WHERE owner.id = ANY(v_mutable_values) AND child.id = ANY(v_mutable_values)
                            UNION ALL
                            SELECT item.array_value_id, item.item_value_id FROM content.array_item item
                            JOIN content.data_value owner ON owner.id = item.array_value_id
                            JOIN content.data_value child ON child.id = item.item_value_id
                            WHERE owner.id = ANY(v_mutable_values) AND child.id = ANY(v_mutable_values)
                        ), reach(start_id, node_id) AS (
                            SELECT parent_id, child_id FROM edges
                            UNION
                            SELECT reach.start_id, edges.child_id FROM reach JOIN edges ON edges.parent_id = reach.node_id
                        ) SELECT 1 FROM reach WHERE start_id = node_id
                    ) THEN
                        RAISE EXCEPTION 'Content containment cycles are not allowed.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.data_value value WHERE value.content_revision_id = p_revision_id
                            AND NOT (value.id = ANY(v_mutable_values))
                    ) THEN
                        RAISE EXCEPTION 'All newly created values must be reachable from their root.' USING ERRCODE = '23514';
                    END IF;
                END;
                """
        };

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "check_content_revision",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_revision bigint;
                    v_item bigint;
                    v_candidate bigint;
                BEGIN
                    IF TG_TABLE_NAME = 'content_revision' THEN
                        v_revision := NEW.id;
                    ELSIF TG_TABLE_NAME IN ('data_value', 'content_root', 'revision_layout') THEN
                        v_revision := NEW.content_revision_id;
                    ELSIF TG_TABLE_NAME = 'instance_reference' THEN
                        SELECT content_revision_id INTO v_revision FROM content.data_value WHERE id = NEW.data_value_id;
                    ELSIF TG_TABLE_NAME = 'object_member' THEN
                        SELECT content_revision_id INTO v_revision FROM content.data_value WHERE id = NEW.object_value_id;
                    ELSE
                        SELECT content_revision_id INTO v_revision FROM content.data_value WHERE id = NEW.array_value_id;
                    END IF;
                    SELECT content_item_id INTO v_item FROM content.content_revision WHERE id = v_revision;
                    IF NOT FOUND THEN RETURN NULL; END IF;
                    FOR v_candidate IN SELECT id FROM content.content_revision
                        WHERE content_item_id = v_item AND created_transaction_id = pg_current_xact_id()::text::bigint
                            AND created_at = transaction_timestamp() ORDER BY version LOOP
                        PERFORM content.assert_content_revision(v_candidate);
                    END LOOP;
                    RETURN NULL;
                END;
                """
        };
        foreach (var table in new[] { "content_revision", "content_root", "revision_layout", "data_value", "object_member", "array_item", "instance_reference" })
        {
            yield return SharedContentTrigger(table, table + "_validity", "check_content_revision", true);
        }

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_content_activation",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_owner bigint;
                    v_sequence bigint;
                BEGIN
                    PERFORM 1 FROM content.content_item WHERE id = NEW.content_item_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The content item must be visible.' USING ERRCODE = '23503';
                    END IF;
                    IF NEW.content_revision_id IS NOT NULL THEN
                        SELECT content_item_id INTO v_owner FROM content.content_revision WHERE id = NEW.content_revision_id;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'The selected content revision must be visible.' USING ERRCODE = '23503';
                        END IF;
                        IF v_owner <> NEW.content_item_id THEN
                            RAISE EXCEPTION 'The selected content revision must belong to this item.' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    PERFORM pg_advisory_xact_lock(-NEW.content_item_id);
                    SELECT coalesce(max(sequence), 0) + 1 INTO v_sequence
                    FROM content.content_activation WHERE content_item_id = NEW.content_item_id;
                    NEW.sequence := v_sequence;
                    NEW.created_at := clock_timestamp();
                    RETURN NEW;
                END;
                """
        };
        yield return SharedContentTrigger("content_activation", "content_activation_guard", "guard_content_activation");

        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "check_content_activation",
            Returns = ContentFunctionType.Trigger,
            Body = """
                BEGIN
                    IF NEW.content_revision_id IS NOT NULL THEN
                        PERFORM content.assert_content_revision(NEW.content_revision_id);
                    END IF;
                    RETURN NULL;
                END;
                """
        };
        yield return SharedContentTrigger("content_activation", "content_activation_validity", "check_content_activation", true);
    }

    private static CreateContentTriggerOperation SharedContentTrigger(string table, string name, string function, bool deferred = false)
    {
        return new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = table,
            Name = name,
            Timing = deferred ? ContentTriggerTiming.After : ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = function,
            Constraint = deferred,
            Deferrable = deferred,
            InitiallyDeferred = deferred
        };
    }
}
