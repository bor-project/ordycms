CREATE SCHEMA content;

CREATE TABLE content.value_kind (
    code varchar(32) PRIMARY KEY,
    is_scalar boolean NOT NULL
);

CREATE TABLE content.model_version (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    code varchar(128) NOT NULL CHECK (code ~ '^[a-z][a-z0-9_]*$'),
    version integer NOT NULL CHECK (version > 0),
    is_published boolean NOT NULL DEFAULT false,
    revision bigint NOT NULL DEFAULT 0 CHECK (revision >= 0),
    UNIQUE (code, version)
);

CREATE TABLE content.type_definition (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    model_version_id uuid NOT NULL REFERENCES content.model_version(id) ON DELETE CASCADE,
    code varchar(128) NOT NULL CHECK (code ~ '^[a-z][a-z0-9_]*$'),
    value_kind_code varchar(32) NOT NULL REFERENCES content.value_kind(code),
    UNIQUE (model_version_id, code)
);

CREATE TABLE content.property_definition (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    owner_type_id uuid NOT NULL REFERENCES content.type_definition(id) ON DELETE CASCADE,
    code varchar(128) NOT NULL CHECK (code ~ '^[a-z][a-z0-9_]*$'),
    value_type_id uuid NOT NULL REFERENCES content.type_definition(id),
    is_required boolean NOT NULL DEFAULT false,
    UNIQUE (owner_type_id, code)
);

CREATE TABLE content.array_definition (
    type_definition_id uuid PRIMARY KEY REFERENCES content.type_definition(id) ON DELETE CASCADE,
    item_type_id uuid NOT NULL REFERENCES content.type_definition(id)
);

CREATE TABLE content.constraint_definition (
    code varchar(32) PRIMARY KEY,
    argument_kind_code varchar(32) NOT NULL REFERENCES content.value_kind(code)
);

CREATE TABLE content.constraint_applicability (
    constraint_code varchar(32) NOT NULL REFERENCES content.constraint_definition(code),
    value_kind_code varchar(32) NOT NULL REFERENCES content.value_kind(code),
    PRIMARY KEY (constraint_code, value_kind_code)
);

CREATE TABLE content.literal_value (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    value_kind_code varchar(32) NOT NULL REFERENCES content.value_kind(code),
    CHECK (value_kind_code IN ('text', 'integer', 'decimal', 'boolean', 'timestamp', 'uuid', 'binary'))
);

CREATE TABLE content.literal_text (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value text NOT NULL
);

CREATE TABLE content.literal_integer (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value bigint NOT NULL
);

CREATE TABLE content.literal_decimal (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value numeric NOT NULL CHECK (value::text NOT IN ('NaN', 'Infinity', '-Infinity'))
);

CREATE TABLE content.literal_boolean (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value boolean NOT NULL
);

CREATE TABLE content.literal_timestamp (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value timestamp with time zone NOT NULL CHECK (isfinite(value))
);

CREATE TABLE content.literal_uuid (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value uuid NOT NULL
);

CREATE TABLE content.literal_binary (
    literal_value_id uuid PRIMARY KEY REFERENCES content.literal_value(id) ON DELETE CASCADE,
    value bytea NOT NULL
);

CREATE TABLE content.type_constraint (
    type_definition_id uuid NOT NULL REFERENCES content.type_definition(id) ON DELETE CASCADE,
    constraint_code varchar(32) NOT NULL REFERENCES content.constraint_definition(code),
    argument_value_id uuid NOT NULL REFERENCES content.literal_value(id),
    PRIMARY KEY (type_definition_id, constraint_code)
);

CREATE TABLE content.property_constraint (
    property_definition_id uuid NOT NULL REFERENCES content.property_definition(id) ON DELETE CASCADE,
    constraint_code varchar(32) NOT NULL REFERENCES content.constraint_definition(code),
    argument_value_id uuid NOT NULL REFERENCES content.literal_value(id),
    PRIMARY KEY (property_definition_id, constraint_code)
);

CREATE TABLE content.type_enumeration (
    type_definition_id uuid PRIMARY KEY REFERENCES content.type_definition(id) ON DELETE CASCADE
);

