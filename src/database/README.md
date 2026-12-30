# Content storage

The PostgreSQL 16+ content schema is created by C# EF migrations in `../server/OrdyCMS.Data/Migrations`. `ContentDbContext` and its entity configuration define tables, columns, keys, indexes, checks, defaults, and catalog seeds. Migration history belongs to the separate `content_migrations` schema.

During initial development, schema changes recreate a single `InitialContent` migration from the current entity model. Incremental migrations are used only when requested explicitly. The database is not reset automatically by the scaffold command.

Use a separate reference database for schema edits. `scaffold-dbcontext.ps1` without `-MigrationName`, or `scaffold-dbcontext.sh` without an argument, reverse-engineers its `content` tables and builds the updated model. When the model differs from the snapshot, the command regenerates the single initial migration, including PostgreSQL behavior operations. An unchanged model leaves the migration files intact. A failed scaffold, build, or migration generation restores the previous C# sources, including uncommitted changes.

Apply the regenerated initial migration only to an empty development schema. Stop the application, preserve any data that is needed, and recreate the dependent `media` and `media_migrations` schemas first, followed by `content` and `content_migrations` in the development database before running `update-database.ps1` or `update-database.sh`. Recreating these schemas removes their content and EF history. Do not drop an entire shared database or unrelated schemas. A new migration ID cannot update a database initialized from an earlier baseline in place.

When an incremental migration is explicitly requested, pass its English identifier:

```powershell
./src/misc/scripts/scaffold-dbcontext.ps1 -MigrationName AddContentFeature
```

```bash
bash ./src/misc/scripts/scaffold-dbcontext.sh AddContentFeature
```

Handwritten configuration stays outside generated `Context` and `Entity`. PostgreSQL functions, triggers, and foreign-key deferrability use typed C# migration operations under `OrdyCMS.Data/PostgreSql`; the registered provider generator emits their SQL. Regenerated initial migrations call `ContentInitialBehaviorV1.Up` after creating the tables and seeds, and `Down` before dropping the tables. No external SQL files are required. Reverse engineering does not import function or trigger bodies: update the C# behavior definitions when recreating the development baseline, or add explicit operations for an incremental migration.

Checks, fixed catalog seeds, and supplemental defaults belong to `Model/ContentDbContextConfiguration.cs`; update that configuration when changing those definitions. Scaffolding alone does not import all of them. Catalog extensions append new entries with explicit management of the catalog insert guard. Existing catalog entries remain immutable; application model migrations do not use UpdateData or DeleteData.

## Media storage

`MediaDbContext` has an independent initial EF migration under `../server/OrdyCMS.Data/Media/Migrations`. The update scripts run it after Content. The history schema is `media_migrations`. The Content scaffold command only owns the Content model. When adding Media to an existing current Content database, running the update script initializes the missing Media schema and preserves the existing content. If only the Media baseline changes, preserve the current Content schemas and recreate only the disposable `media` and `media_migrations` schemas. Back up any files and data you need first.

All eleven `media` tables use bigint identity keys. Statement triggers reject UPDATE, DELETE and TRUNCATE. `asset` identifies the public UUID, `blob` describes an immutable file and stores the 32-byte SHA-256 digest of its original bytes, and `revision` stores its name, alternative text and blob reference. `publication` selects a revision or withdraws it. `removal` hides the asset and retains history. `reference` and `reference_kind` connect a content revision to its assets and accepted types. A foreign key references `content.content_revision`. The modules currently share a PostgreSQL database for transactional validation.

`folder` holds a stable public UUID. The latest `folder_revision` defines its name and parent. A `folder_removal` hides an empty folder. The latest `placement` records the file's current folder. A null folder or no placement denotes the root. These records are independent of media revisions and publication. Moving a subtree appends a single folder revision. Folder changes serialize under a PostgreSQL table lock while file placements can run concurrently across different assets.

Back up the configured storage directory together with the database. Start with a new storage directory when testing a disposable database.

## Append-only model

All 36 content tables use `id bigint GENERATED ALWAYS AS IDENTITY` primary keys. Internal identifiers are `bigint`; catalog codes retain unique semantic keys. `model_definition.public_id` and `content_item.public_id` are stable external UUIDs. Identity sequences allow gaps and do not order concurrent commits or servers.

Every application model table accepts INSERT only. Statement triggers reject UPDATE, DELETE, and TRUNCATE, including statements matching no rows. ContentDbContext also rejects tracked Modified and Deleted entities. Migration history in `content_migrations` is infrastructure outside this application model. Recreating owned development schemas is a DDL operation, separate from application writes.

