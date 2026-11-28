BEGIN;

CREATE TEMP TABLE ordycms_test_ids (
    label text PRIMARY KEY,
    id uuid NOT NULL DEFAULT gen_random_uuid()
) ON COMMIT DROP;

CREATE FUNCTION pg_temp.test_id(p_label text) RETURNS uuid LANGUAGE sql VOLATILE AS $$
    INSERT INTO pg_temp.ordycms_test_ids(label) VALUES (p_label)
    ON CONFLICT (label) DO UPDATE SET label = EXCLUDED.label RETURNING id;
$$;

CREATE FUNCTION pg_temp.make_literal(p_label text, p_kind text, p_value text) RETURNS uuid
LANGUAGE plpgsql AS $$
DECLARE
    v_id uuid := pg_temp.test_id(p_label);
BEGIN
    INSERT INTO content.literal_value(id, value_kind_code) VALUES (v_id, p_kind);
    CASE p_kind
        WHEN 'text' THEN INSERT INTO content.literal_text VALUES (v_id, p_value);
        WHEN 'integer' THEN INSERT INTO content.literal_integer VALUES (v_id, p_value::bigint);
        WHEN 'decimal' THEN INSERT INTO content.literal_decimal VALUES (v_id, p_value::numeric);
        WHEN 'boolean' THEN INSERT INTO content.literal_boolean VALUES (v_id, p_value::boolean);
        WHEN 'timestamp' THEN INSERT INTO content.literal_timestamp VALUES (v_id, p_value::timestamptz);
        WHEN 'uuid' THEN INSERT INTO content.literal_uuid VALUES (v_id, p_value::uuid);
        WHEN 'binary' THEN INSERT INTO content.literal_binary VALUES (v_id, decode(p_value, 'hex'));
    END CASE;
    RETURN v_id;
END;
$$;

CREATE FUNCTION pg_temp.expect_failure(p_label text, p_statement text, p_state text DEFAULT '23514') RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    BEGIN
        EXECUTE p_statement;
        SET CONSTRAINTS ALL IMMEDIATE;
        RAISE EXCEPTION 'Expected rejection: %', p_label USING ERRCODE = 'P0001';
    EXCEPTION WHEN OTHERS THEN
        IF SQLSTATE <> p_state THEN RAISE; END IF;
    END;
    SET CONSTRAINTS ALL DEFERRED;
    RAISE NOTICE 'PASS: %', p_label;
END;
$$;

SELECT pg_temp.make_literal('one', 'integer', '1');
SELECT pg_temp.make_literal('three', 'integer', '3');
SELECT pg_temp.make_literal('twenty', 'integer', '20');
SELECT pg_temp.make_literal('hundred', 'integer', '100');
SELECT pg_temp.make_literal('zero_decimal', 'decimal', '0');
SELECT pg_temp.make_literal('five_decimal', 'decimal', '5');
SELECT pg_temp.make_literal('hello', 'text', 'Hello');
SELECT pg_temp.make_literal('world', 'text', 'World');
SELECT pg_temp.make_literal('left', 'text', 'left');
SELECT pg_temp.make_literal('right', 'text', 'right');
SELECT pg_temp.make_literal('center', 'text', 'center');
SELECT pg_temp.make_literal('long_title', 'text', 'This title is longer than twenty characters');
SELECT pg_temp.make_literal('true', 'boolean', 'true');
SELECT pg_temp.make_literal('false', 'boolean', 'false');
SELECT pg_temp.make_literal('timestamp', 'timestamp', '2026-11-28 00:00:00+00');
SELECT pg_temp.make_literal('uuid', 'uuid', '00000000-0000-0000-0000-000000000001');
SELECT pg_temp.make_literal('binary', 'binary', '00ff10');

INSERT INTO content.model_version(id, code, version) VALUES (pg_temp.test_id('model'), 'test_content', 1);

INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code)
SELECT pg_temp.test_id('type_' || code), pg_temp.test_id('model'), code, kind FROM (VALUES
    ('short_text', 'text'), ('field', 'object'), ('field_list', 'array'), ('page', 'object'),
    ('alignment', 'text'), ('flag', 'boolean'), ('rating', 'integer'), ('recursive', 'object')
) AS types(code, kind);

INSERT INTO content.property_definition(id, owner_type_id, code, value_type_id, is_required)
SELECT pg_temp.test_id('property_' || label), pg_temp.test_id('type_' || owner), code, pg_temp.test_id('type_' || value_type), required
FROM (VALUES
    ('title', 'page', 'title', 'short_text', true),
    ('body', 'page', 'body', 'field_list', true),
    ('alignment', 'page', 'alignment', 'alignment', false),
    ('visible', 'page', 'visible', 'flag', false),
    ('rating', 'page', 'rating', 'rating', false),
    ('field_value', 'field', 'value', 'short_text', true),
    ('next', 'recursive', 'next', 'recursive', false)
) AS properties(label, owner, code, value_type, required);

INSERT INTO content.array_definition VALUES (pg_temp.test_id('type_field_list'), pg_temp.test_id('type_field'));
INSERT INTO content.type_constraint VALUES
    (pg_temp.test_id('type_short_text'), 'min_length', pg_temp.test_id('one')),
    (pg_temp.test_id('type_short_text'), 'max_length', pg_temp.test_id('hundred')),
    (pg_temp.test_id('type_field_list'), 'min_items', pg_temp.test_id('one')),
    (pg_temp.test_id('type_field_list'), 'max_items', pg_temp.test_id('three')),
    (pg_temp.test_id('type_rating'), 'minimum', pg_temp.test_id('zero_decimal')),
    (pg_temp.test_id('type_rating'), 'maximum', pg_temp.test_id('five_decimal'));
INSERT INTO content.property_constraint VALUES (pg_temp.test_id('property_title'), 'max_length', pg_temp.test_id('twenty'));
INSERT INTO content.type_enumeration VALUES (pg_temp.test_id('type_alignment')), (pg_temp.test_id('type_flag'));
INSERT INTO content.enumeration_item(type_definition_id, literal_value_id, position) VALUES
    (pg_temp.test_id('type_alignment'), pg_temp.test_id('left'), 0),
    (pg_temp.test_id('type_alignment'), pg_temp.test_id('right'), 1),
    (pg_temp.test_id('type_flag'), pg_temp.test_id('false'), 0),
    (pg_temp.test_id('type_flag'), pg_temp.test_id('true'), 1);
UPDATE content.model_version SET is_published = true WHERE id = pg_temp.test_id('model');

INSERT INTO content.content_item(id, type_definition_id) VALUES
    (pg_temp.test_id('page_item'), pg_temp.test_id('type_page')),
    (pg_temp.test_id('recursive_item'), pg_temp.test_id('type_recursive')),
    (pg_temp.test_id('scalar_item'), pg_temp.test_id('type_short_text'));
INSERT INTO content.data_value(id, content_item_id, type_definition_id, literal_value_id)
SELECT pg_temp.test_id(label), pg_temp.test_id('page_item'), pg_temp.test_id('type_' || type_code),
    CASE WHEN literal_label IS NULL THEN NULL ELSE pg_temp.test_id(literal_label) END
FROM (VALUES
    ('page_root', 'page', NULL), ('title_value', 'short_text', 'hello'), ('list_value', 'field_list', NULL),
    ('field_value', 'field', NULL), ('text_value', 'short_text', 'world'),
    ('alignment_value', 'alignment', 'left'), ('visible_value', 'flag', 'false'), ('rating_value', 'rating', 'three')
) AS values_to_insert(label, type_code, literal_label);
INSERT INTO content.data_value VALUES
    (pg_temp.test_id('recursive_root'), pg_temp.test_id('recursive_item'), pg_temp.test_id('type_recursive'), NULL),
    (pg_temp.test_id('scalar_root'), pg_temp.test_id('scalar_item'), pg_temp.test_id('type_short_text'), pg_temp.test_id('hello'));
