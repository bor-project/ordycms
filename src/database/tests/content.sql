BEGIN;

CREATE TEMP TABLE content_checks(label text PRIMARY KEY) ON COMMIT DROP;

CREATE TEMP SEQUENCE ordycms_test_sequence START WITH 1000000;

CREATE TEMP TABLE ordycms_test_ids (
    label text PRIMARY KEY,
    id bigint NOT NULL DEFAULT nextval('pg_temp.ordycms_test_sequence')
) ON COMMIT DROP;

CREATE FUNCTION pg_temp.test_id(p_label text) RETURNS bigint LANGUAGE sql VOLATILE AS $$
    INSERT INTO pg_temp.ordycms_test_ids(label) VALUES (p_label)
    ON CONFLICT (label) DO UPDATE SET label = EXCLUDED.label RETURNING id;
$$;

CREATE FUNCTION pg_temp.make_literal(p_label text, p_kind text, p_value text) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_id bigint := pg_temp.test_id(p_label);
BEGIN
    INSERT INTO content.literal_value(id, value_kind_code) OVERRIDING SYSTEM VALUE VALUES (v_id, p_kind);
    CASE p_kind
        WHEN 'text' THEN INSERT INTO content.literal_text(literal_value_id, value) VALUES (v_id, p_value);
        WHEN 'integer' THEN INSERT INTO content.literal_integer(literal_value_id, value) VALUES (v_id, p_value::bigint);
        WHEN 'decimal' THEN INSERT INTO content.literal_decimal(literal_value_id, value) VALUES (v_id, p_value::numeric);
        WHEN 'boolean' THEN INSERT INTO content.literal_boolean(literal_value_id, value) VALUES (v_id, p_value::boolean);
        WHEN 'timestamp' THEN INSERT INTO content.literal_timestamp(literal_value_id, value) VALUES (v_id, p_value::timestamptz);
        WHEN 'uuid' THEN INSERT INTO content.literal_uuid(literal_value_id, value) VALUES (v_id, p_value::uuid);
        WHEN 'binary' THEN INSERT INTO content.literal_binary(literal_value_id, value) VALUES (v_id, decode(p_value, 'hex'));
    END CASE;
    RETURN v_id;
END;
$$;

CREATE FUNCTION pg_temp.assert_all() RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM content.assert_model(id) FROM content.model_version;
    PERFORM content.assert_literal(id) FROM content.literal_value;
    PERFORM content.assert_content_revision(id) FROM content.content_revision;
END;
$$;

CREATE FUNCTION pg_temp.expect_failure(p_label text, p_statement text, p_state text DEFAULT '23514') RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    BEGIN
        EXECUTE p_statement;
        PERFORM pg_temp.assert_all();
        SET CONSTRAINTS ALL IMMEDIATE;
        RAISE EXCEPTION 'Expected rejection: %', p_label USING ERRCODE = 'P0001';
    EXCEPTION WHEN OTHERS THEN
        IF SQLSTATE <> p_state THEN RAISE; END IF;
    END;
    SET CONSTRAINTS ALL DEFERRED;
    INSERT INTO pg_temp.content_checks VALUES (p_label);
    RAISE NOTICE 'PASS: %', p_label;
END;
$$;

CREATE FUNCTION pg_temp.copy_page(p_label text, p_exclude text DEFAULT NULL) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_revision bigint := pg_temp.test_id(p_label || '_revision');
    v_root bigint := pg_temp.test_id(p_label || '_root');
BEGIN
    INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id)
    OVERRIDING SYSTEM VALUE VALUES (v_revision, pg_temp.test_id('page_item'), pg_temp.test_id('model'), pg_temp.test_id('type_page'));
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id)
    OVERRIDING SYSTEM VALUE VALUES (v_root, v_revision, pg_temp.test_id('type_page'));
    INSERT INTO content.content_root(content_revision_id, root_value_id) VALUES (v_revision, v_root);
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    SELECT v_root, m.property_definition_id, m.member_value_id
    FROM content.object_member m JOIN content.property_definition p ON p.id = m.property_definition_id
    WHERE m.object_value_id = pg_temp.test_id('page_root') AND (p_exclude IS NULL OR p.code <> p_exclude);
    RETURN v_revision;
