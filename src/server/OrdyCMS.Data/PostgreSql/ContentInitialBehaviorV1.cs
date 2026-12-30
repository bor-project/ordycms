using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using OrdyCMS.Data.PostgreSql.Operations;

namespace OrdyCMS.Data.PostgreSql;

public static partial class ContentInitialBehaviorV1
{
    public static void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var operation in GetOperations())
        {
            migrationBuilder.Operations.Add(operation);
        }
    }

    public static void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var operation in GetOperations().Reverse())
        {
            var reverse = Reverse(operation);
            migrationBuilder.Operations.Add(reverse);
        }
    }

    private static IEnumerable<MigrationOperation> GetOperations()
    {
        var definitions = CreateOperations();
        var shared = SharedContentOperations();
        var designs = DesignOperations();
        var instances = InstanceOperations();
        var guards = AppendOnlyOperations();
        return definitions.Concat(shared).Concat(designs).Concat(instances).Concat(guards);
    }

    private static IEnumerable<MigrationOperation> AppendOnlyOperations()
    {
        yield return new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "reject_mutation",
            Returns = ContentFunctionType.Trigger,
            Body = """
                BEGIN
                    RAISE EXCEPTION 'Content model tables accept INSERT only.' USING ERRCODE = '23514';
                END;
                """
        };
        var tables = new[]
        {
            "value_kind", "model_definition", "model_version", "model_type", "model_activation",
            "type_definition", "property_definition", "array_definition", "constraint_definition",
            "constraint_applicability", "literal_value", "literal_text", "literal_integer",
            "literal_decimal", "literal_boolean", "literal_timestamp", "literal_uuid", "literal_binary",
            "type_constraint", "property_constraint", "type_enumeration", "enumeration_item",
            "content_item", "content_revision", "content_activation", "data_value", "content_root",
            "object_member", "array_item", "design_node", "design_edge", "model_design", "revision_layout",
            "static_instance", "instance_reference", "content_removal"
        };
        foreach (var table in tables)
        {
            yield return new CreateContentTriggerOperation
            {
                Schema = "content",
                Table = table,
                Name = table + "_append_only",
                Events = [ContentTriggerEvent.Update, ContentTriggerEvent.Delete, ContentTriggerEvent.Truncate],
                RowLevel = false,
                FunctionSchema = "content",
                FunctionName = "reject_mutation"
            };
        }
    }

    private static MigrationOperation Reverse(MigrationOperation operation) => operation switch
    {
        CreateContentFunctionOperation function => new DropContentFunctionOperation
        {
            Schema = function.Schema,
            Name = function.Name,
            ArgumentTypes = function.Arguments.Select(argument => argument.Type).ToArray()
        },
        CreateContentTriggerOperation trigger => new DropContentTriggerOperation
        {
            Schema = trigger.Schema,
            Table = trigger.Table,
            Name = trigger.Name
        },
        AlterContentForeignKeyDeferrabilityOperation foreignKey => new AlterContentForeignKeyDeferrabilityOperation
        {
            Schema = foreignKey.Schema,
            Table = foreignKey.Table,
            Name = foreignKey.Name,
            Deferrable = false,
            InitiallyDeferred = false
        },
        _ => throw new InvalidOperationException("Unsupported initial content operation.")
    };

    private static MigrationOperation[] CreateOperations() =>
    [
        new AlterContentForeignKeyDeferrabilityOperation
        {
            Schema = "content",
            Table = "content_root",
            Name = "content_root_root_value_id_fkey",
            Deferrable = true,
            InitiallyDeferred = true
        },
        new AlterContentForeignKeyDeferrabilityOperation
        {
            Schema = "content",
            Table = "object_member",
            Name = "object_member_member_value_id_fkey",
            Deferrable = true,
            InitiallyDeferred = true
        },
        new AlterContentForeignKeyDeferrabilityOperation
        {
            Schema = "content",
            Table = "array_item",
            Name = "array_item_item_value_id_fkey",
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "reject_catalog_change",
            Returns = ContentFunctionType.Trigger,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                BEGIN
                    RAISE EXCEPTION 'Built-in value and constraint catalogs are immutable.' USING ERRCODE = '23514';
                END;
                """
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "value_kind",
            Name = "value_kind_immutable",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "reject_catalog_change"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "constraint_definition",
            Name = "constraint_definition_immutable",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "reject_catalog_change"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "constraint_applicability",
            Name = "constraint_applicability_immutable",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "reject_catalog_change"
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_model_version",
            Returns = ContentFunctionType.Trigger,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                BEGIN
                    PERFORM 1 FROM content.model_definition WHERE id = NEW.model_definition_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The model definition must be visible.' USING ERRCODE = '23503';
                    END IF;
                    PERFORM pg_advisory_xact_lock(NEW.model_definition_id);
                    SELECT coalesce(max(version), 0) + 1 INTO NEW.version
                    FROM content.model_version WHERE model_definition_id = NEW.model_definition_id;
                    NEW.created_at := transaction_timestamp();
                    NEW.created_transaction_id := pg_current_xact_id()::text::bigint;
                    RETURN NEW;
                END;
                """
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "model_version",
            Name = "model_version_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_model_version"
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "lock_model_for_edit",
            Arguments = [new ContentFunctionArgument("p_model_id", ContentFunctionType.Bigint)],
            Returns = ContentFunctionType.Void,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_transaction bigint;
                    v_created_at timestamptz;
                BEGIN
                    SELECT created_transaction_id, created_at INTO v_transaction, v_created_at
                    FROM content.model_version WHERE id = p_model_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The model version must be visible before inserting definitions.' USING ERRCODE = '23503';
                    END IF;
                    IF v_transaction <> pg_current_xact_id()::text::bigint OR v_created_at <> transaction_timestamp() THEN
                        RAISE EXCEPTION 'A model version is assembled only in its creating transaction.' USING ERRCODE = '23514';
                    END IF;
                END;
                """
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_metadata",
            Returns = ContentFunctionType.Trigger,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_model bigint;
                    v_type bigint;
                BEGIN
                    IF TG_TABLE_NAME IN ('type_definition', 'model_type') THEN
                        v_model := NEW.model_version_id;
                    ELSIF TG_TABLE_NAME = 'property_definition' THEN
                        v_type := NEW.owner_type_id;
                    ELSIF TG_TABLE_NAME = 'property_constraint' THEN
                        SELECT owner_type_id INTO v_type FROM content.property_definition WHERE id = NEW.property_definition_id;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'The property owner must be visible.' USING ERRCODE = '23503';
                        END IF;
                    ELSE
                        v_type := NEW.type_definition_id;
                    END IF;
                    IF v_type IS NOT NULL THEN
                        SELECT model_version_id INTO v_model FROM content.type_definition WHERE id = v_type;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'The definition owner must be visible.' USING ERRCODE = '23503';
                        END IF;
                    END IF;
                    PERFORM content.lock_model_for_edit(v_model);
                    RETURN NEW;
                END;
                """
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "type_definition",
            Name = "type_definition_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "property_definition",
            Name = "property_definition_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "array_definition",
            Name = "array_definition_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "type_constraint",
            Name = "type_constraint_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "property_constraint",
            Name = "property_constraint_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "type_enumeration",
            Name = "type_enumeration_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "enumeration_item",
            Name = "enumeration_item_guard",
            Timing = ContentTriggerTiming.Before,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "assert_literal",
            Arguments = [new ContentFunctionArgument("p_literal_id", ContentFunctionType.Bigint)],
            Returns = ContentFunctionType.Void,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_kind varchar(32);
                    v_payload_kind text;
                    v_count bigint;
                BEGIN
                    SELECT value_kind_code INTO v_kind FROM content.literal_value WHERE id = p_literal_id;
                    IF NOT FOUND THEN RETURN; END IF;
                    SELECT count(*), min(kind) INTO v_count, v_payload_kind FROM (
                        SELECT 'text' AS kind FROM content.literal_text WHERE literal_value_id = p_literal_id
                        UNION ALL SELECT 'integer' FROM content.literal_integer WHERE literal_value_id = p_literal_id
                        UNION ALL SELECT 'decimal' FROM content.literal_decimal WHERE literal_value_id = p_literal_id
                        UNION ALL SELECT 'boolean' FROM content.literal_boolean WHERE literal_value_id = p_literal_id
                        UNION ALL SELECT 'timestamp' FROM content.literal_timestamp WHERE literal_value_id = p_literal_id
                        UNION ALL SELECT 'uuid' FROM content.literal_uuid WHERE literal_value_id = p_literal_id
                        UNION ALL SELECT 'binary' FROM content.literal_binary WHERE literal_value_id = p_literal_id
                    ) AS payloads;
                    IF v_count <> 1 OR v_payload_kind <> v_kind THEN
                        RAISE EXCEPTION 'Literal % requires exactly one matching % payload.', p_literal_id, v_kind USING ERRCODE = '23514';
                    END IF;
                END;
                """
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "check_literal",
            Returns = ContentFunctionType.Trigger,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_literal_id bigint;
                BEGIN
                    IF TG_TABLE_NAME = 'literal_value' THEN
                        IF TG_OP = 'DELETE' THEN v_literal_id := OLD.id; ELSE v_literal_id := NEW.id; END IF;
                    ELSE
                        IF TG_OP = 'DELETE' THEN v_literal_id := OLD.literal_value_id; ELSE v_literal_id := NEW.literal_value_id; END IF;
                    END IF;
                    PERFORM content.assert_literal(v_literal_id);
                    RETURN NULL;
                END;
                """
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_value",
            Name = "literal_value_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_text",
            Name = "literal_text_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_integer",
            Name = "literal_integer_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_decimal",
            Name = "literal_decimal_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_boolean",
            Name = "literal_boolean_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_timestamp",
            Name = "literal_timestamp_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_uuid",
            Name = "literal_uuid_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "literal_binary",
            Name = "literal_binary_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_literal",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "literal_equals",
            Arguments = [new ContentFunctionArgument("p_left", ContentFunctionType.Bigint), new ContentFunctionArgument("p_right", ContentFunctionType.Bigint)],
            Returns = ContentFunctionType.Boolean,
            Language = ContentFunctionLanguage.Sql,
            Stable = true,
            Body = """
                    SELECT l.value_kind_code = r.value_kind_code AND CASE l.value_kind_code
                        WHEN 'text' THEN (SELECT a.value = b.value FROM content.literal_text a, content.literal_text b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        WHEN 'integer' THEN (SELECT a.value = b.value FROM content.literal_integer a, content.literal_integer b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        WHEN 'decimal' THEN (SELECT a.value = b.value FROM content.literal_decimal a, content.literal_decimal b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        WHEN 'boolean' THEN (SELECT a.value = b.value FROM content.literal_boolean a, content.literal_boolean b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        WHEN 'timestamp' THEN (SELECT a.value = b.value FROM content.literal_timestamp a, content.literal_timestamp b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        WHEN 'uuid' THEN (SELECT a.value = b.value FROM content.literal_uuid a, content.literal_uuid b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        WHEN 'binary' THEN (SELECT a.value = b.value FROM content.literal_binary a, content.literal_binary b WHERE a.literal_value_id = p_left AND b.literal_value_id = p_right)
                        ELSE false
                    END FROM content.literal_value l, content.literal_value r WHERE l.id = p_left AND r.id = p_right;
                """
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "assert_constraint_configuration",
            Arguments = [new ContentFunctionArgument("p_code", ContentFunctionType.Text), new ContentFunctionArgument("p_argument", ContentFunctionType.Bigint), new ContentFunctionArgument("p_kind", ContentFunctionType.Text)],
            Returns = ContentFunctionType.Void,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_argument_kind text;
                    v_expected_kind text;
                    v_integer bigint;
                    v_decimal numeric;
                    v_pattern text;
                BEGIN
                    SELECT argument_kind_code INTO v_expected_kind FROM content.constraint_definition WHERE code = p_code;
                    SELECT value_kind_code INTO v_argument_kind FROM content.literal_value WHERE id = p_argument;
                    IF v_argument_kind IS DISTINCT FROM v_expected_kind OR NOT EXISTS (
                        SELECT 1 FROM content.constraint_applicability WHERE constraint_code = p_code AND value_kind_code = p_kind
                    ) THEN
                        RAISE EXCEPTION 'Constraint % is incompatible with its argument or target kind %.', p_code, p_kind USING ERRCODE = '23514';
                    END IF;
                    PERFORM content.assert_literal(p_argument);
                    IF p_code IN ('min_length', 'max_length', 'min_items', 'max_items') THEN
                        SELECT value INTO v_integer FROM content.literal_integer WHERE literal_value_id = p_argument;
                        IF v_integer < 0 THEN
                            RAISE EXCEPTION 'Constraint % requires a nonnegative argument.', p_code USING ERRCODE = '23514';
                        END IF;
                    ELSIF p_code = 'multiple_of' THEN
                        SELECT value INTO v_decimal FROM content.literal_decimal WHERE literal_value_id = p_argument;
                        IF v_decimal <= 0 THEN
                            RAISE EXCEPTION 'multiple_of requires a positive argument.' USING ERRCODE = '23514';
                        END IF;
                    ELSIF p_code = 'pattern' THEN
                        SELECT value INTO v_pattern FROM content.literal_text WHERE literal_value_id = p_argument;
                        BEGIN
                            PERFORM '' ~ v_pattern;
                        EXCEPTION WHEN invalid_regular_expression THEN
                            RAISE EXCEPTION 'pattern requires a valid PostgreSQL regular expression.' USING ERRCODE = '23514';
                        END;
                    END IF;
                END;
                """
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "assert_model",
            Arguments = [new ContentFunctionArgument("p_model_id", ContentFunctionType.Bigint)],
            Returns = ContentFunctionType.Void,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_constraint record;
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM content.type_definition t
                        LEFT JOIN content.array_definition a ON a.type_definition_id = t.id
                        WHERE t.model_version_id = p_model_id AND ((t.value_kind_code = 'array') <> (a.type_definition_id IS NOT NULL))
                    ) THEN
                        RAISE EXCEPTION 'Array types require exactly one array definition.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.type_definition t
                        WHERE t.model_version_id = p_model_id AND NOT EXISTS (
                            SELECT 1 FROM content.model_type b WHERE b.model_version_id = p_model_id AND b.type_definition_id = t.id
                        )
                    ) OR EXISTS (
                        SELECT 1 FROM content.model_type b
                        JOIN content.type_definition t ON t.id = b.type_definition_id
                        JOIN content.model_version origin ON origin.id = t.model_version_id
                        JOIN content.model_version selected ON selected.id = b.model_version_id
                        WHERE b.model_version_id = p_model_id AND (
                            origin.model_definition_id <> selected.model_definition_id OR
                            (origin.id <> selected.id AND origin.version >= selected.version)
                        )
                    ) OR EXISTS (
                        SELECT t.code FROM content.model_type b
                        JOIN content.type_definition t ON t.id = b.type_definition_id
                        WHERE b.model_version_id = p_model_id GROUP BY t.code HAVING count(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Model bindings require distinct types from this model lineage and earlier shared versions.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM content.model_type b
                        JOIN content.type_definition owner ON owner.id = b.type_definition_id
                        JOIN content.property_definition p ON p.owner_type_id = owner.id
                        WHERE b.model_version_id = p_model_id AND (owner.value_kind_code <> 'object' OR NOT EXISTS (
                            SELECT 1 FROM content.model_type target
                            WHERE target.model_version_id = p_model_id AND target.type_definition_id = p.value_type_id
                        ))
                    ) OR EXISTS (
                        SELECT 1 FROM content.model_type b
                        JOIN content.type_definition owner ON owner.id = b.type_definition_id
                        JOIN content.array_definition a ON a.type_definition_id = owner.id
                        WHERE b.model_version_id = p_model_id AND (owner.value_kind_code <> 'array' OR NOT EXISTS (
                            SELECT 1 FROM content.model_type target
                            WHERE target.model_version_id = p_model_id AND target.type_definition_id = a.item_type_id
                        ))
                    ) THEN
                        RAISE EXCEPTION 'Composite types require all exact dependency versions in their model bindings.' USING ERRCODE = '23514';
                    END IF;
                    FOR v_constraint IN
                        SELECT c.constraint_code, c.argument_value_id, t.value_kind_code
                        FROM content.type_constraint c JOIN content.type_definition t ON t.id = c.type_definition_id
                        WHERE t.model_version_id = p_model_id
                        UNION ALL
                        SELECT c.constraint_code, c.argument_value_id, value_type.value_kind_code
                        FROM content.property_constraint c
                        JOIN content.property_definition p ON p.id = c.property_definition_id
                        JOIN content.type_definition owner ON owner.id = p.owner_type_id
                        JOIN content.type_definition value_type ON value_type.id = p.value_type_id
                        WHERE owner.model_version_id = p_model_id
                    LOOP
                        PERFORM content.assert_constraint_configuration(v_constraint.constraint_code, v_constraint.argument_value_id, v_constraint.value_kind_code);
                    END LOOP;
                    IF EXISTS (
                        SELECT 1 FROM content.type_enumeration e
                        JOIN content.type_definition t ON t.id = e.type_definition_id
                        JOIN content.value_kind k ON k.code = t.value_kind_code
                        WHERE t.model_version_id = p_model_id AND (
                            NOT k.is_scalar OR NOT EXISTS (SELECT 1 FROM content.enumeration_item i WHERE i.type_definition_id = t.id)
                        )
                    ) OR EXISTS (
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_value l ON l.id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND l.value_kind_code <> t.value_kind_code
                    ) OR EXISTS (
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_text payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'text'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                        UNION ALL
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_integer payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'integer'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                        UNION ALL
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_decimal payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'decimal'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                        UNION ALL
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_boolean payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'boolean'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                        UNION ALL
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_timestamp payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'timestamp'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                        UNION ALL
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_uuid payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'uuid'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                        UNION ALL
                        SELECT 1 FROM content.enumeration_item i
                        JOIN content.type_definition t ON t.id = i.type_definition_id
                        JOIN content.literal_binary payload ON payload.literal_value_id = i.literal_value_id
                        WHERE t.model_version_id = p_model_id AND t.value_kind_code = 'binary'
                        GROUP BY i.type_definition_id, payload.value
                        HAVING count(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Enumerations require distinct scalar values matching their type.' USING ERRCODE = '23514';
                    END IF;
                END;
                """
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "value_satisfies_constraint",
            Arguments = [new ContentFunctionArgument("p_value_id", ContentFunctionType.Bigint), new ContentFunctionArgument("p_code", ContentFunctionType.Text), new ContentFunctionArgument("p_argument", ContentFunctionType.Bigint)],
            Returns = ContentFunctionType.Boolean,
            Language = ContentFunctionLanguage.Plpgsql,
            Stable = true,
            Body = """
                DECLARE
                    v_literal bigint;
                    v_kind text;
                    v_text text;
                    v_integer bigint;
                    v_numeric numeric;
                    v_numeric_argument numeric;
                    v_count bigint;
                BEGIN
                    SELECT d.literal_value_id, t.value_kind_code INTO v_literal, v_kind
                    FROM content.data_value d JOIN content.type_definition t ON t.id = d.type_definition_id WHERE d.id = p_value_id;
                    IF p_code IN ('min_length', 'max_length', 'pattern') THEN
                        SELECT value INTO v_text FROM content.literal_text WHERE literal_value_id = v_literal;
                        IF p_code = 'pattern' THEN
                            RETURN v_text ~ (SELECT value FROM content.literal_text WHERE literal_value_id = p_argument);
                        END IF;
                        SELECT value INTO v_integer FROM content.literal_integer WHERE literal_value_id = p_argument;
                        IF p_code = 'min_length' THEN RETURN char_length(v_text) >= v_integer; END IF;
                        RETURN char_length(v_text) <= v_integer;
                    ELSIF p_code IN ('min_items', 'max_items') THEN
                        SELECT count(*) INTO v_count FROM content.array_item WHERE array_value_id = p_value_id;
                        SELECT value INTO v_integer FROM content.literal_integer WHERE literal_value_id = p_argument;
                        IF p_code = 'min_items' THEN RETURN v_count >= v_integer; END IF;
                        RETURN v_count <= v_integer;
                    ELSIF p_code IN ('minimum', 'maximum', 'multiple_of') THEN
                        IF v_kind = 'integer' THEN
                            SELECT value::numeric INTO v_numeric FROM content.literal_integer WHERE literal_value_id = v_literal;
                        ELSE
                            SELECT value INTO v_numeric FROM content.literal_decimal WHERE literal_value_id = v_literal;
                        END IF;
                        SELECT value INTO v_numeric_argument FROM content.literal_decimal WHERE literal_value_id = p_argument;
                        IF p_code = 'minimum' THEN RETURN v_numeric >= v_numeric_argument; END IF;
                        IF p_code = 'maximum' THEN RETURN v_numeric <= v_numeric_argument; END IF;
                        RETURN mod(v_numeric, v_numeric_argument) = 0;
                    END IF;
                    RAISE EXCEPTION 'Unsupported constraint %.', p_code USING ERRCODE = '23514';
                END;
                """
        },
        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "check_model_version",
            Returns = ContentFunctionType.Trigger,
            Language = ContentFunctionLanguage.Plpgsql,
            Body = """
                DECLARE
                    v_model bigint;
                    v_revision bigint;
                BEGIN
                    FOR v_model IN
                        SELECT id FROM content.model_version
                        WHERE created_transaction_id = pg_current_xact_id()::text::bigint AND created_at = transaction_timestamp()
                        ORDER BY model_definition_id, version
                    LOOP
                        PERFORM content.assert_model(v_model);
                    END LOOP;
                    FOR v_revision IN
                        SELECT id FROM content.content_revision
                        WHERE created_transaction_id = pg_current_xact_id()::text::bigint AND created_at = transaction_timestamp()
                        ORDER BY content_item_id, version
                    LOOP
                        PERFORM content.assert_content_revision(v_revision);
                    END LOOP;
                    RETURN NULL;
                END;
                """
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "model_version",
            Name = "model_version_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "model_type",
            Name = "model_type_guard",
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_metadata"
        },

        new CreateContentFunctionOperation
        {
            Schema = "content",
            Name = "guard_model_activation",
            Returns = ContentFunctionType.Trigger,
            Body = """
                DECLARE
                    v_owner bigint;
                BEGIN
                    PERFORM 1 FROM content.model_definition WHERE id = NEW.model_definition_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'The model definition must be visible.' USING ERRCODE = '23503';
                    END IF;
                    PERFORM pg_advisory_xact_lock(NEW.model_definition_id);
                    IF NEW.model_version_id IS NOT NULL THEN
                        SELECT model_definition_id INTO v_owner FROM content.model_version WHERE id = NEW.model_version_id;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'The selected model version must be visible.' USING ERRCODE = '23503';
                        END IF;
                        IF v_owner <> NEW.model_definition_id THEN
                            RAISE EXCEPTION 'The selected version must belong to this model.' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    SELECT coalesce(max(sequence), 0) + 1 INTO NEW.sequence
                    FROM content.model_activation WHERE model_definition_id = NEW.model_definition_id;
                    NEW.created_at := clock_timestamp();
                    RETURN NEW;
                END;
                """
        },
        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "model_activation",
            Name = "model_activation_guard",
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "guard_model_activation"
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "model_type",
            Name = "model_type_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "type_definition",
            Name = "type_definition_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "property_definition",
            Name = "property_definition_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "array_definition",
            Name = "array_definition_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "type_constraint",
            Name = "type_constraint_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "property_constraint",
            Name = "property_constraint_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "type_enumeration",
            Name = "type_enumeration_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },

        new CreateContentTriggerOperation
        {
            Schema = "content",
            Table = "enumeration_item",
            Name = "enumeration_item_validity",
            Timing = ContentTriggerTiming.After,
            Events = [ContentTriggerEvent.Insert],
            FunctionSchema = "content",
            FunctionName = "check_model_version",
            Constraint = true,
            Deferrable = true,
            InitiallyDeferred = true
        },
    ];
}
