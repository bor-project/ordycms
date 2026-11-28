\set ON_ERROR_STOP on

BEGIN;

CREATE TEMP TABLE revision_checks (name text PRIMARY KEY) ON COMMIT DROP;

CREATE FUNCTION pg_temp.expect_revision_rejection(p_statement text, p_state text, p_name text)
RETURNS void
LANGUAGE plpgsql
AS $$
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
    IF NOT v_rejected THEN
        RAISE EXCEPTION '%: the write was accepted.', p_name;
    END IF;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO pg_temp.revision_checks VALUES (p_name);
END;
$$;

CREATE FUNCTION pg_temp.create_test_revision(
    p_item bigint,
    p_object_type bigint,
    p_text_type bigint,
    p_array_type bigint,
    p_title_property bigint,
    p_tags_property bigint,
    p_title text,
    p_tag text)
RETURNS bigint
LANGUAGE plpgsql
AS $$
DECLARE
    v_revision bigint;
    v_title_literal bigint;
    v_tag_literal bigint;
    v_root bigint;
    v_title bigint;
    v_tags bigint;
    v_tag bigint;
BEGIN
    INSERT INTO content.content_revision (content_item_id, model_version_id, type_definition_id)
        SELECT p_item, model_version_id, p_object_type FROM content.type_definition WHERE id = p_object_type
        RETURNING id INTO v_revision;
    INSERT INTO content.literal_value (value_kind_code)
        VALUES ('text') RETURNING id INTO v_title_literal;
    INSERT INTO content.literal_text (literal_value_id, value)
        VALUES (v_title_literal, p_title);
    INSERT INTO content.literal_value (value_kind_code)
        VALUES ('text') RETURNING id INTO v_tag_literal;
    INSERT INTO content.literal_text (literal_value_id, value)
        VALUES (v_tag_literal, p_tag);
    INSERT INTO content.data_value (content_revision_id, type_definition_id)
        VALUES (v_revision, p_object_type) RETURNING id INTO v_root;
    INSERT INTO content.data_value (content_revision_id, type_definition_id, literal_value_id)
        VALUES (v_revision, p_text_type, v_title_literal) RETURNING id INTO v_title;
    INSERT INTO content.data_value (content_revision_id, type_definition_id)
        VALUES (v_revision, p_array_type) RETURNING id INTO v_tags;
    INSERT INTO content.data_value (content_revision_id, type_definition_id, literal_value_id)
        VALUES (v_revision, p_text_type, v_tag_literal) RETURNING id INTO v_tag;
    INSERT INTO content.object_member (object_value_id, property_definition_id, member_value_id)
        VALUES (v_root, p_title_property, v_title), (v_root, p_tags_property, v_tags);
    INSERT INTO content.array_item (array_value_id, position, item_value_id)
        VALUES (v_tags, 0, v_tag);
    INSERT INTO content.content_root (content_revision_id, root_value_id)
        VALUES (v_revision, v_root);
    RETURN v_revision;
END;
$$;

DO $$
DECLARE
    v_model_definition bigint;
    v_model bigint;
    v_text_type bigint;
    v_page_type bigint;
    v_tags_type bigint;
    v_title_property bigint;
    v_tags_property bigint;
    v_item bigint;
    v_other_item bigint;
    v_other_revision bigint;
    v_other_root bigint;
    v_other_tags bigint;
    v_other_tag bigint;
    v_first bigint;
    v_second bigint;
    v_third bigint;
    v_first_root bigint;
    v_first_title bigint;
    v_first_tags bigint;
    v_first_tag bigint;
    v_title_literal bigint;
    v_third_root bigint;
    v_third_tags bigint;
    v_count bigint;
    v_counter bigint;
    v_public_id uuid;
    v_before bigint;
    v_empty_item bigint;