END;
$$;

CREATE FUNCTION pg_temp.array_page(p_label text, p_position integer, p_child bigint) RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_revision bigint := pg_temp.copy_page(p_label, 'body');
    v_array bigint := pg_temp.test_id(p_label || '_array');
BEGIN
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id)
    OVERRIDING SYSTEM VALUE VALUES (v_array, v_revision, pg_temp.test_id('type_field_list'));
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id(p_label || '_root'), pg_temp.test_id('property_body'), v_array);
    IF p_position IS NOT NULL THEN
        INSERT INTO content.array_item(array_value_id, position, item_value_id) VALUES (v_array, p_position, p_child);
    END IF;
    RETURN v_revision;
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

INSERT INTO content.model_definition(id, code) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('model_definition'), 'test_content');
INSERT INTO content.model_version(id, model_definition_id) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('model'), pg_temp.test_id('model_definition'));

INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code) OVERRIDING SYSTEM VALUE
SELECT pg_temp.test_id('type_' || code), pg_temp.test_id('model'), code, kind FROM (VALUES
    ('short_text', 'text'), ('field', 'object'), ('field_list', 'array'), ('page', 'object'),
    ('alignment', 'text'), ('flag', 'boolean'), ('rating', 'integer'), ('recursive', 'object')
) AS types(code, kind);

INSERT INTO content.property_definition(id, owner_type_id, code, value_type_id, is_required) OVERRIDING SYSTEM VALUE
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

INSERT INTO content.array_definition(type_definition_id, item_type_id) VALUES (pg_temp.test_id('type_field_list'), pg_temp.test_id('type_field'));
INSERT INTO content.type_constraint(type_definition_id, constraint_code, argument_value_id) VALUES
    (pg_temp.test_id('type_short_text'), 'min_length', pg_temp.test_id('one')),
    (pg_temp.test_id('type_short_text'), 'max_length', pg_temp.test_id('hundred')),
    (pg_temp.test_id('type_field_list'), 'min_items', pg_temp.test_id('one')),
    (pg_temp.test_id('type_field_list'), 'max_items', pg_temp.test_id('three')),
    (pg_temp.test_id('type_rating'), 'minimum', pg_temp.test_id('zero_decimal')),
    (pg_temp.test_id('type_rating'), 'maximum', pg_temp.test_id('five_decimal'));
INSERT INTO content.property_constraint(property_definition_id, constraint_code, argument_value_id) VALUES (pg_temp.test_id('property_title'), 'max_length', pg_temp.test_id('twenty'));
INSERT INTO content.type_enumeration(type_definition_id) VALUES (pg_temp.test_id('type_alignment')), (pg_temp.test_id('type_flag'));
INSERT INTO content.enumeration_item(type_definition_id, literal_value_id, position) VALUES
    (pg_temp.test_id('type_alignment'), pg_temp.test_id('left'), 0),
    (pg_temp.test_id('type_alignment'), pg_temp.test_id('right'), 1),
    (pg_temp.test_id('type_flag'), pg_temp.test_id('false'), 0),
    (pg_temp.test_id('type_flag'), pg_temp.test_id('true'), 1);
INSERT INTO content.model_type(model_version_id, type_definition_id)
SELECT model_version_id, id FROM content.type_definition WHERE model_version_id = pg_temp.test_id('model');

INSERT INTO content.content_item(id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('page_item')),
    (pg_temp.test_id('recursive_item')),
    (pg_temp.test_id('scalar_item'));
INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('page_revision'), pg_temp.test_id('page_item'), pg_temp.test_id('model'), pg_temp.test_id('type_page')),
    (pg_temp.test_id('recursive_revision'), pg_temp.test_id('recursive_item'), pg_temp.test_id('model'), pg_temp.test_id('type_recursive')),
    (pg_temp.test_id('scalar_revision'), pg_temp.test_id('scalar_item'), pg_temp.test_id('model'), pg_temp.test_id('type_short_text'));
INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id) OVERRIDING SYSTEM VALUE
SELECT pg_temp.test_id(label), pg_temp.test_id('page_revision'), pg_temp.test_id('type_' || type_code),
    CASE WHEN literal_label IS NULL THEN NULL ELSE pg_temp.test_id(literal_label) END
FROM (VALUES
    ('page_root', 'page', NULL), ('title_value', 'short_text', 'hello'), ('list_value', 'field_list', NULL),
    ('field_value', 'field', NULL), ('text_value', 'short_text', 'world'),
    ('alignment_value', 'alignment', 'left'), ('visible_value', 'flag', 'false'), ('rating_value', 'rating', 'three')
) AS values_to_insert(label, type_code, literal_label);
INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('recursive_root'), pg_temp.test_id('recursive_revision'), pg_temp.test_id('type_recursive'), NULL),
    (pg_temp.test_id('scalar_root'), pg_temp.test_id('scalar_revision'), pg_temp.test_id('type_short_text'), pg_temp.test_id('hello'));
INSERT INTO content.content_root(content_revision_id, root_value_id) VALUES
    (pg_temp.test_id('page_revision'), pg_temp.test_id('page_root')),
    (pg_temp.test_id('recursive_revision'), pg_temp.test_id('recursive_root')),
    (pg_temp.test_id('scalar_revision'), pg_temp.test_id('scalar_root'));
INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id) VALUES
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_title'), pg_temp.test_id('title_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_body'), pg_temp.test_id('list_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_alignment'), pg_temp.test_id('alignment_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_visible'), pg_temp.test_id('visible_value')),
    (pg_temp.test_id('page_root'), pg_temp.test_id('property_rating'), pg_temp.test_id('rating_value')),
    (pg_temp.test_id('field_value'), pg_temp.test_id('property_field_value'), pg_temp.test_id('text_value'));
INSERT INTO content.array_item(array_value_id, position, item_value_id) VALUES (pg_temp.test_id('list_value'), 0, pg_temp.test_id('field_value'));

SELECT pg_temp.assert_all();

SELECT pg_temp.expect_failure('missing scalar payload', $case$
    INSERT INTO content.literal_value(id, value_kind_code) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('missing_payload'), 'text')
$case$);
SELECT pg_temp.expect_failure('wrong scalar payload', $case$
    INSERT INTO content.literal_value(id, value_kind_code) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('wrong_payload'), 'text');
    INSERT INTO content.literal_integer(literal_value_id, value) VALUES (pg_temp.test_id('wrong_payload'), 42)
$case$);
SELECT pg_temp.expect_failure('immutable literal', $case$
    UPDATE content.literal_text SET value = 'Changed' WHERE literal_value_id = pg_temp.test_id('hello')
$case$);
SELECT pg_temp.expect_failure('immutable metadata', $case$
    UPDATE content.property_definition SET is_required = false WHERE id = pg_temp.test_id('property_title')
$case$);
SELECT pg_temp.expect_failure('required property', $case$
    SELECT pg_temp.copy_page('missing_title', 'title')
$case$);
SELECT pg_temp.expect_failure('wrong property owner', $case$
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id('page_root'), pg_temp.test_id('property_field_value'), pg_temp.test_id('text_value'))
$case$);
SELECT pg_temp.expect_failure('cross-item containment', $case$
    SELECT pg_temp.copy_page('cross_item', 'title');
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id('cross_item_root'), pg_temp.test_id('property_title'), pg_temp.test_id('scalar_root'))
$case$);
SELECT pg_temp.expect_failure('wrong array item type', $case$
    SELECT pg_temp.array_page('wrong_array_type', 0, pg_temp.test_id('title_value'))
$case$);
SELECT pg_temp.expect_failure('array gaps', $case$
    SELECT pg_temp.array_page('array_gaps', 2, pg_temp.test_id('field_value'))
$case$);
SELECT pg_temp.expect_failure('array min_items', $case$
    SELECT pg_temp.array_page('empty_array', NULL, NULL)
$case$);
SELECT pg_temp.expect_failure('missing root', $case$
    INSERT INTO content.content_revision(content_item_id, model_version_id, type_definition_id)
    VALUES (pg_temp.test_id('page_item'), pg_temp.test_id('model'), pg_temp.test_id('type_page'))
$case$);
SELECT pg_temp.expect_failure('cross-item root', $case$
    INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('cross_root_revision'), pg_temp.test_id('scalar_item'), pg_temp.test_id('model'), pg_temp.test_id('type_short_text'));
    INSERT INTO content.content_root(content_revision_id, root_value_id)
    VALUES (pg_temp.test_id('cross_root_revision'), pg_temp.test_id('title_value'))
