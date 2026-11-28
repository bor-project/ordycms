\set ON_ERROR_STOP on

BEGIN;

CREATE TEMP TABLE schema_enumeration_checks (name text PRIMARY KEY) ON COMMIT DROP;

CREATE FUNCTION pg_temp.make_enum_literal(p_kind text, p_value text) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_literal bigint;
BEGIN
    INSERT INTO content.literal_value (value_kind_code) VALUES (p_kind) RETURNING id INTO v_literal;
    CASE p_kind
        WHEN 'text' THEN INSERT INTO content.literal_text (literal_value_id, value) VALUES (v_literal, p_value);
        WHEN 'integer' THEN INSERT INTO content.literal_integer (literal_value_id, value) VALUES (v_literal, p_value::bigint);
        WHEN 'decimal' THEN INSERT INTO content.literal_decimal (literal_value_id, value) VALUES (v_literal, p_value::numeric);
        WHEN 'boolean' THEN INSERT INTO content.literal_boolean (literal_value_id, value) VALUES (v_literal, p_value::boolean);
        WHEN 'timestamp' THEN INSERT INTO content.literal_timestamp (literal_value_id, value) VALUES (v_literal, p_value::timestamptz);
        WHEN 'uuid' THEN INSERT INTO content.literal_uuid (literal_value_id, value) VALUES (v_literal, p_value::uuid);
        WHEN 'binary' THEN INSERT INTO content.literal_binary (literal_value_id, value) VALUES (v_literal, decode(p_value, 'hex'));
        ELSE RAISE EXCEPTION 'Unsupported scalar kind: %', p_kind;
    END CASE;
    RETURN v_literal;
END;
$$;

CREATE FUNCTION pg_temp.make_enum_type(p_version bigint, p_code text, p_kind text,
    p_first text, p_second text, p_repeat_literal boolean DEFAULT false) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_type bigint;
    v_first bigint;
    v_second bigint;
BEGIN
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (p_version, p_code, p_kind) RETURNING id INTO v_type;
    INSERT INTO content.model_type (model_version_id, type_definition_id) VALUES (p_version, v_type);
    INSERT INTO content.type_enumeration (type_definition_id) VALUES (v_type);
    v_first := pg_temp.make_enum_literal(p_kind, p_first);
    v_second := CASE WHEN p_repeat_literal THEN v_first ELSE pg_temp.make_enum_literal(p_kind, p_second) END;
    INSERT INTO content.enumeration_item (type_definition_id, literal_value_id, position)
        VALUES (v_type, v_first, 0), (v_type, v_second, 1);
    RETURN v_type;
END;
$$;

CREATE FUNCTION pg_temp.make_enum_version(p_code text, p_kind text,
    p_first text, p_second text, p_repeat_literal boolean DEFAULT false) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_model bigint;
    v_version bigint;
BEGIN
    INSERT INTO content.model_definition (code)
        VALUES (p_code || '_' || pg_backend_pid()) RETURNING id INTO v_model;
    INSERT INTO content.model_version (model_definition_id) VALUES (v_model) RETURNING id INTO v_version;
    PERFORM pg_temp.make_enum_type(v_version, 'scalar_value', p_kind, p_first, p_second, p_repeat_literal);
    RETURN v_version;
END;
$$;

CREATE FUNCTION pg_temp.check_enum(p_name text, p_kind text, p_first text, p_second text,
    p_reject boolean, p_repeat_literal boolean DEFAULT false) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    v_rejected boolean := false;
    v_constraint text;
BEGIN
    BEGIN
        PERFORM pg_temp.make_enum_version(p_name, p_kind, p_first, p_second, p_repeat_literal);
        SET CONSTRAINTS ALL IMMEDIATE;
    EXCEPTION WHEN check_violation THEN
        IF NOT p_reject OR SQLERRM <> 'Enumerations require distinct scalar values matching their type.' THEN
            RAISE;
        END IF;
        v_rejected := true;
    WHEN unique_violation THEN
        GET STACKED DIAGNOSTICS v_constraint = CONSTRAINT_NAME;
        IF NOT p_reject OR NOT p_repeat_literal
            OR v_constraint <> 'enumeration_item_type_definition_id_literal_value_id_key' THEN
            RAISE;
        END IF;
        v_rejected := true;
    END;
    IF v_rejected IS DISTINCT FROM p_reject THEN
        RAISE EXCEPTION '%: expected rejection %, received %', p_name, p_reject, v_rejected;
    END IF;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO pg_temp.schema_enumeration_checks VALUES (p_name);
    RAISE NOTICE 'PASS: %', p_name;
END;
$$;

SELECT pg_temp.check_enum('enum_text_distinct', 'text', 'alpha', 'beta', false);
SELECT pg_temp.check_enum('enum_text_duplicate', 'text', 'alpha', 'alpha', true);
SELECT pg_temp.check_enum('enum_integer_distinct', 'integer', '9223372036854775806', '9223372036854775807', false);
SELECT pg_temp.check_enum('enum_integer_duplicate', 'integer', '1', '+0001', true);
SELECT pg_temp.check_enum('enum_decimal_distinct', 'decimal', '1.00', '1.01', false);
SELECT pg_temp.check_enum('enum_decimal_scale_duplicate', 'decimal', '1.0', '1.00', true);
SELECT pg_temp.check_enum('enum_boolean_distinct', 'boolean', 'true', 'false', false);
SELECT pg_temp.check_enum('enum_boolean_duplicate', 'boolean', 'true', 'yes', true);
SELECT pg_temp.check_enum('enum_timestamp_distinct', 'timestamp',
    '2026-11-28 12:00:00.000001+00', '2026-11-28 12:00:00.000002+00', false);
SELECT pg_temp.check_enum('enum_timestamp_offset_duplicate', 'timestamp',
    '2026-11-28 12:00:00.000001+00', '2026-11-28 15:00:00.000001+03', true);
SELECT pg_temp.check_enum('enum_uuid_distinct', 'uuid',
    'abcdefab-1234-4abc-8def-abcdef123456', 'abcdefab-1234-4abc-8def-abcdef123457', false);
SELECT pg_temp.check_enum('enum_uuid_case_duplicate', 'uuid',
    'ABCDEFAB-1234-4ABC-8DEF-ABCDEF123456', 'abcdefab-1234-4abc-8def-abcdef123456', true);
SELECT pg_temp.check_enum('enum_binary_distinct', 'binary', '00abff', '00abfe', false);
SELECT pg_temp.check_enum('enum_binary_duplicate', 'binary', '00abff', '00ABFF', true);
SELECT pg_temp.check_enum('enum_repeated_literal_id', 'integer', '1', '2', true, true);

DO $$
DECLARE
    v_version bigint;
BEGIN
    v_version := pg_temp.make_enum_version('enum_separate_types', 'integer', '1', '2');
    PERFORM pg_temp.make_enum_type(v_version, 'another_value', 'integer', '1', '2');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO pg_temp.schema_enumeration_checks VALUES ('enum_separate_types');
    RAISE NOTICE 'PASS: enum_separate_types';
END;
$$;

SET CONSTRAINTS ALL IMMEDIATE;

SELECT count(*) AS passed_schema_enumeration_checks FROM schema_enumeration_checks;

ROLLBACK;