CREATE TABLE content.enumeration_item (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    type_definition_id uuid NOT NULL REFERENCES content.type_enumeration(type_definition_id) ON DELETE CASCADE,
    literal_value_id uuid NOT NULL REFERENCES content.literal_value(id),
    position integer NOT NULL CHECK (position >= 0),
    UNIQUE (type_definition_id, position),
    UNIQUE (type_definition_id, literal_value_id)
);

CREATE TABLE content.content_item (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    type_definition_id uuid NOT NULL REFERENCES content.type_definition(id),
    revision bigint NOT NULL DEFAULT 0 CHECK (revision >= 0)
);

CREATE TABLE content.data_value (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    content_item_id uuid NOT NULL REFERENCES content.content_item(id) ON DELETE CASCADE,
    type_definition_id uuid NOT NULL REFERENCES content.type_definition(id),
    literal_value_id uuid REFERENCES content.literal_value(id)
);

CREATE TABLE content.content_root (
    content_item_id uuid PRIMARY KEY REFERENCES content.content_item(id) ON DELETE CASCADE,
    root_value_id uuid NOT NULL UNIQUE REFERENCES content.data_value(id) DEFERRABLE INITIALLY DEFERRED
);

CREATE TABLE content.object_member (
    object_value_id uuid NOT NULL REFERENCES content.data_value(id) ON DELETE CASCADE,
    property_definition_id uuid NOT NULL REFERENCES content.property_definition(id),
    member_value_id uuid NOT NULL REFERENCES content.data_value(id) DEFERRABLE INITIALLY DEFERRED,
    PRIMARY KEY (object_value_id, property_definition_id)
);

CREATE TABLE content.array_item (
    array_value_id uuid NOT NULL REFERENCES content.data_value(id) ON DELETE CASCADE,
    position integer NOT NULL CHECK (position >= 0),
    item_value_id uuid NOT NULL REFERENCES content.data_value(id) DEFERRABLE INITIALLY DEFERRED,
    PRIMARY KEY (array_value_id, position)
);

CREATE INDEX property_definition_value_type_idx ON content.property_definition(value_type_id);
CREATE INDEX array_definition_item_type_idx ON content.array_definition(item_type_id);
CREATE INDEX type_definition_kind_idx ON content.type_definition(value_kind_code);
CREATE INDEX type_constraint_argument_idx ON content.type_constraint(argument_value_id);
CREATE INDEX property_constraint_argument_idx ON content.property_constraint(argument_value_id);
CREATE INDEX enumeration_item_literal_idx ON content.enumeration_item(literal_value_id);
CREATE INDEX content_item_type_idx ON content.content_item(type_definition_id);
CREATE INDEX data_value_content_item_idx ON content.data_value(content_item_id);
CREATE INDEX data_value_type_idx ON content.data_value(type_definition_id);
CREATE INDEX data_value_literal_idx ON content.data_value(literal_value_id);
CREATE INDEX object_member_property_idx ON content.object_member(property_definition_id);
CREATE INDEX object_member_value_idx ON content.object_member(member_value_id);
CREATE INDEX array_item_value_idx ON content.array_item(item_value_id);

INSERT INTO content.value_kind(code, is_scalar) VALUES
    ('text', true), ('integer', true), ('decimal', true), ('boolean', true),
    ('timestamp', true), ('uuid', true), ('binary', true), ('object', false), ('array', false);

INSERT INTO content.constraint_definition(code, argument_kind_code) VALUES
    ('min_length', 'integer'), ('max_length', 'integer'), ('pattern', 'text'),
    ('min_items', 'integer'), ('max_items', 'integer'),
    ('minimum', 'decimal'), ('maximum', 'decimal'), ('multiple_of', 'decimal');

INSERT INTO content.constraint_applicability(constraint_code, value_kind_code) VALUES
    ('min_length', 'text'), ('max_length', 'text'), ('pattern', 'text'),
    ('min_items', 'array'), ('max_items', 'array'),
    ('minimum', 'integer'), ('minimum', 'decimal'),
    ('maximum', 'integer'), ('maximum', 'decimal'),
    ('multiple_of', 'integer'), ('multiple_of', 'decimal');