$case$);
SELECT pg_temp.expect_failure('wrong root type', $case$
    INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('wrong_root_revision'), pg_temp.test_id('page_item'), pg_temp.test_id('model'), pg_temp.test_id('type_page'));
    INSERT INTO content.content_root(content_revision_id, root_value_id)
    VALUES (pg_temp.test_id('wrong_root_revision'), pg_temp.test_id('title_value'))
$case$);
SELECT pg_temp.expect_failure('wrong literal kind', $case$
    INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('wrong_literal_revision'), pg_temp.test_id('scalar_item'), pg_temp.test_id('model'), pg_temp.test_id('type_short_text'));
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('wrong_literal_root'), pg_temp.test_id('wrong_literal_revision'), pg_temp.test_id('type_short_text'), pg_temp.test_id('three'));
    INSERT INTO content.content_root(content_revision_id, root_value_id)
    VALUES (pg_temp.test_id('wrong_literal_revision'), pg_temp.test_id('wrong_literal_root'))
$case$);
SELECT pg_temp.expect_failure('property constraint', $case$
    SELECT pg_temp.copy_page('long_property', 'title');
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('long_property_title'), pg_temp.test_id('long_property_revision'), pg_temp.test_id('type_short_text'), pg_temp.test_id('long_title'));
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id('long_property_root'), pg_temp.test_id('property_title'), pg_temp.test_id('long_property_title'))
$case$);
SELECT pg_temp.expect_failure('enumeration membership', $case$
    SELECT pg_temp.copy_page('bad_enum', 'alignment');
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('bad_enum_value'), pg_temp.test_id('bad_enum_revision'), pg_temp.test_id('type_alignment'), pg_temp.test_id('center'));
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id('bad_enum_root'), pg_temp.test_id('property_alignment'), pg_temp.test_id('bad_enum_value'))
$case$);
SELECT pg_temp.expect_failure('containment cycle', $case$
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id('recursive_root'), pg_temp.test_id('property_next'), pg_temp.test_id('recursive_root'))
$case$);
SELECT pg_temp.expect_failure('unreachable value', $case$
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id)
    OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('orphan'), pg_temp.test_id('page_revision'), pg_temp.test_id('type_short_text'), pg_temp.test_id('hello'))
$case$);
SELECT pg_temp.expect_failure('multiple scalar payloads', $case$
    INSERT INTO content.literal_boolean(literal_value_id, value) VALUES (pg_temp.test_id('hello'), true)
$case$);

INSERT INTO content.model_definition(id, code) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('other_model_definition'), 'test_other');
INSERT INTO content.model_version(id, model_definition_id) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('other_model'), pg_temp.test_id('other_model_definition'));
INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('other_object'), pg_temp.test_id('other_model'), 'object', 'object'),
    (pg_temp.test_id('other_text'), pg_temp.test_id('other_model'), 'text', 'text');
INSERT INTO content.model_type(model_version_id, type_definition_id)
SELECT model_version_id, id FROM content.type_definition WHERE model_version_id = pg_temp.test_id('other_model');
SELECT pg_temp.assert_all();