INSERT INTO content.content_root(content_item_id, root_value_id) VALUES
    (pg_temp.test_id('page_item'), pg_temp.test_id('page_root')),
    (pg_temp.test_id('recursive_item'), pg_temp.test_id('recursive_root')),
    (pg_temp.test_id('scalar_item'), pg_temp.test_id('scalar_root'));
INSERT INTO content.object_member VALUES
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_title'), pg_temp.test_id('title_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_body'), pg_temp.test_id('list_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_alignment'), pg_temp.test_id('alignment_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_visible'), pg_temp.test_id('visible_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_rating'), pg_temp.test_id('rating_value')),
    (pg_temp.test_id('field_value'), pg_temp.test_id('property_field_value'), pg_temp.test_id('text_value'));
INSERT INTO content.array_item VALUES (pg_temp.test_id('list_value'), 0, pg_temp.test_id('field_value'));

SET CONSTRAINTS ALL IMMEDIATE;
SET CONSTRAINTS ALL DEFERRED;

SELECT pg_temp.expect_failure('missing scalar payload', $case$
    INSERT INTO content.literal_value(id, value_kind_code) VALUES (pg_temp.test_id('missing_payload'), 'text')
$case$);
SELECT pg_temp.expect_failure('wrong scalar payload', $case$
    INSERT INTO content.literal_value(id, value_kind_code) VALUES (pg_temp.test_id('wrong_payload'), 'text');
    INSERT INTO content.literal_integer VALUES (pg_temp.test_id('wrong_payload'), 42)
$case$);
SELECT pg_temp.expect_failure('immutable literal', $case$
    UPDATE content.literal_text SET value = 'Changed' WHERE literal_value_id = pg_temp.test_id('hello')
$case$);
SELECT pg_temp.expect_failure('published metadata', $case$
    UPDATE content.property_definition SET is_required = false WHERE id = pg_temp.test_id('property_title')
$case$);
SELECT pg_temp.expect_failure('required property', $case$
    DELETE FROM content.object_member WHERE object_value_id = pg_temp.test_id('page_root') AND property_definition_id = pg_temp.test_id('property_title')
$case$);
SELECT pg_temp.expect_failure('wrong property owner', $case$
    INSERT INTO content.object_member VALUES (pg_temp.test_id('page_root'), pg_temp.test_id('property_field_value'), pg_temp.test_id('text_value'))
$case$);
SELECT pg_temp.expect_failure('cross-item containment', $case$
    UPDATE content.object_member SET member_value_id = pg_temp.test_id('scalar_root')
    WHERE object_value_id = pg_temp.test_id('page_root') AND property_definition_id = pg_temp.test_id('property_title')
$case$);
SELECT pg_temp.expect_failure('wrong array item type', $case$
    UPDATE content.array_item SET item_value_id = pg_temp.test_id('title_value') WHERE array_value_id = pg_temp.test_id('list_value')
$case$);
SELECT pg_temp.expect_failure('array gaps', $case$
    UPDATE content.array_item SET position = 2 WHERE array_value_id = pg_temp.test_id('list_value')
$case$);
SELECT pg_temp.expect_failure('array min_items', $case$
    DELETE FROM content.array_item WHERE array_value_id = pg_temp.test_id('list_value')
$case$);
SELECT pg_temp.expect_failure('missing root', $case$
    DELETE FROM content.content_root WHERE content_item_id = pg_temp.test_id('page_item')
$case$);
SELECT pg_temp.expect_failure('cross-item root', $case$
    UPDATE content.content_root SET root_value_id = pg_temp.test_id('title_value') WHERE content_item_id = pg_temp.test_id('scalar_item')
$case$);
SELECT pg_temp.expect_failure('wrong root type', $case$
    UPDATE content.content_root SET root_value_id = pg_temp.test_id('title_value') WHERE content_item_id = pg_temp.test_id('page_item')
$case$);
SELECT pg_temp.expect_failure('wrong literal kind', $case$
    UPDATE content.data_value SET literal_value_id = pg_temp.test_id('three') WHERE id = pg_temp.test_id('title_value')
$case$);
SELECT pg_temp.expect_failure('property constraint', $case$
    UPDATE content.data_value SET literal_value_id = pg_temp.test_id('long_title') WHERE id = pg_temp.test_id('title_value')
$case$);
SELECT pg_temp.expect_failure('enumeration membership', $case$
    UPDATE content.data_value SET literal_value_id = pg_temp.test_id('center') WHERE id = pg_temp.test_id('alignment_value')
$case$);
SELECT pg_temp.expect_failure('containment cycle', $case$
    INSERT INTO content.object_member VALUES (pg_temp.test_id('recursive_root'), pg_temp.test_id('property_next'), pg_temp.test_id('recursive_root'))
$case$);
SELECT pg_temp.expect_failure('unreachable value', $case$
    INSERT INTO content.data_value VALUES (pg_temp.test_id('orphan'), pg_temp.test_id('page_item'), pg_temp.test_id('type_short_text'), pg_temp.test_id('hello'))
$case$);
SELECT pg_temp.expect_failure('multiple scalar payloads', $case$
    INSERT INTO content.literal_boolean VALUES (pg_temp.test_id('hello'), true)
$case$);