CREATE FUNCTION content.reject_catalog_change() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
BEGIN
    RAISE EXCEPTION 'Built-in value and constraint catalogs are immutable.' USING ERRCODE = '23514';
END;
$$;

CREATE TRIGGER value_kind_immutable BEFORE INSERT OR UPDATE OR DELETE ON content.value_kind
    FOR EACH ROW EXECUTE FUNCTION content.reject_catalog_change();
CREATE TRIGGER constraint_definition_immutable BEFORE INSERT OR UPDATE OR DELETE ON content.constraint_definition
    FOR EACH ROW EXECUTE FUNCTION content.reject_catalog_change();
CREATE TRIGGER constraint_applicability_immutable BEFORE INSERT OR UPDATE OR DELETE ON content.constraint_applicability
    FOR EACH ROW EXECUTE FUNCTION content.reject_catalog_change();

CREATE FUNCTION content.guard_model_version() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.is_published THEN
            RAISE EXCEPTION 'Published model versions are immutable.' USING ERRCODE = '23514';
        END IF;
        RETURN OLD;
    END IF;
    IF TG_OP = 'UPDATE' THEN
        IF NEW.id <> OLD.id OR OLD.is_published THEN
            RAISE EXCEPTION 'Published model versions and model identifiers are immutable.' USING ERRCODE = '23514';
        END IF;
        NEW.revision := OLD.revision + 1;
    ELSE
        NEW.revision := 0;
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER model_version_guard BEFORE INSERT OR UPDATE OR DELETE ON content.model_version
    FOR EACH ROW EXECUTE FUNCTION content.guard_model_version();

CREATE FUNCTION content.lock_model_for_edit(p_model_id uuid) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
DECLARE
    v_published boolean;
BEGIN
    SELECT is_published INTO v_published FROM content.model_version WHERE id = p_model_id FOR UPDATE;
    IF NOT FOUND THEN
        RETURN;
    END IF;
    IF v_published THEN
        RAISE EXCEPTION 'Published model versions are immutable.' USING ERRCODE = '23514';
    END IF;
    UPDATE content.model_version SET revision = revision + 1 WHERE id = p_model_id;
END;
$$;

CREATE FUNCTION content.guard_metadata() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
DECLARE
    v_old_model uuid;
    v_new_model uuid;
    v_model uuid;
    v_old_type uuid;
    v_new_type uuid;
BEGIN
    IF TG_TABLE_NAME = 'type_definition' THEN
        IF TG_OP <> 'INSERT' THEN v_old_model := OLD.model_version_id; END IF;
        IF TG_OP <> 'DELETE' THEN v_new_model := NEW.model_version_id; END IF;
    ELSIF TG_TABLE_NAME = 'property_definition' THEN
        IF TG_OP <> 'INSERT' THEN v_old_type := OLD.owner_type_id; END IF;
        IF TG_OP <> 'DELETE' THEN v_new_type := NEW.owner_type_id; END IF;
    ELSIF TG_TABLE_NAME = 'property_constraint' THEN
        IF TG_OP <> 'INSERT' THEN
            SELECT owner_type_id INTO v_old_type FROM content.property_definition WHERE id = OLD.property_definition_id;
        END IF;
        IF TG_OP <> 'DELETE' THEN
            SELECT owner_type_id INTO v_new_type FROM content.property_definition WHERE id = NEW.property_definition_id;
        END IF;
    ELSE
        IF TG_OP <> 'INSERT' THEN v_old_type := OLD.type_definition_id; END IF;
        IF TG_OP <> 'DELETE' THEN v_new_type := NEW.type_definition_id; END IF;
    END IF;
    IF v_old_type IS NOT NULL THEN
        SELECT model_version_id INTO v_old_model FROM content.type_definition WHERE id = v_old_type;
    END IF;
    IF v_new_type IS NOT NULL THEN
        SELECT model_version_id INTO v_new_model FROM content.type_definition WHERE id = v_new_type;
    END IF;
    FOR v_model IN SELECT DISTINCT x FROM unnest(ARRAY[v_old_model, v_new_model]) AS u(x) WHERE x IS NOT NULL ORDER BY x LOOP
        PERFORM content.lock_model_for_edit(v_model);
    END LOOP;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER type_definition_guard BEFORE INSERT OR UPDATE OR DELETE ON content.type_definition
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();
CREATE TRIGGER property_definition_guard BEFORE INSERT OR UPDATE OR DELETE ON content.property_definition
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();
CREATE TRIGGER array_definition_guard BEFORE INSERT OR UPDATE OR DELETE ON content.array_definition
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();
CREATE TRIGGER type_constraint_guard BEFORE INSERT OR UPDATE OR DELETE ON content.type_constraint
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();
CREATE TRIGGER property_constraint_guard BEFORE INSERT OR UPDATE OR DELETE ON content.property_constraint
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();
CREATE TRIGGER type_enumeration_guard BEFORE INSERT OR UPDATE OR DELETE ON content.type_enumeration
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();
CREATE TRIGGER enumeration_item_guard BEFORE INSERT OR UPDATE OR DELETE ON content.enumeration_item
    FOR EACH ROW EXECUTE FUNCTION content.guard_metadata();