BEGIN
    SELECT count(*) INTO v_count
    FROM pg_class t JOIN pg_namespace n ON n.oid = t.relnamespace
    WHERE n.nspname = 'content' AND t.relkind = 'r' AND NOT EXISTS (
        SELECT 1
        FROM pg_constraint k
        JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.conkey[1]
        WHERE k.conrelid = t.oid AND k.contype = 'p' AND cardinality(k.conkey) = 1
            AND a.attname = 'id' AND a.atttypid = 'bigint'::regtype AND a.attidentity = 'a'
    );
    IF v_count <> 0 THEN
        RAISE EXCEPTION '% content tables do not have one ALWAYS identity bigint primary key.', v_count;
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('All content tables have bigint identity primary keys');

    SELECT count(*) INTO v_count
    FROM pg_sequences
    WHERE schemaname = 'content' AND (increment_by <> 1 OR cycle);
    IF v_count <> 0 THEN
        RAISE EXCEPTION 'Content identity sequences must increase without cycling.';
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('Identity sequences increase without cycling');

    INSERT INTO content.model_definition (code)
        VALUES ('revision_checks_' || replace(gen_random_uuid()::text, '-', ''))
        RETURNING id INTO v_model_definition;
    INSERT INTO content.model_version (model_definition_id)
        VALUES (v_model_definition) RETURNING id INTO v_model;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_model, 'title', 'text') RETURNING id INTO v_text_type;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_model, 'page', 'object') RETURNING id INTO v_page_type;
    INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
        VALUES (v_model, 'tags', 'array') RETURNING id INTO v_tags_type;
    INSERT INTO content.property_definition (owner_type_id, code, value_type_id, is_required)
        VALUES (v_page_type, 'title', v_text_type, true) RETURNING id INTO v_title_property;
    INSERT INTO content.property_definition (owner_type_id, code, value_type_id, is_required)
        VALUES (v_page_type, 'tags', v_tags_type, true) RETURNING id INTO v_tags_property;
    INSERT INTO content.array_definition (type_definition_id, item_type_id)
        VALUES (v_tags_type, v_text_type);
    INSERT INTO content.model_type (model_version_id, type_definition_id)
        VALUES (v_model, v_text_type), (v_model, v_page_type), (v_model, v_tags_type);
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;

    INSERT INTO content.content_item DEFAULT VALUES RETURNING id INTO v_empty_item;
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO pg_temp.revision_checks VALUES ('A stable content identity can exist before its first version');

    INSERT INTO content.content_item DEFAULT VALUES
        RETURNING id, public_id INTO v_item, v_public_id;
    v_first := pg_temp.create_test_revision(v_item, v_page_type, v_text_type, v_tags_type,
        v_title_property, v_tags_property, 'First title', 'first-tag');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    IF NOT (SELECT version = 1 AND isfinite(created_at) AND created_transaction_id = pg_current_xact_id()::text::bigint
            FROM content.content_revision WHERE id = v_first) THEN
        RAISE EXCEPTION 'The first revision was not numbered, timestamped and assigned its creator transaction.';
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('The first complete graph is versioned and assigned its creator transaction');

    v_second := pg_temp.create_test_revision(v_item, v_page_type, v_text_type, v_tags_type,
        v_title_property, v_tags_property, 'Second title', 'second-tag');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    IF NOT (SELECT version = 2 FROM content.content_revision WHERE id = v_second)
        OR v_second <= v_first THEN
        RAISE EXCEPTION 'The second revision did not receive increasing keys and version.';
    END IF;
    SELECT count(*) INTO v_counter FROM content.content_revision WHERE content_item_id = v_item;
    IF v_counter <> 2 OR (SELECT public_id FROM content.content_item WHERE id = v_item) <> v_public_id THEN
        RAISE EXCEPTION 'The stable content item did not retain its identity and version history.';
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('Revision numbers increase under one stable public identity');

    SELECT r.root_value_id INTO v_first_root FROM content.content_root r WHERE r.content_revision_id = v_first;
    SELECT member_value_id INTO v_first_title FROM content.object_member
        WHERE object_value_id = v_first_root AND property_definition_id = v_title_property;
    SELECT member_value_id INTO v_first_tags FROM content.object_member
        WHERE object_value_id = v_first_root AND property_definition_id = v_tags_property;
    SELECT item_value_id INTO v_first_tag FROM content.array_item WHERE array_value_id = v_first_tags AND position = 0;
    SELECT literal_value_id INTO v_title_literal FROM content.data_value WHERE id = v_first_title;
    SELECT count(*) INTO v_count
    FROM content.content_revision revision
    JOIN content.content_root root ON root.content_revision_id = revision.id
    JOIN content.object_member member ON member.object_value_id = root.root_value_id
        AND member.property_definition_id = v_title_property
    JOIN content.data_value value ON value.id = member.member_value_id
    JOIN content.literal_text payload ON payload.literal_value_id = value.literal_value_id
    WHERE revision.content_item_id = v_item
        AND ((revision.version = 1 AND payload.value = 'First title')
            OR (revision.version = 2 AND payload.value = 'Second title'));
    IF v_count <> 2 THEN
        RAISE EXCEPTION 'Historical title values were replaced or lost.';
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('Both historical graph values remain readable');

    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.content_revision SET version = 99 WHERE id = %s', v_first),
        '23514', 'Historical revision metadata cannot be edited');
    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.content_revision SET created_at = created_at WHERE id = %s', v_first),
        '23514', 'A historical revision timestamp cannot be updated');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.content_revision WHERE id = %s', v_first),
        '23514', 'A historical revision cannot be deleted');
    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.data_value SET literal_value_id = literal_value_id WHERE id = %s', v_first_title),
        '23514', 'Historical scalar references cannot be edited');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.data_value WHERE id = %s', v_first_title),
        '23514', 'Historical scalar values cannot be deleted');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.content_root WHERE content_revision_id = %s', v_first),
        '23514', 'Historical roots cannot be deleted');
    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.object_member SET member_value_id = member_value_id WHERE object_value_id = %s', v_first_root),
        '23514', 'Historical object members cannot be edited');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.object_member WHERE object_value_id = %s', v_first_root),
        '23514', 'Historical object members cannot be deleted');
    PERFORM pg_temp.expect_revision_rejection(
        format('INSERT INTO content.array_item (array_value_id, position, item_value_id) VALUES (%s, 3, %s)', v_first_tags, v_first_tag),
        '23514', 'A late array insertion must retain contiguous positions');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.array_item WHERE array_value_id = %s', v_first_tags),
        '23514', 'Historical array members cannot be deleted');
    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.literal_text SET value = %L WHERE literal_value_id = %s', 'Rewritten title', v_title_literal),
        '23514', 'Historical primitive payloads cannot be edited');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.literal_value WHERE id = %s', v_title_literal),
        '23514', 'Historical literals cannot be deleted');
    PERFORM pg_temp.expect_revision_rejection(
        format('DELETE FROM content.content_item WHERE id = %s', v_item),
        '23514', 'Deleting a content item cannot erase its history');
    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.content_item SET public_id = gen_random_uuid() WHERE id = %s', v_item),
        '23514', 'The stable public identity cannot be rewritten');
    PERFORM pg_temp.expect_revision_rejection(
        'INSERT INTO content.literal_value (id, value_kind_code) VALUES (9223372036854775806, ''text'')',
        '428C9', 'ALWAYS identity rejects explicit primary keys');

    SELECT count(*) INTO v_before FROM content.content_revision WHERE content_item_id = v_item;
    PERFORM pg_temp.expect_revision_rejection(
        format('INSERT INTO content.content_revision (content_item_id, model_version_id, type_definition_id) VALUES (%s, %s, %s)', v_item, v_model, v_page_type),
        '23514', 'An incomplete revision is rejected');
    SELECT count(*) INTO v_counter FROM content.content_revision WHERE content_item_id = v_item;
    IF v_counter <> v_before OR (SELECT count(*) FROM content.content_revision WHERE content_item_id = v_item) <> 2 THEN
        RAISE EXCEPTION 'A rejected revision changed the committed history length.';
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('A rejected revision preserves the version history');

    INSERT INTO content.content_item DEFAULT VALUES RETURNING id INTO v_other_item;
    v_other_revision := pg_temp.create_test_revision(v_other_item, v_page_type, v_text_type, v_tags_type,
        v_title_property, v_tags_property, 'Foreign title', 'foreign-tag');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    SELECT root_value_id INTO v_other_root FROM content.content_root WHERE content_revision_id = v_other_revision;
    SELECT member_value_id INTO v_other_tags FROM content.object_member
        WHERE object_value_id = v_other_root AND property_definition_id = v_tags_property;
    SELECT item_value_id INTO v_other_tag FROM content.array_item WHERE array_value_id = v_other_tags AND position = 0;

    v_third := pg_temp.create_test_revision(v_item, v_page_type, v_text_type, v_tags_type,
        v_title_property, v_tags_property, 'Third title', 'third-tag');
    SELECT root_value_id INTO v_third_root FROM content.content_root WHERE content_revision_id = v_third;
    SELECT member_value_id INTO v_third_tags FROM content.object_member
        WHERE object_value_id = v_third_root AND property_definition_id = v_tags_property;
    INSERT INTO content.array_item (array_value_id, position, item_value_id)
        VALUES (v_third_tags, 1, v_first_tag);
    PERFORM content.assert_content_revision(v_third);
    INSERT INTO pg_temp.revision_checks VALUES ('A new revision can share a node of the same content item');
    PERFORM pg_temp.expect_revision_rejection(
        format('INSERT INTO content.array_item (array_value_id, position, item_value_id) VALUES (%s, 2, %s)', v_third_tags, v_other_tag),
        '23514', 'Containment edges cannot cross content item boundaries');
    PERFORM pg_temp.expect_revision_rejection(
        format('INSERT INTO content.data_value (content_revision_id, type_definition_id, literal_value_id) VALUES (%s, %s, %s)', v_third, v_text_type, v_title_literal),
        '23514', 'A revision cannot contain unreachable values');
    SET CONSTRAINTS ALL IMMEDIATE;
    SET CONSTRAINTS ALL DEFERRED;
    IF NOT (SELECT version = 3 FROM content.content_revision WHERE id = v_third) THEN
        RAISE EXCEPTION 'The next accepted revision did not receive version 3.';
    END IF;
    INSERT INTO pg_temp.revision_checks VALUES ('The next valid graph receives the next version');
    PERFORM pg_temp.expect_revision_rejection(
        format('UPDATE content.content_root SET root_value_id = root_value_id WHERE content_revision_id = %s', v_third),
        '23514', 'Validated graph rows remain immutable');
END;
$$;

SELECT count(*) AS passed_revision_checks FROM revision_checks;

ROLLBACK;
