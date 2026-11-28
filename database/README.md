# Content storage

`content/001_initial.up.sql` defines the PostgreSQL 16+ content schema. The initial EF migration executes this file inside its transaction. `content/001_initial.down.sql` removes only the owned `content` schema. Migration history belongs to a separate schema.

SQL is the source of truth. Apply reviewed SQL changes to a development database, then reverse-engineer its tables with `Scaffold-DbContext` / `dotnet ef dbcontext scaffold`. Reverse engineering generates the EF model; it does not update a database. Triggers and functions remain in SQL migrations because scaffolding does not reproduce their behavior.

## Relations

| Area | Tables |
| --- | --- |
| Metamodel | `model_version`, `value_kind`, `type_definition`, `property_definition`, `array_definition` |
| Constraints | `constraint_definition`, `constraint_applicability`, `type_constraint`, `property_constraint` |
| Enumeration | `type_enumeration`, `enumeration_item` |
| Primitive payloads | `literal_value`, `literal_text`, `literal_integer`, `literal_decimal`, `literal_boolean`, `literal_timestamp`, `literal_uuid`, `literal_binary` |
| Content | `content_item`, `data_value`, `content_root`, `object_member`, `array_item` |

There are 24 tables. A named type belongs to a model version and has one value kind. Object properties reference other types in that version. An array type references its item type. These relations support arbitrary compositions; component, widget, block, and page are user-defined types.

Each primitive is an immutable literal with exactly one matching payload row. Constraint arguments, enumeration options, and scalar content values reference these literals. A text value is PostgreSQL `text`, an integer is `bigint`, a decimal is finite `numeric`, a boolean is `boolean`, a timestamp is finite `timestamptz`, a UUID is `uuid`, and binary content is `bytea`. No universal string or JSON payload column is used. To edit a scalar value, insert a new literal and replace `data_value.literal_value_id`. Unused literals can be deleted through `literal_value`; referenced literals remain protected by foreign keys.

An object member names a property definition and references its value. An array member has a zero-based position and references its value. `content_item` owns its entire value graph; `content_root` associates exactly one root with that item. Deferred validation requires the root at transaction completion. The separate relation removes the required foreign-key insertion cycle, so EF can insert the header, values, and root in one `SaveChanges` transaction. Value instances may be shared within one item as an acyclic graph; sharing between items uses type definitions rather than containment edges.

## Integrity

Create all types and their definitions while the model is a draft, then set `model_version.is_published = true`. Published model versions and definitions are immutable. Content items reference published models. Schema changes use a new model version; migrating existing content to that version is a separate operation.

Foreign keys, primary keys, unique constraints, and checks cover local structure. Deferred constraint triggers validate complete transactions: scalar subtype completeness, model isolation, root and property/item types, required properties, enumeration membership and distinct options, contiguous array positions, supported constraints, reachability, and containment cycles. Use a transaction to assemble an item and `SET CONSTRAINTS ALL IMMEDIATE` to validate it before commit. Required means a member is present; an empty string is allowed unless `min_length` forbids it. Optional properties are absent members. Explicit null values are not part of version 1.

The supported constraints are `min_length`, `max_length`, `pattern`, `min_items`, `max_items`, `minimum`, `maximum`, and `multiple_of`. Length/item arguments are nonnegative integer literals; numeric arguments are decimal literals; `multiple_of` is positive. `pattern` uses PostgreSQL regular expressions. Type and property constraints both apply. The catalog is fixed by migrations; arbitrary application-only rules are not accepted silently.

Writes update a guard revision on the affected model/item row. Concurrent edits to the same aggregate serialize, while different content items can be edited concurrently. Stronger transaction isolation can return serialization errors and requires retrying the complete transaction. Multi-item writes can also encounter ordinary database deadlocks; order aggregate edits consistently and retry the complete transaction after PostgreSQL aborts it. Runtime DML roles must not own tables or disable triggers.

The initial implementation validates an affected model/item for every queued deferred guard event. Large item graphs therefore need measurement before production use; validation batching can be optimized without weakening the invariants. This version does not prove that combinations of constraints are satisfiable, maintain published content revisions, or implement cross-item reference semantics, localization, permissions, or publishing workflows.

## Verification

Run `tests/content.sql` with `psql -v ON_ERROR_STOP=1` after the initial migration. It builds a typed page, an array of field objects, boolean/text enumerations, a recursive type, and all primitive payload kinds. Positive fixtures and negative assertions execute in one transaction and roll back. Tests reject missing/wrong/multiple scalar payloads, mutable literals/published metadata, missing required values, missing/wrong/cross-item roots, wrong property/item types, cross-item/model edges, array gaps/count bounds, enum errors, property constraints, cycles, orphan values, and invalid constraint arguments. It also checks complete-item deletion and unused-literal cleanup.

Keep database verification isolated from application databases. The initial down migration drops the complete owned schema and its content.