CREATE FUNCTION content.guard_literal() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        RAISE EXCEPTION 'Literals are immutable; replace the literal reference.' USING ERRCODE = '23514';
    END IF;
    IF TG_OP = 'DELETE' AND TG_TABLE_NAME <> 'literal_value' THEN
        IF EXISTS (SELECT 1 FROM content.literal_value WHERE id = OLD.literal_value_id) THEN
            RAISE EXCEPTION 'Delete an unused literal through literal_value.' USING ERRCODE = '23514';
        END IF;
    END IF;
    RETURN OLD;
END;
$$;

CREATE TRIGGER literal_value_immutable BEFORE UPDATE ON content.literal_value
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_text_immutable BEFORE UPDATE OR DELETE ON content.literal_text
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_integer_immutable BEFORE UPDATE OR DELETE ON content.literal_integer
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_decimal_immutable BEFORE UPDATE OR DELETE ON content.literal_decimal
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_boolean_immutable BEFORE UPDATE OR DELETE ON content.literal_boolean
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_timestamp_immutable BEFORE UPDATE OR DELETE ON content.literal_timestamp
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_uuid_immutable BEFORE UPDATE OR DELETE ON content.literal_uuid
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();
CREATE TRIGGER literal_binary_immutable BEFORE UPDATE OR DELETE ON content.literal_binary
    FOR EACH ROW EXECUTE FUNCTION content.guard_literal();

CREATE FUNCTION content.assert_literal(p_literal_id uuid) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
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
$$;

CREATE FUNCTION content.check_literal() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
DECLARE
    v_literal_id uuid;
BEGIN
    IF TG_TABLE_NAME = 'literal_value' THEN
        IF TG_OP = 'DELETE' THEN v_literal_id := OLD.id; ELSE v_literal_id := NEW.id; END IF;
    ELSE
        IF TG_OP = 'DELETE' THEN v_literal_id := OLD.literal_value_id; ELSE v_literal_id := NEW.literal_value_id; END IF;
    END IF;
    PERFORM content.assert_literal(v_literal_id);
    RETURN NULL;
END;
$$;

CREATE CONSTRAINT TRIGGER literal_value_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_value
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_text_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_text
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_integer_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_integer
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_decimal_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_decimal
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_boolean_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_boolean
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_timestamp_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_timestamp
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_uuid_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_uuid
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();
CREATE CONSTRAINT TRIGGER literal_binary_validity AFTER INSERT OR UPDATE OR DELETE ON content.literal_binary
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_literal();

CREATE FUNCTION content.literal_equals(p_left uuid, p_right uuid) RETURNS boolean
LANGUAGE sql STABLE SET search_path = pg_catalog, content AS $$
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
$$;

CREATE FUNCTION content.assert_constraint_configuration(p_code text, p_argument uuid, p_kind text) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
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
$$;