SELECT pg_temp.expect_failure('cross-model property type', $case$
    INSERT INTO content.property_definition(owner_type_id, code, value_type_id)
    VALUES (pg_temp.test_id('other_object'), 'foreign', pg_temp.test_id('type_short_text'))
$case$);
SELECT pg_temp.expect_failure('wrong constraint argument kind', $case$
    INSERT INTO content.type_constraint(type_definition_id, constraint_code, argument_value_id) VALUES (pg_temp.test_id('other_text'), 'min_length', pg_temp.test_id('true'))
$case$);
SELECT pg_temp.expect_failure('empty enumeration', $case$
    INSERT INTO content.type_enumeration(type_definition_id) VALUES (pg_temp.test_id('other_text'))
$case$);
SELECT pg_temp.expect_failure('duplicate enumeration values', $case$
    SELECT pg_temp.make_literal('left_duplicate', 'text', 'left');
    INSERT INTO content.type_enumeration(type_definition_id) VALUES (pg_temp.test_id('other_text'));
    INSERT INTO content.enumeration_item(type_definition_id, literal_value_id, position) VALUES
        (pg_temp.test_id('other_text'), pg_temp.test_id('left'), 0),
        (pg_temp.test_id('other_text'), pg_temp.test_id('left_duplicate'), 1)
$case$);

SELECT pg_temp.make_literal('unused', 'text', 'Unused');
SELECT pg_temp.expect_failure('unused literals cannot be deleted', $case$
    DELETE FROM content.literal_value WHERE id = pg_temp.test_id('unused')
$case$);

INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id) OVERRIDING SYSTEM VALUE
VALUES (pg_temp.test_id('block_value'), pg_temp.test_id('page_revision'), pg_temp.test_id('type_short_text'), pg_temp.test_id('hello'));

INSERT INTO content.design_node(id, digest, kind, height, child_count) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('form_root'), sha256('form'), 'object', 1, 1),
    (pg_temp.test_id('empty_list'), sha256('list'), 'array', 0, 0),
    (pg_temp.test_id('layout_root'), sha256('layout'), 'object', 1, 2);
INSERT INTO content.design_node(id, digest, kind, height, child_count, data_value_id) OVERRIDING SYSTEM VALUE
VALUES (pg_temp.test_id('block_ref'), sha256('value'), 'value', 0, 0, pg_temp.test_id('block_value'));
INSERT INTO content.design_node(id, digest, kind, height, child_count, source_revision_id) OVERRIDING SYSTEM VALUE
VALUES (pg_temp.test_id('area_ref'), sha256('source'), 'source', 0, 0, pg_temp.test_id('scalar_revision'));
INSERT INTO content.design_edge(parent_id, position, member_name, child_id) VALUES
    (pg_temp.test_id('form_root'), 0, 'types', pg_temp.test_id('empty_list')),
    (pg_temp.test_id('layout_root'), 0, 'contentValueId', pg_temp.test_id('block_ref')),
    (pg_temp.test_id('layout_root'), 1, 'sourceRevisionId', pg_temp.test_id('area_ref'));
INSERT INTO content.model_design(model_version_id, root_node_id) VALUES
    (pg_temp.test_id('model'), pg_temp.test_id('form_root'));
INSERT INTO content.revision_layout(content_revision_id, root_node_id, shared_type, name) VALUES
    (pg_temp.test_id('scalar_revision'), pg_temp.test_id('form_root'), 'menu', 'Menu');
INSERT INTO content.revision_layout(content_revision_id, root_node_id) VALUES
    (pg_temp.test_id('page_revision'), pg_temp.test_id('layout_root'));

SELECT pg_temp.expect_failure('design nodes cannot gain new positions', $case$
    INSERT INTO content.design_edge(parent_id, position, member_name, child_id)
    VALUES (pg_temp.test_id('form_root'), 1, 'editors', pg_temp.test_id('empty_list'))
$case$);
SELECT pg_temp.expect_failure('design nodes reject a cycle', $case$
    INSERT INTO content.design_edge(parent_id, position, member_name, child_id)
    VALUES (pg_temp.test_id('layout_root'), 0, 'cycle', pg_temp.test_id('layout_root'))
$case$);
SELECT pg_temp.expect_failure('design nodes require all declared edges', $case$
    INSERT INTO content.design_node(digest, kind, height, child_count)
    VALUES (sha256('missing'), 'object', 1, 1)
$case$);
SELECT pg_temp.expect_failure('layouts reject direct values of other items', $case$
    INSERT INTO content.revision_layout(content_revision_id, root_node_id)
    VALUES (pg_temp.test_id('recursive_revision'), pg_temp.test_id('layout_root'))
$case$);