INSERT INTO content.model_version(id, code, version) VALUES (pg_temp.test_id('other_model'), 'test_other', 1);
INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code) VALUES
    (pg_temp.test_id('other_object'), pg_temp.test_id('other_model'), 'object', 'object'),
    (pg_temp.test_id('other_text'), pg_temp.test_id('other_model'), 'text', 'text');
SET CONSTRAINTS ALL IMMEDIATE;
SET CONSTRAINTS ALL DEFERRED;

SELECT pg_temp.expect_failure('cross-model property type', $case$
    INSERT INTO content.property_definition(owner_type_id, code, value_type_id)
    VALUES (pg_temp.test_id('other_object'), 'foreign', pg_temp.test_id('type_short_text'))
$case$);
SELECT pg_temp.expect_failure('wrong constraint argument kind', $case$
    INSERT INTO content.type_constraint VALUES (pg_temp.test_id('other_text'), 'min_length', pg_temp.test_id('true'))
$case$);
SELECT pg_temp.expect_failure('empty enumeration', $case$
    INSERT INTO content.type_enumeration VALUES (pg_temp.test_id('other_text'))
$case$);
SELECT pg_temp.expect_failure('duplicate enumeration values', $case$
    SELECT pg_temp.make_literal('left_duplicate', 'text', 'left');
    INSERT INTO content.type_enumeration VALUES (pg_temp.test_id('other_text'));
    INSERT INTO content.enumeration_item(type_definition_id, literal_value_id, position) VALUES
        (pg_temp.test_id('other_text'), pg_temp.test_id('left'), 0),
        (pg_temp.test_id('other_text'), pg_temp.test_id('left_duplicate'), 1)
$case$);

SELECT pg_temp.make_literal('unused', 'text', 'Unused');
DELETE FROM content.literal_value WHERE id = pg_temp.test_id('unused');
SET CONSTRAINTS ALL IMMEDIATE;
SET CONSTRAINTS ALL DEFERRED;

SAVEPOINT delete_complete_item;
DELETE FROM content.content_item WHERE id = pg_temp.test_id('page_item');
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK TO SAVEPOINT delete_complete_item;
SET CONSTRAINTS ALL DEFERRED;

SELECT 'content schema checks passed' AS result;
ROLLBACK;