CREATE FUNCTION content.assert_model(p_model_id uuid) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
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
        SELECT 1 FROM content.property_definition p
        JOIN content.type_definition owner ON owner.id = p.owner_type_id
        JOIN content.type_definition value_type ON value_type.id = p.value_type_id
        WHERE owner.model_version_id = p_model_id AND (owner.value_kind_code <> 'object' OR owner.model_version_id <> value_type.model_version_id)
    ) OR EXISTS (
        SELECT 1 FROM content.array_definition a
        JOIN content.type_definition owner ON owner.id = a.type_definition_id
        JOIN content.type_definition item_type ON item_type.id = a.item_type_id
        WHERE owner.model_version_id = p_model_id AND (owner.value_kind_code <> 'array' OR owner.model_version_id <> item_type.model_version_id)
    ) THEN
        RAISE EXCEPTION 'Composite definitions require compatible types from the same model version.' USING ERRCODE = '23514';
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
        SELECT 1 FROM content.enumeration_item a
        JOIN content.enumeration_item b ON a.type_definition_id = b.type_definition_id AND a.id < b.id
        JOIN content.type_definition t ON t.id = a.type_definition_id
        WHERE t.model_version_id = p_model_id AND content.literal_equals(a.literal_value_id, b.literal_value_id)
    ) THEN
        RAISE EXCEPTION 'Enumerations require distinct scalar values matching their type.' USING ERRCODE = '23514';
    END IF;
END;
$$;

CREATE FUNCTION content.guard_content_item() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF NEW.id <> OLD.id THEN
            RAISE EXCEPTION 'Content item identifiers are immutable.' USING ERRCODE = '23514';
        END IF;
        NEW.revision := OLD.revision + 1;
    ELSE
        NEW.revision := 0;
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER content_item_guard BEFORE INSERT OR UPDATE ON content.content_item
    FOR EACH ROW EXECUTE FUNCTION content.guard_content_item();

CREATE FUNCTION content.guard_content_graph() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
DECLARE
    v_old_item uuid;
    v_new_item uuid;
    v_old_value uuid;
    v_new_value uuid;
    v_item uuid;
BEGIN
    IF TG_TABLE_NAME = 'content_root' THEN
        IF TG_OP <> 'INSERT' THEN v_old_item := OLD.content_item_id; END IF;
        IF TG_OP <> 'DELETE' THEN v_new_item := NEW.content_item_id; END IF;
    ELSIF TG_TABLE_NAME = 'data_value' THEN
        IF TG_OP = 'UPDATE' AND (OLD.id <> NEW.id OR OLD.content_item_id <> NEW.content_item_id) THEN
            RAISE EXCEPTION 'Value identifiers and content ownership are immutable.' USING ERRCODE = '23514';
        END IF;
        IF TG_OP <> 'INSERT' THEN v_old_item := OLD.content_item_id; END IF;
        IF TG_OP <> 'DELETE' THEN v_new_item := NEW.content_item_id; END IF;
    ELSE
        IF TG_TABLE_NAME = 'object_member' THEN
            IF TG_OP <> 'INSERT' THEN v_old_value := OLD.object_value_id; END IF;
            IF TG_OP <> 'DELETE' THEN v_new_value := NEW.object_value_id; END IF;
        ELSE
            IF TG_OP <> 'INSERT' THEN v_old_value := OLD.array_value_id; END IF;
            IF TG_OP <> 'DELETE' THEN v_new_value := NEW.array_value_id; END IF;
        END IF;
        SELECT content_item_id INTO v_old_item FROM content.data_value WHERE id = v_old_value;
        SELECT content_item_id INTO v_new_item FROM content.data_value WHERE id = v_new_value;
    END IF;
    FOR v_item IN SELECT DISTINCT x FROM unnest(ARRAY[v_old_item, v_new_item]) AS u(x) WHERE x IS NOT NULL ORDER BY x LOOP
        UPDATE content.content_item SET revision = revision + 1 WHERE id = v_item;
    END LOOP;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER content_root_guard BEFORE INSERT OR UPDATE OR DELETE ON content.content_root
    FOR EACH ROW EXECUTE FUNCTION content.guard_content_graph();
CREATE TRIGGER data_value_guard BEFORE INSERT OR UPDATE OR DELETE ON content.data_value
    FOR EACH ROW EXECUTE FUNCTION content.guard_content_graph();