INSERT INTO content.model_definition(id, code) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('widget_definition'), 'ordy_widget_poll'),
    (pg_temp.test_id('placement_definition'), 'ordy_page_widget_' || pg_temp.test_id('widget_model'));
INSERT INTO content.model_version(id, model_definition_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('widget_model'), pg_temp.test_id('widget_definition')),
    (pg_temp.test_id('placement_model'), pg_temp.test_id('placement_definition'));
INSERT INTO content.design_node(id, digest, kind, height, child_count) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('widget_design'), sha256('widget-design'), 'object', 2, 1),
    (pg_temp.test_id('placement_design'), sha256('page-design'), 'object', 2, 1);
INSERT INTO content.design_edge(parent_id, position, member_name, child_id) VALUES
    (pg_temp.test_id('widget_design'), 0, 'widget', pg_temp.test_id('form_root')),
    (pg_temp.test_id('placement_design'), 0, 'page', pg_temp.test_id('form_root'));
INSERT INTO content.model_design(model_version_id, root_node_id) VALUES
    (pg_temp.test_id('widget_model'), pg_temp.test_id('widget_design')),
    (pg_temp.test_id('placement_model'), pg_temp.test_id('placement_design'));

INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('poll_type'), pg_temp.test_id('widget_model'), 'poll', 'object'),
    (pg_temp.test_id('poll_text'), pg_temp.test_id('widget_model'), 'question', 'text'),
    (pg_temp.test_id('placement_type'), pg_temp.test_id('placement_model'), 'widget_' || pg_temp.test_id('widget_model'), 'object'),
    (pg_temp.test_id('slot_type'), pg_temp.test_id('placement_model'), 'widget_' || pg_temp.test_id('widget_model') || '_', 'object'),
    (pg_temp.test_id('slot_text'), pg_temp.test_id('placement_model'), 'question', 'text');
INSERT INTO content.model_type(model_version_id, type_definition_id)
SELECT model_version_id, id FROM content.type_definition WHERE model_version_id IN (pg_temp.test_id('widget_model'), pg_temp.test_id('placement_model'));
INSERT INTO content.property_definition(id, owner_type_id, code, value_type_id, is_required) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('poll_question'), pg_temp.test_id('poll_type'), 'question', pg_temp.test_id('poll_text'), true),
    (pg_temp.test_id('slot_question'), pg_temp.test_id('slot_type'), 'question', pg_temp.test_id('slot_text'), true),
    (pg_temp.test_id('poll_slot'), pg_temp.test_id('placement_type'), 'poll', pg_temp.test_id('slot_type'), true);
INSERT INTO content.content_item(id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('widget_item')), (pg_temp.test_id('placement_item'));
INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('widget_rev'), pg_temp.test_id('widget_item'), pg_temp.test_id('widget_model'), pg_temp.test_id('poll_type')),
    (pg_temp.test_id('placement_rev'), pg_temp.test_id('placement_item'), pg_temp.test_id('placement_model'), pg_temp.test_id('placement_type'));
INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('widget_value'), pg_temp.test_id('widget_rev'), pg_temp.test_id('poll_type'), NULL),
    (pg_temp.test_id('poll_value'), pg_temp.test_id('widget_rev'), pg_temp.test_id('poll_text'), pg_temp.test_id('hello')),
    (pg_temp.test_id('placement_value'), pg_temp.test_id('placement_rev'), pg_temp.test_id('placement_type'), NULL),
    (pg_temp.test_id('slot_value'), pg_temp.test_id('placement_rev'), pg_temp.test_id('slot_type'), NULL);
INSERT INTO content.content_root(content_revision_id, root_value_id) VALUES
    (pg_temp.test_id('widget_rev'), pg_temp.test_id('widget_value')),
    (pg_temp.test_id('placement_rev'), pg_temp.test_id('placement_value'));
INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id) VALUES
    (pg_temp.test_id('widget_value'), pg_temp.test_id('poll_question'), pg_temp.test_id('poll_value')),
    (pg_temp.test_id('placement_value'), pg_temp.test_id('poll_slot'), pg_temp.test_id('slot_value'));
