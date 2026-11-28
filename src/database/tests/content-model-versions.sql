\set ON_ERROR_STOP on

BEGIN;

CREATE TEMP TABLE model_version_checks (name text PRIMARY KEY) ON COMMIT DROP;

CREATE FUNCTION pg_temp.check_model_condition(p_condition boolean, p_name text) RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    IF p_condition IS DISTINCT FROM true THEN RAISE EXCEPTION '%', p_name; END IF;
    INSERT INTO pg_temp.model_version_checks VALUES (p_name);
END;
$$;

CREATE FUNCTION pg_temp.reject_model_write(p_statement text, p_state text, p_name text) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    v_rejected boolean := false;
    v_state text;
    v_message text;
BEGIN
    BEGIN
        EXECUTE p_statement;
        SET CONSTRAINTS ALL IMMEDIATE;
    EXCEPTION WHEN OTHERS THEN
        GET STACKED DIAGNOSTICS v_state = RETURNED_SQLSTATE, v_message = MESSAGE_TEXT;
        IF v_state <> p_state THEN
            RAISE EXCEPTION '%: expected SQLSTATE %, received %: %', p_name, p_state, v_state, v_message;
        END IF;
        v_rejected := true;
    END;
    IF NOT v_rejected THEN RAISE EXCEPTION '%: the write was accepted.', p_name; END IF;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO pg_temp.model_version_checks VALUES (p_name);
END;
$$;

CREATE FUNCTION pg_temp.make_text_node(p_revision bigint, p_type bigint, p_text text) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_literal bigint;
    v_value bigint;
BEGIN
    INSERT INTO content.literal_value (value_kind_code) VALUES ('text') RETURNING id INTO v_literal;
    INSERT INTO content.literal_text (literal_value_id, value) VALUES (v_literal, p_text);
    INSERT INTO content.data_value (content_revision_id, type_definition_id, literal_value_id)
        VALUES (p_revision, p_type, v_literal) RETURNING id INTO v_value;
    RETURN v_value;
END;
$$;

CREATE FUNCTION pg_temp.make_page_revision(p_item bigint, p_model bigint, p_type bigint, p_text_type bigint,
    p_title_property bigint, p_footer_property bigint, p_title text, p_shared_footer bigint DEFAULT NULL)
RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_revision bigint;
    v_root bigint;
    v_title bigint;
    v_footer bigint;
BEGIN
    INSERT INTO content.content_revision (content_item_id, model_version_id, type_definition_id)
        VALUES (p_item, p_model, p_type) RETURNING id INTO v_revision;
    INSERT INTO content.data_value (content_revision_id, type_definition_id)
        VALUES (v_revision, p_type) RETURNING id INTO v_root;
    v_title := pg_temp.make_text_node(v_revision, p_text_type, p_title);
    v_footer := COALESCE(p_shared_footer, pg_temp.make_text_node(v_revision, p_text_type, 'Shared footer'));
    INSERT INTO content.object_member (object_value_id, property_definition_id, member_value_id)
        VALUES (v_root, p_title_property, v_title), (v_root, p_footer_property, v_footer);
    INSERT INTO content.content_root (content_revision_id, root_value_id) VALUES (v_revision, v_root);
    RETURN v_revision;
END;
$$;

CREATE FUNCTION pg_temp.reuse_page_revision(p_item bigint, p_model bigint, p_type bigint, p_root bigint)
RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_revision bigint;
BEGIN
    INSERT INTO content.content_revision (content_item_id, model_version_id, type_definition_id)
        VALUES (p_item, p_model, p_type) RETURNING id INTO v_revision;
    INSERT INTO content.content_root (content_revision_id, root_value_id) VALUES (v_revision, p_root);
    RETURN v_revision;
END;
$$;

DO $$
DECLARE
    v_definition bigint;
    v_other_definition bigint;
    v_definition_public_id uuid;
    v_first_model bigint;
    v_second_model bigint;
    v_other_model bigint;
    v_text_type bigint;
    v_first_page_type bigint;
    v_second_page_type bigint;
    v_other_type bigint;
    v_first_title_property bigint;
    v_first_footer_property bigint;
    v_second_title_property bigint;
    v_second_footer_property bigint;
    v_item bigint;
    v_other_item bigint;
    v_item_public_id uuid;
    v_first_revision bigint;
    v_second_revision bigint;
    v_third_revision bigint;
    v_other_revision bigint;
    v_first_root bigint;
    v_first_title bigint;
    v_first_footer bigint;
    v_second_root bigint;
    v_second_title bigint;
    v_other_root bigint;
    v_other_footer bigint;
    v_sequence bigint;
    v_count bigint;