| Area | Tables |
| --- | --- |
| Schema identity/history | `model_definition`, `model_version`, `model_type`, `model_activation` |
| Schema definitions | `value_kind`, `type_definition`, `property_definition`, `array_definition` |
| Constraints | `constraint_definition`, `constraint_applicability`, `type_constraint`, `property_constraint` |
| Enumeration | `type_enumeration`, `enumeration_item` |
| Primitive payloads | `literal_value`, `literal_text`, `literal_integer`, `literal_decimal`, `literal_boolean`, `literal_timestamp`, `literal_uuid`, `literal_binary` |
| Content | `content_item`, `content_revision`, `content_activation`, `data_value`, `content_root`, `object_member`, `array_item` |
| Instance sharing and removal | `static_instance`, `instance_reference`, `content_removal` |
| Forms and layouts | `model_design`, `revision_layout`, `design_node`, `design_edge` |

## Schema versions

`model_definition` is a stable named schema identity. Each `model_version` has a database-assigned consecutive version, transaction creation time, and creation transaction identifier. `model_type` binds the exact immutable type definitions selected by that version. A binding can reuse a type created in an earlier version of the same model. Type codes are unique within the selected schema, and every referenced property or array item type must be included with its exact definition identifier.

`type_definition.model_version_id` records the version that created the definition; it is provenance, not exclusive membership. Properties, constraints, enumerations, and array definitions belong to that immutable type node. Changing a definition creates a new type node and the ancestor definitions whose references change. Unchanged type subgraphs remain shared. Recursive type references are supported; changing a recursive group can require rebuilding the affected group so that its exact version references remain consistent.

Create a model version, its new definitions, and all membership bindings in one transaction. New definition rows can be appended only in that version's creating transaction. Its transaction identifier and transaction start timestamp are both checked, so imported historical transaction identifiers do not reopen saved versions. All schema and content definitions are immutable after commit; there is no mutable draft workspace or publication flag.

The schema authoring API exposes the kind/constraint catalog, creates identities, and appends versions from full snapshots whose references use type codes. It compares the submitted definitions with the selected base and automatically reuses unchanged definitions and literal payloads. Dependency changes propagate to referencing types, including affected recursive groups. A version with no semantic changes adds its version and membership rows without copying type definitions. Editing an older base is supported; `expectedLatestVersion` checks the current history under the model lock and returns 409 for a stale edit. Schema creation and editing do not select the active version or migrate existing content. HTTP contracts are documented in [../server/OrdyCMS.Content/README.md](../server/OrdyCMS.Content/README.md).

Enumeration duplicate checks use native PostgreSQL `GROUP BY (type_definition_id, payload.value)` for each of the seven typed payload tables, combined with `UNION ALL`. Equality therefore follows the stored scalar type: numeric scale, timestamp offsets, UUID case, and binary encodings do not make equal values distinct. Deferred model and literal validation still runs for every registered event, including INSERTs after an earlier constraint flush.

## Content versions and structural sharing

`content_item` is the stable instance identity. Each `content_revision` fixes its own version number, `model_version_id`, root type, creation time, and creation transaction. `content_root` associates it with a root value. A newer revision can select an older complete root without cloning it.

`data_value.content_revision_id` records the revision that created the value. It does not make the value exclusive to that revision. Object and array edges can reference earlier values of the same content item when the exact expected type matches. A new revision can reuse old subtrees, including their literals and edges. Cross-item containment is rejected. Shared areas use explicit links between revisions.

To edit text in one widget, append a literal and value for the new text, append the widget value with its changed edge, and append the affected ancestors up to the new root. Sibling values and their descendants retain their identifiers. Edge rows for a new parent describe its selected children; shared children are not copied. `IContentWriter` and the content revision HTTP endpoint build this changed path from submitted replacements. Callers can also select existing child identifiers through `reuseValueId` when replacing a parent.

New nodes and edges can be inserted only in their origin revision's creating transaction. Deferred validation checks new or same-transaction shared nodes, while previously committed immutable subtrees form validation boundaries. It checks expected types, membership, required properties, scalar payloads, constraints, enumeration values, array positions, reachability, and containment cycles. The graph may be a DAG; content containment cycles are rejected. Complete the transaction before `SET CONSTRAINTS ALL IMMEDIATE`. Subsequent INSERTs are still revalidated, including changes to schemas used by content created in the same transaction.

## Forms, layouts and shared areas

A model version can own a `model_design` root for form tabs, groups, fields, block definitions and named area types. A content revision independently owns a `revision_layout` root for actual placements. A missing root preserves the original schema and material format.

`design_node` holds one typed primitive, a reference, or a container. Ordered `design_edge` rows connect containers to their children. Object edges have unique names, array edges have positions, and both use contiguous zero-based ordering. Child height must be smaller than parent height. A deferred constraint checks each container has its declared child count. The combination of fixed counts, unique positions, bounds checks and insert-only triggers prevents later extension of a saved node. Only a version's creation transaction can attach its root.