INSERT INTO content.static_instance(content_revision_id) VALUES
    (pg_temp.test_id('widget_rev')), (pg_temp.test_id('placement_rev')), (pg_temp.test_id('scalar_revision'));
INSERT INTO content.content_activation(content_item_id, content_revision_id)
VALUES (pg_temp.test_id('widget_item'), pg_temp.test_id('widget_rev'));
INSERT INTO content.instance_reference(data_value_id, target_content_item_id)
VALUES (pg_temp.test_id('slot_value'), pg_temp.test_id('widget_item'));
SET CONSTRAINTS ALL IMMEDIATE;
SET CONSTRAINTS ALL DEFERRED;

INSERT INTO content.content_activation(content_item_id, content_revision_id)
VALUES (pg_temp.test_id('placement_item'), pg_temp.test_id('placement_rev'));
INSERT INTO content.model_definition(id, code) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('site_definition'), 'ordy_site_news');
INSERT INTO content.model_version(id, model_definition_id) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('site_model'), pg_temp.test_id('site_definition'));
INSERT INTO content.design_node(id, digest, kind, height, child_count) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('site_design'), sha256('site-design'), 'object', 2, 1);
INSERT INTO content.design_edge(parent_id, position, member_name, child_id) VALUES
    (pg_temp.test_id('site_design'), 0, 'site', pg_temp.test_id('form_root'));
INSERT INTO content.model_design(model_version_id, root_node_id) VALUES (pg_temp.test_id('site_model'), pg_temp.test_id('site_design'));
INSERT INTO content.type_definition(id, model_version_id, code, value_kind_code) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('site_type'), pg_temp.test_id('site_model'), 'news', 'object'),
    (pg_temp.test_id('site_page_type'), pg_temp.test_id('site_model'), 'page_' || pg_temp.test_id('placement_model'), 'object');
INSERT INTO content.model_type(model_version_id, type_definition_id)
SELECT model_version_id, id FROM content.type_definition WHERE model_version_id = pg_temp.test_id('site_model');
INSERT INTO content.property_definition(id, owner_type_id, code, value_type_id, is_required) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('site_home'), pg_temp.test_id('site_type'), 'home', pg_temp.test_id('site_page_type'), true);
INSERT INTO content.content_item(id) OVERRIDING SYSTEM VALUE VALUES (pg_temp.test_id('site_item'));
INSERT INTO content.content_revision(id, content_item_id, model_version_id, type_definition_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('site_revision'), pg_temp.test_id('site_item'), pg_temp.test_id('site_model'), pg_temp.test_id('site_type'));
INSERT INTO content.data_value(id, content_revision_id, type_definition_id) OVERRIDING SYSTEM VALUE VALUES
    (pg_temp.test_id('site_value'), pg_temp.test_id('site_revision'), pg_temp.test_id('site_type')),
    (pg_temp.test_id('home_value'), pg_temp.test_id('site_revision'), pg_temp.test_id('site_page_type'));
INSERT INTO content.content_root(content_revision_id, root_value_id) VALUES (pg_temp.test_id('site_revision'), pg_temp.test_id('site_value'));
INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id) VALUES
    (pg_temp.test_id('site_value'), pg_temp.test_id('site_home'), pg_temp.test_id('home_value'));
INSERT INTO content.instance_reference(data_value_id, target_content_item_id)
VALUES (pg_temp.test_id('home_value'), pg_temp.test_id('placement_item'));
INSERT INTO content.static_instance(content_revision_id) VALUES (pg_temp.test_id('site_revision'));
INSERT INTO content.content_removal(content_item_id) VALUES (pg_temp.test_id('site_item'));
SET CONSTRAINTS ALL IMMEDIATE;
SET CONSTRAINTS ALL DEFERRED;