BEGIN
    INSERT INTO content.model_definition (code)
        VALUES ('shared_models_' || replace(gen_random_uuid()::text, '-', ''))
        RETURNING id, public_id INTO v_definition, v_definition_public_id;
    INSERT INTO content.model_definition (code)
        VALUES ('shared_models_other_' || replace(gen_random_uuid()::text, '-', '')) RETURNING id INTO v_other_definition;
    INSERT INTO content.model_version (model_definition_id, version, created_at, created_transaction_id)
        VALUES (v_definition, 99, '1970-01-01 00:00:00+00', 1) RETURNING id INTO v_first_model;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_first_model, 'text', 'text') RETURNING id INTO v_text_type;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_first_model, 'page', 'object') RETURNING id INTO v_first_page_type;
    INSERT INTO content.property_definition (owner_type_id, code, value_type_id, is_required)
        VALUES (v_first_page_type, 'title', v_text_type, true) RETURNING id INTO v_first_title_property;
    INSERT INTO content.property_definition (owner_type_id, code, value_type_id, is_required)
        VALUES (v_first_page_type, 'footer', v_text_type, true) RETURNING id INTO v_first_footer_property;
    INSERT INTO content.model_type (model_version_id, type_definition_id)
        VALUES (v_first_model, v_text_type), (v_first_model, v_first_page_type);
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    PERFORM pg_temp.check_model_condition(
        (SELECT version = 1 AND created_at = transaction_timestamp()
             AND created_transaction_id = pg_current_xact_id()::text::bigint
         FROM content.model_version WHERE id = v_first_model),
        'The database assigns the schema version timestamp and creator transaction');
    PERFORM pg_temp.check_model_condition(
        NOT EXISTS (SELECT 1 FROM content.model_activation WHERE model_definition_id = v_definition),
        'Saving a schema version does not automatically activate it');
    INSERT INTO content.model_activation (model_definition_id, model_version_id, sequence)
        VALUES (v_definition, v_first_model, 99) RETURNING sequence INTO v_sequence;
    PERFORM pg_temp.check_model_condition(v_sequence = 1,
        'The database assigns the first activation sequence');

    INSERT INTO content.model_version (model_definition_id)
        VALUES (v_definition) RETURNING id INTO v_second_model;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_second_model, 'page', 'object') RETURNING id INTO v_second_page_type;
    INSERT INTO content.property_definition (owner_type_id, code, value_type_id, is_required)
        VALUES (v_second_page_type, 'title', v_text_type, true) RETURNING id INTO v_second_title_property;
    INSERT INTO content.property_definition (owner_type_id, code, value_type_id, is_required)
        VALUES (v_second_page_type, 'footer', v_text_type, true) RETURNING id INTO v_second_footer_property;
    INSERT INTO content.model_type (model_version_id, type_definition_id)
        VALUES (v_second_model, v_text_type), (v_second_model, v_second_page_type);
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    PERFORM pg_temp.check_model_condition(
        (SELECT version = 2 FROM content.model_version WHERE id = v_second_model)
            AND (SELECT model_version_id = v_first_model FROM content.model_activation
                 WHERE model_definition_id = v_definition ORDER BY sequence DESC LIMIT 1)
            AND v_second_model > v_first_model,
        'A new schema version preserves the independently selected older version');
    PERFORM pg_temp.check_model_condition(
        (SELECT count(*) = 1 FROM content.type_definition WHERE model_version_id = v_second_model)
            AND (SELECT count(*) = 2 FROM content.model_type WHERE model_version_id = v_second_model)
            AND EXISTS (SELECT 1 FROM content.model_type WHERE model_version_id = v_second_model AND type_definition_id = v_text_type),
        'The new schema copies only its changed object and shares the unchanged scalar definition');
    INSERT INTO content.model_activation (model_definition_id, model_version_id) VALUES (v_definition, v_second_model);
    INSERT INTO content.model_activation (model_definition_id, model_version_id) VALUES (v_definition, v_first_model);
    PERFORM pg_temp.check_model_condition(
        (SELECT model_version_id = v_first_model AND sequence = 3 FROM content.model_activation
         WHERE model_definition_id = v_definition ORDER BY sequence DESC LIMIT 1)
            AND (SELECT public_id = v_definition_public_id FROM content.model_definition WHERE id = v_definition),
        'Selecting an older schema appends an activation without rewriting its identity');
    INSERT INTO content.model_activation (model_definition_id, model_version_id) VALUES (v_definition, NULL);
    PERFORM pg_temp.check_model_condition(
        (SELECT model_version_id IS NULL AND sequence = 4 FROM content.model_activation
         WHERE model_definition_id = v_definition ORDER BY sequence DESC LIMIT 1),
        'A null activation deselects the current schema');
    INSERT INTO content.model_activation (model_definition_id, model_version_id) VALUES (v_definition, v_second_model);

    INSERT INTO content.model_version (model_definition_id)
        VALUES (v_other_definition) RETURNING id INTO v_other_model;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_other_model, 'text', 'text') RETURNING id INTO v_other_type;
    INSERT INTO content.model_type (model_version_id, type_definition_id) VALUES (v_other_model, v_other_type);
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    PERFORM pg_temp.check_model_condition(
        (SELECT version = 1 FROM content.model_version WHERE id = v_other_model),
        'Each schema definition has an independent version sequence');
    PERFORM pg_temp.reject_model_write(
        format('INSERT INTO content.model_activation(model_definition_id, model_version_id) VALUES (%s, %s)', v_definition, v_other_model),
        '23514', 'A schema activation cannot select another definition version');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.model_version SET model_definition_id = %s WHERE id = %s', v_other_definition, v_first_model),
        '23514', 'A schema version cannot change its definition ownership');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.model_version SET version = 99 WHERE id = %s', v_first_model),
        '23514', 'A schema version cannot change its assigned version number');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.model_version SET created_at = created_at WHERE id = %s', v_first_model),
        '23514', 'A schema version cannot change its assigned timestamp');

    INSERT INTO content.content_item DEFAULT VALUES RETURNING id, public_id INTO v_item, v_item_public_id;
    v_first_revision := pg_temp.make_page_revision(v_item, v_first_model, v_first_page_type, v_text_type,
        v_first_title_property, v_first_footer_property, 'Old title');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    SELECT root_value_id INTO v_first_root FROM content.content_root WHERE content_revision_id = v_first_revision;
    SELECT member_value_id INTO v_first_title FROM content.object_member
        WHERE object_value_id = v_first_root AND property_definition_id = v_first_title_property;
    SELECT member_value_id INTO v_first_footer FROM content.object_member
        WHERE object_value_id = v_first_root AND property_definition_id = v_first_footer_property;
    INSERT INTO content.content_activation (content_item_id, content_revision_id) VALUES (v_item, v_first_revision);
    INSERT INTO content.content_item DEFAULT VALUES RETURNING id INTO v_other_item;
    v_other_revision := pg_temp.make_page_revision(v_other_item, v_first_model, v_first_page_type, v_text_type,
        v_first_title_property, v_first_footer_property, 'Foreign title');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    SELECT root_value_id INTO v_other_root FROM content.content_root WHERE content_revision_id = v_other_revision;
    SELECT member_value_id INTO v_other_footer FROM content.object_member
        WHERE object_value_id = v_other_root AND property_definition_id = v_first_footer_property;
    v_second_revision := pg_temp.make_page_revision(v_item, v_second_model, v_second_page_type, v_text_type,
        v_second_title_property, v_second_footer_property, 'New title', v_first_footer);
    SELECT root_value_id INTO v_second_root FROM content.content_root WHERE content_revision_id = v_second_revision;
    SELECT member_value_id INTO v_second_title FROM content.object_member
        WHERE object_value_id = v_second_root AND property_definition_id = v_second_title_property;
    PERFORM pg_temp.check_model_condition(
        (SELECT count(*) = 2 FROM content.data_value WHERE content_revision_id = v_second_revision)
            AND (SELECT member_value_id = v_first_footer FROM content.object_member
                 WHERE object_value_id = v_second_root AND property_definition_id = v_second_footer_property)
            AND v_second_root <> v_first_root AND v_second_title <> v_first_title,
        'Changing a title creates its node and ancestor while sharing the unchanged footer');
    PERFORM pg_temp.check_model_condition(
        (SELECT content_revision_id = v_first_revision FROM content.content_activation
         WHERE content_item_id = v_item ORDER BY sequence DESC LIMIT 1),
        'A new content version preserves the independently selected older version');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.content_revision SET version = 99 WHERE id = %s', v_second_revision),
        '23514', 'A content revision cannot change its assigned version number');
    PERFORM pg_temp.reject_model_write(
        format('SELECT content.assert_content_revision(pg_temp.reuse_page_revision(%s, %s, %s, %s))',
            v_item, v_first_model, v_first_page_type, v_other_root),
        '23514', 'A shared root must belong to the same stable content item');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO content.content_activation (content_item_id, content_revision_id) VALUES (v_item, v_second_revision);
    PERFORM pg_temp.check_model_condition(
        (SELECT content_revision_id = v_second_revision AND sequence = 2 FROM content.content_activation
         WHERE content_item_id = v_item ORDER BY sequence DESC LIMIT 1)
            AND (SELECT public_id = v_item_public_id FROM content.content_item WHERE id = v_item),
        'Activating a content version appends selection history without rewriting its identity');
    SELECT count(*) INTO v_count
    FROM content.content_revision revision
    JOIN content.content_root root ON root.content_revision_id = revision.id
    JOIN content.object_member member ON member.object_value_id = root.root_value_id
    JOIN content.data_value value ON value.id = member.member_value_id
    JOIN content.literal_text payload ON payload.literal_value_id = value.literal_value_id
    WHERE revision.content_item_id = v_item
        AND ((revision.id = v_first_revision AND member.property_definition_id = v_first_title_property AND payload.value = 'Old title')
            OR (revision.id = v_second_revision AND member.property_definition_id = v_second_title_property AND payload.value = 'New title'));
    PERFORM pg_temp.check_model_condition(v_count = 2,
        'Path copying preserves both historical title values');
    INSERT INTO content.model_activation (model_definition_id, model_version_id) VALUES (v_definition, v_first_model);
    PERFORM pg_temp.check_model_condition(
        (SELECT model_version_id = v_second_model AND type_definition_id = v_second_page_type
         FROM content.content_revision WHERE id = v_second_revision)
            AND (SELECT model_version_id = v_first_model FROM content.type_definition WHERE id = v_text_type),
        'Content keeps its explicit schema snapshot and shared type origin when active schema changes');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.type_definition SET model_version_id = %s WHERE id = %s', v_second_model, v_text_type),
        '23514', 'A shared type cannot change its origin schema version');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.object_member SET member_value_id = %s WHERE object_value_id = %s AND property_definition_id = %s',
            v_second_title, v_first_root, v_first_title_property),
        '23514', 'A historical shared graph cannot be rewritten');
    PERFORM pg_temp.reject_model_write(
        format('UPDATE content.content_revision SET model_version_id = %s WHERE id = %s', v_second_model, v_first_revision),
        '23514', 'A content revision cannot retarget its schema snapshot');
    PERFORM pg_temp.reject_model_write(
        format('INSERT INTO content.content_activation(content_item_id, content_revision_id) VALUES (%s, %s)', v_item, v_other_revision),
        '23514', 'A content activation cannot select another item revision');
    PERFORM pg_temp.reject_model_write(
        format('INSERT INTO content.content_revision(content_item_id, model_version_id, type_definition_id) VALUES (%s, %s, %s); SET CONSTRAINTS ALL IMMEDIATE',
            v_item, v_first_model, v_first_page_type),
        '23514', 'An incomplete content revision cannot be committed');
    v_third_revision := pg_temp.reuse_page_revision(v_item, v_first_model, v_first_page_type, v_first_root);
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    PERFORM pg_temp.check_model_condition(
        (SELECT version = 3 FROM content.content_revision WHERE id = v_third_revision)
            AND (SELECT count(*) = 0 FROM content.data_value WHERE content_revision_id = v_third_revision)
            AND (SELECT count(*) = 2 FROM content.content_root WHERE root_value_id = v_first_root),
        'A new content snapshot can reuse an entire older root without copying nodes');
    INSERT INTO content.content_activation (content_item_id, content_revision_id) VALUES (v_item, v_third_revision);
    INSERT INTO content.content_activation (content_item_id, content_revision_id) VALUES (v_item, v_first_revision);
    PERFORM pg_temp.check_model_condition(
        (SELECT content_revision_id = v_first_revision AND sequence = 4 FROM content.content_activation
         WHERE content_item_id = v_item ORDER BY sequence DESC LIMIT 1)
            AND (SELECT count(*) = 3 FROM content.content_revision WHERE content_item_id = v_item),
        'Reactivating an older content snapshot preserves the complete version history');
    INSERT INTO content.content_activation (content_item_id, content_revision_id) VALUES (v_item, NULL);
    PERFORM pg_temp.check_model_condition(
        (SELECT content_revision_id IS NULL AND sequence = 5 FROM content.content_activation
         WHERE content_item_id = v_item ORDER BY sequence DESC LIMIT 1),
        'A null activation deselects the current content version');
    INSERT INTO content.content_activation (content_item_id, content_revision_id) VALUES (v_item, v_first_revision);
    PERFORM pg_temp.check_model_condition(
        (SELECT count(*) = 6 AND min(sequence) = 1 AND max(sequence) = 6 FROM content.content_activation WHERE content_item_id = v_item),
        'Content activation history remains complete and consecutive');
END;
$$;

SET CONSTRAINTS ALL IMMEDIATE;

SELECT count(*) AS passed_model_version_checks FROM model_version_checks;

ROLLBACK;