CREATE TRIGGER object_member_guard BEFORE INSERT OR UPDATE OR DELETE ON content.object_member
    FOR EACH ROW EXECUTE FUNCTION content.guard_content_graph();
CREATE TRIGGER array_item_guard BEFORE INSERT OR UPDATE OR DELETE ON content.array_item
    FOR EACH ROW EXECUTE FUNCTION content.guard_content_graph();

CREATE FUNCTION content.value_satisfies_constraint(p_value_id uuid, p_code text, p_argument uuid) RETURNS boolean
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, content AS $$
DECLARE
    v_literal uuid;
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
$$;

CREATE FUNCTION content.assert_content_item(p_item_id uuid) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
DECLARE
    v_item content.content_item%ROWTYPE;
    v_model uuid;
    v_root uuid;
    v_published boolean;
    v_constraint record;
BEGIN
    SELECT * INTO v_item FROM content.content_item WHERE id = p_item_id;
    IF NOT FOUND THEN RETURN; END IF;
    SELECT t.model_version_id, m.is_published INTO v_model, v_published
    FROM content.type_definition t JOIN content.model_version m ON m.id = t.model_version_id WHERE t.id = v_item.type_definition_id;
    IF NOT v_published THEN
        RAISE EXCEPTION 'Content items require a published model version.' USING ERRCODE = '23514';
    END IF;
    SELECT root_value_id INTO v_root FROM content.content_root WHERE content_item_id = p_item_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Content items require exactly one root.' USING ERRCODE = '23514';
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM content.data_value WHERE id = v_root AND content_item_id = p_item_id AND type_definition_id = v_item.type_definition_id
    ) THEN
        RAISE EXCEPTION 'The root value must belong to the content item and match its type.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (
        SELECT 1 FROM content.data_value d
        JOIN content.type_definition t ON t.id = d.type_definition_id
        JOIN content.value_kind k ON k.code = t.value_kind_code
        LEFT JOIN content.literal_value l ON l.id = d.literal_value_id
        WHERE d.content_item_id = p_item_id AND (
            t.model_version_id <> v_model OR
            (k.is_scalar AND (l.id IS NULL OR l.value_kind_code <> t.value_kind_code)) OR
            (NOT k.is_scalar AND l.id IS NOT NULL)
        )
    ) THEN
        RAISE EXCEPTION 'Values require matching model versions and scalar payload kinds.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (
        SELECT 1 FROM content.object_member m
        JOIN content.data_value owner ON owner.id = m.object_value_id
        JOIN content.type_definition owner_type ON owner_type.id = owner.type_definition_id
        JOIN content.property_definition p ON p.id = m.property_definition_id
        JOIN content.data_value child ON child.id = m.member_value_id
        WHERE owner.content_item_id = p_item_id AND (
            owner_type.value_kind_code <> 'object' OR p.owner_type_id <> owner.type_definition_id OR
            child.content_item_id <> p_item_id OR child.type_definition_id <> p.value_type_id
        )
    ) OR EXISTS (
        SELECT 1 FROM content.array_item a
        JOIN content.data_value owner ON owner.id = a.array_value_id
        JOIN content.type_definition owner_type ON owner_type.id = owner.type_definition_id
        LEFT JOIN content.array_definition definition ON definition.type_definition_id = owner_type.id
        JOIN content.data_value child ON child.id = a.item_value_id
        WHERE owner.content_item_id = p_item_id AND (
            owner_type.value_kind_code <> 'array' OR definition.type_definition_id IS NULL OR
            child.content_item_id <> p_item_id OR child.type_definition_id <> definition.item_type_id
        )
    ) THEN
        RAISE EXCEPTION 'Object and array edges require compatible types and content ownership.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (
        SELECT 1 FROM content.data_value d
        JOIN content.property_definition p ON p.owner_type_id = d.type_definition_id AND p.is_required
        WHERE d.content_item_id = p_item_id AND NOT EXISTS (
            SELECT 1 FROM content.object_member m WHERE m.object_value_id = d.id AND m.property_definition_id = p.id
        )
    ) THEN
        RAISE EXCEPTION 'Required object properties must have values.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (
        SELECT 1 FROM content.array_item a JOIN content.data_value d ON d.id = a.array_value_id
        WHERE d.content_item_id = p_item_id GROUP BY a.array_value_id HAVING min(a.position) <> 0 OR max(a.position)::bigint <> count(*) - 1
    ) THEN
        RAISE EXCEPTION 'Array positions must be contiguous and start at zero.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (
        SELECT 1 FROM content.data_value d JOIN content.type_enumeration e ON e.type_definition_id = d.type_definition_id
        WHERE d.content_item_id = p_item_id AND NOT EXISTS (
            SELECT 1 FROM content.enumeration_item i WHERE i.type_definition_id = d.type_definition_id AND content.literal_equals(i.literal_value_id, d.literal_value_id)
        )
    ) THEN
        RAISE EXCEPTION 'The value is not an enumeration option.' USING ERRCODE = '23514';
    END IF;
    FOR v_constraint IN
        SELECT d.id AS value_id, c.constraint_code, c.argument_value_id
        FROM content.data_value d JOIN content.type_constraint c ON c.type_definition_id = d.type_definition_id
        WHERE d.content_item_id = p_item_id
        UNION ALL
        SELECT m.member_value_id, c.constraint_code, c.argument_value_id
        FROM content.object_member m JOIN content.data_value owner ON owner.id = m.object_value_id
        JOIN content.property_constraint c ON c.property_definition_id = m.property_definition_id
        WHERE owner.content_item_id = p_item_id
    LOOP
        IF content.value_satisfies_constraint(v_constraint.value_id, v_constraint.constraint_code, v_constraint.argument_value_id) IS DISTINCT FROM true THEN
            RAISE EXCEPTION 'Value % violates constraint %.', v_constraint.value_id, v_constraint.constraint_code USING ERRCODE = '23514';
        END IF;
    END LOOP;
    IF EXISTS (
        WITH RECURSIVE edges(parent_id, child_id) AS (
            SELECT m.object_value_id, m.member_value_id FROM content.object_member m JOIN content.data_value d ON d.id = m.object_value_id WHERE d.content_item_id = p_item_id
            UNION ALL
            SELECT a.array_value_id, a.item_value_id FROM content.array_item a JOIN content.data_value d ON d.id = a.array_value_id WHERE d.content_item_id = p_item_id
        ), reach(start_id, node_id) AS (
            SELECT parent_id, child_id FROM edges
            UNION
            SELECT r.start_id, e.child_id FROM reach r JOIN edges e ON e.parent_id = r.node_id
        ) SELECT 1 FROM reach WHERE start_id = node_id
    ) THEN
        RAISE EXCEPTION 'Content containment cycles are not allowed.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (
        WITH RECURSIVE edges(parent_id, child_id) AS (
            SELECT m.object_value_id, m.member_value_id FROM content.object_member m JOIN content.data_value d ON d.id = m.object_value_id WHERE d.content_item_id = p_item_id
            UNION ALL
            SELECT a.array_value_id, a.item_value_id FROM content.array_item a JOIN content.data_value d ON d.id = a.array_value_id WHERE d.content_item_id = p_item_id
        ), reachable(id) AS (
            SELECT v_root
            UNION
            SELECT e.child_id FROM reachable r JOIN edges e ON e.parent_id = r.id
        ) SELECT 1 FROM content.data_value d WHERE d.content_item_id = p_item_id AND NOT EXISTS (SELECT 1 FROM reachable r WHERE r.id = d.id)
    ) THEN
        RAISE EXCEPTION 'All content values must be reachable from their root.' USING ERRCODE = '23514';
    END IF;
END;
$$;

CREATE FUNCTION content.check_model_version() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM content.model_version WHERE id = NEW.id) THEN
        PERFORM content.assert_model(NEW.id);
    END IF;
    RETURN NULL;
END;
$$;

CREATE FUNCTION content.check_content_item() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, content AS $$
BEGIN
    PERFORM content.assert_content_item(NEW.id);
    RETURN NULL;
END;
$$;

CREATE CONSTRAINT TRIGGER model_version_validity AFTER INSERT OR UPDATE ON content.model_version
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_model_version();
CREATE CONSTRAINT TRIGGER content_item_validity AFTER INSERT OR UPDATE ON content.content_item
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_content_item();