SELECT pg_temp.expect_failure('only one static marker per revision', $case$
    INSERT INTO content.static_instance(content_revision_id) VALUES (pg_temp.test_id('site_revision'))
$case$, '23505');
SELECT pg_temp.expect_failure('only one removal per item', $case$
    INSERT INTO content.content_removal(content_item_id) VALUES (pg_temp.test_id('site_item'))
$case$, '23505');
SELECT pg_temp.expect_failure('removed items cannot be reference targets', $case$
    INSERT INTO content.content_removal(content_item_id) VALUES (pg_temp.test_id('placement_item'));
    INSERT INTO content.instance_reference(data_value_id, target_content_item_id)
    VALUES (pg_temp.test_id('home_value'), pg_temp.test_id('placement_item'))
$case$);
SELECT pg_temp.expect_failure('widget reference rejects mismatched root projection', $case$
    INSERT INTO content.instance_reference(data_value_id, target_content_item_id)
    VALUES (pg_temp.test_id('placement_value'), pg_temp.test_id('widget_item'))
$case$);
SELECT pg_temp.expect_failure('widget reference rejects unpublished targets', $case$
    INSERT INTO content.content_activation(content_item_id, content_revision_id) VALUES (pg_temp.test_id('widget_item'), NULL);
    INSERT INTO content.instance_reference(data_value_id, target_content_item_id)
    VALUES (pg_temp.test_id('slot_value'), pg_temp.test_id('widget_item'))
$case$);
SELECT pg_temp.expect_failure('widget reference rejects local values', $case$
    INSERT INTO content.data_value(id, content_revision_id, type_definition_id, literal_value_id) OVERRIDING SYSTEM VALUE VALUES
        (pg_temp.test_id('local_value'), pg_temp.test_id('placement_rev'), pg_temp.test_id('slot_text'), pg_temp.test_id('world'));
    INSERT INTO content.object_member(object_value_id, property_definition_id, member_value_id)
    VALUES (pg_temp.test_id('slot_value'), pg_temp.test_id('slot_question'), pg_temp.test_id('local_value'))
$case$);

INSERT INTO content.model_activation(model_definition_id, model_version_id)
VALUES (pg_temp.test_id('model_definition'), pg_temp.test_id('model'));
INSERT INTO content.content_activation(content_item_id, content_revision_id)
VALUES (pg_temp.test_id('page_item'), pg_temp.test_id('page_revision'));
SET CONSTRAINTS ALL IMMEDIATE;
SET CONSTRAINTS ALL DEFERRED;

DO $$
DECLARE
    v_table text;
    v_column text;
    v_rows bigint;
BEGIN
    FOR v_table IN
        SELECT tablename FROM pg_tables WHERE schemaname = 'content' ORDER BY tablename
    LOOP
        SELECT attname INTO v_column FROM pg_attribute
        WHERE attrelid = format('content.%I', v_table)::regclass AND attnum > 0
            AND NOT attisdropped AND attname <> 'id' AND attgenerated = '' ORDER BY attnum LIMIT 1;
        EXECUTE format('SELECT count(*) FROM content.%I', v_table) INTO v_rows;
        IF v_rows = 0 THEN RAISE EXCEPTION 'Append-only fixture is empty: %', v_table; END IF;
        PERFORM pg_temp.expect_failure(v_table || ' rejects UPDATE',
            format('UPDATE content.%I SET %I = %I WHERE id = (SELECT min(id) FROM content.%I)', v_table, v_column, v_column, v_table));
        PERFORM pg_temp.expect_failure(v_table || ' rejects DELETE',
            format('DELETE FROM content.%I WHERE id = (SELECT min(id) FROM content.%I)', v_table, v_table));
        PERFORM pg_temp.expect_failure(v_table || ' rejects empty UPDATE',
            format('UPDATE content.%I SET %I = %I WHERE false', v_table, v_column, v_column));
        PERFORM pg_temp.expect_failure(v_table || ' rejects empty DELETE',
            format('DELETE FROM content.%I WHERE false', v_table));
    END LOOP;
END;
$$;

SELECT pg_temp.expect_failure('TRUNCATE cannot erase primitive payloads', 'TRUNCATE content.literal_binary CASCADE');

SELECT count(*) AS passed_content_checks FROM content_checks;
SELECT 'content schema checks passed' AS result;
ROLLBACK;
