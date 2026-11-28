BEGIN;
DO $$
DECLARE
    v_definition bigint;
    v_model bigint;
    v_type bigint;
    v_rejected boolean := false;
BEGIN
    INSERT INTO content.model_definition(code)
    VALUES ('deferred_validation_probe_' || pg_current_xact_id()::text)
    RETURNING id INTO v_definition;
    INSERT INTO content.model_version(model_definition_id)
    VALUES (v_definition) RETURNING id INTO v_model;
    INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code)
    OVERRIDING SYSTEM VALUE
    VALUES (9000000000000000020, v_model, 'valid_text', 'text')
    RETURNING id INTO v_type;
    INSERT INTO content.model_type(model_version_id, type_definition_id)
    VALUES (v_model, v_type);
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;

    BEGIN
        INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code)
        OVERRIDING SYSTEM VALUE
        VALUES (9000000000000000019, v_model, 'invalid_array', 'array');
        SET CONSTRAINTS ALL IMMEDIATE;
    EXCEPTION WHEN check_violation THEN
        v_rejected := true;
    END;
    IF NOT v_rejected THEN
        RAISE EXCEPTION 'Deferred validation skipped a late lower-ID metadata insert.' USING ERRCODE = '23514';
    END IF;
    RAISE NOTICE 'Deferred validation rejects late lower-ID metadata after an earlier flush.';
END;
$$;
ROLLBACK;