The writer computes SHA-256 fingerprints of typed primitives and ordered child fingerprints, batches missing nodes in key order and creates edges only for newly allocated parents. PostgreSQL resolves concurrent inserts through the unique fingerprint index. Reordering two blocks keeps their existing placement and payload nodes. Changed paths acquire new ancestors. A revision that edits only regular fields reuses the whole previous layout root.

A placement's content and settings point to `data_value` by foreign key. These additional roots participate in deferred content validation, including reachability and property constraints. A local area takes its rules from the schema and has independent placements. A shared area has its own `content_item`, revision history, type and name. The referencing layout stores a foreign key to one exact revision of that area. The referenced revision must belong to another item on the same model version. The API derives the source public ID and version from that revision. Activation changes no stored reference.

## Static instances

A `static_instance` row marks one content revision as reusable. Any instance can have this marker. Its regular fields provide the visible content. The marker has no independent name.

Each `instance_reference` links a slot value to a stable item. A page or site can reference a standalone widget. A site can also reference a standalone page containing its own widget references. A reference has no local object fields. The target must have a published static revision matching the exact model version projected into the slot. Both markers and links belong to the creation transaction of their owning revision. A new publication changes the resolved content at all placements while preserving referring revisions.

`content_removal` records logical removal with a unique item key and transaction timestamp. The original revisions and their activation history remain in storage. Removed items cannot be selected as reference targets.

## Active version selection

Append `model_activation(model_definition_id, model_version_id)` or `content_activation(content_item_id, content_revision_id)`. Targets must belong to that stable identity and satisfy integrity checks. A nullable target records deselection. Activation history is immutable; creating a new version does not implicitly activate it.

Read the latest selection by its per-object `sequence`, including deselection events:

```sql
SELECT model_version_id
FROM content.model_activation
WHERE model_definition_id = $1
ORDER BY sequence DESC
LIMIT 1;

SELECT content_revision_id
FROM content.content_activation
WHERE content_item_id = $1
ORDER BY sequence DESC
LIMIT 1;
```

Unique indexes on `(model_definition_id, sequence)` and `(content_item_id, sequence)` support these queries. No row means no selection; a latest row with NULL also means no selection. Do not filter out NULL events before choosing the latest row. Historical content keeps its exact schema and type identifiers when the active schema changes.

## Concurrency

Version and activation numbers are allocated after a transaction-level advisory lock for the stable identity: positive model identifiers and negative content identifiers use separate lock keys. The next number is read from the immutable history under that lock. Competing writes to one identity serialize; unrelated identities can proceed independently. Rollback removes the new version or activation without consuming its logical number; identity sequence gaps remain normal. Current selection is ordered by activation sequence, not identity allocation order or timestamp.

Use READ COMMITTED for the default write workflow. Stronger isolation can return serialization or uniqueness errors and requires retrying the complete transaction. Multi-object writes should acquire locks consistently and retry after deadlocks. Runtime DML roles must not own tables, disable triggers, or execute schema DDL.

Each primitive literal has exactly one typed payload. Supported constraints are `min_length`, `max_length`, `pattern`, `min_items`, `max_items`, `minimum`, `maximum`, and `multiple_of`. Explicit null content values are not part of this model; optional properties are absent edges. Constraint satisfiability, localization, permissions, general cross-item references, and content publication workflows remain outside the current storage contract.

## Verification

Run the SQL scripts under `tests` with `psql -v ON_ERROR_STOP=1` against a disposable database initialized by the current initial migration. They check primitive/composite validation, immutable model tables, schema bindings, version and activation history, shared unchanged values, and preserved historical roots. Test transactions roll back.

`tests/schema-enumeration.sql` adds raw SQL regressions for distinct and duplicate values of all seven scalar kinds. It covers decimal scale, timestamp offsets, UUID case, binary equality, repeated literal identifiers, and equal enumerations belonging to separate types. The content fixture also exercises layout payload reachability, pinned shared references, fixed child counts and cross-item value isolation. The SQL scripts cover graph integrity, version history, enumeration rules, static instance references, logical removal and deferred validation.

The C# integration executables also use real commits and separate EF connections. `OrdyCMS.Content.IntegrationTests` checks saved-version insert protection, structural sharing across committed revisions, application write policy, active version selection, and competing writers. `OrdyCMS.Content.Api.IntegrationTests` checks the content HTTP contract; `OrdyCMS.Schema.Api.IntegrationTests` checks schema authoring, recursive sharing, semantic equality, rollback, concurrency, historical content, and performance fixtures. Set `ORDYCMS_TEST_CONNECTION` before running them. They leave committed fixtures and must use a disposable database.

Keep verification isolated from application databases. The initial down migration drops the complete owned schema and its content.
