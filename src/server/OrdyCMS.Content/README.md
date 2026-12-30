# Content module

`OrdyCMS.Content` provides `IContentReader`, `IContentWriter`, `ISchemaReader`, and `ISchemaWriter` through `AddContentModule`. Contracts contain DTOs and JSON input values, without EF entities or HTTP types. The ASP.NET Core adapter lives in `OrdyCMS.Api/Content`; register it with `AddContentApi`, `UseContentApiLimits`, and `MapContentApi`. PostgreSQL remains the normalized append-only store; the API does not persist JSON documents.

## Type builder

`GET /api/content/field-types` returns the built-in scalar descriptors and DI extensions. Register implementations of `IFieldType` with a distinct kind. The descriptor lists allowed settings. The compiler validates them and supplies the scalar schema. Fields live in the parent blueprint version.

| Operation | Endpoint |
| --- | --- |
| List types with latest and published child IDs | `GET /api/content/blueprints?kind=widget` (also `page`, `site`) |
| Create a type | `POST /api/content/blueprints` |
| Revise a type | `POST /api/content/blueprints/{publicId}/versions` with `baseVersion`, `expectedLatestVersion` and `blueprint` |
| Read a specific version | `GET /api/content/models/{publicId}/versions/{version}` |
| Publish or withdraw | `POST /api/content/models/{publicId}/activations` |
| List sites | `GET /api/content/items?sitesOnly=true` |
| Resolve the published revision | `GET /api/content/sites/published?domain=web.example.org` |

Read the resolved tree in `designer.blueprint`. Each child rule pins the published model ID and version. The server supplies `typeCode` and `target`. The main region uses the blueprint's `children`, `min` and `max`. This list accepts pages for a site and widgets for a page. Each additional region has its own widget rules. The site gives each page a distinct path, with exactly one home page at `/`.

Page and site values contain a `skeleton` array of objects with `key` and `width` (1 to 12) and a separate array for each region. Every region occurs exactly once in the skeleton. Setting `allowLayout` permits changing widths and order per instance. Each list item wraps exactly one child under its type code. Site page items also include `path`. For example, an inline widget can be reached at `/children/0/article/aside/0/poll`.

In a new or edited nested object, include `makeStatic: true` together with its complete properties to create and publish a shared instance in the same transaction. Parent validation failure rolls back the new instance and publication. Use `instancePublicId` to attach an existing published instance. The owner is published independently. See `BlueprintScenarios.cs` for executable request examples.

## Legacy field definitions

`IFieldReader` and `IFieldWriter` use the same immutable version and publication history as schemas. The internal prefix `ordy_field_` is reserved for field definitions. The public code starts with a lowercase ASCII letter, uses lowercase letters, digits and underscores, and is limited to 117 characters. Code and kind are immutable. Settings are persisted as shared nodes and edges of the design graph.

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/api/content/fields` | Read the latest and published definitions and their sequence numbers |
| POST | `/api/content/fields` | Create the first draft from a FieldDefinition |
| GET | `/api/content/fields/{publicId}/versions` | Read all immutable definitions, newest first |
| POST | `/api/content/fields/{publicId}/versions` | Save a definition with baseVersion and expectedLatestVersion |
| POST | `/api/content/fields/{publicId}/activations` | Publish a version or pass null to withdraw it, with expectedSequence |
| GET | `/api/content/fields/{publicId}/usages` | Read placements in latest and published forms, including inherited fields |
| GET | `/api/content/fields/targets` | List published widget and page types |
| GET | `/api/content/fields/static-items?target=...` | List published static items matching the pinned target |

A form member pins a field through `fieldRef: { publicId, version }`. A list rule has `id`, `min` and `max`. Field IDs use `publicId@version` at level 3. Widget and page targets use `modelPublicId@version:typeCode` at levels 2 and 1. Counts are strings and an empty maximum is unbounded. The item object includes a type discriminator and value, an optional static_id for a shared instance, and a conditional children_N array for each nested list rule at zero-based index N.

Editor preferences, role selections, index and localization requests, custom validator keys, uniqueness, computed operations and public visibility are configuration metadata. They do not provision external plugins, authorization policies, database indexes or a public delivery layer. JSON values and schema settings are parsed for syntax. Full JSON Schema evaluation is outside the current validator.

## Reading

| Method | Path | Result |
| --- | --- | --- |
| GET | `/api/content/schema-catalog` | Scalar and compound kinds, constraint argument kinds and applicability, and schema limits |
| GET | `/api/content/models?after=0&limit=50` | Schema identities with latest and active versions |
| GET | `/api/content/models/{publicId}` | One schema identity with latest version, active version, and activation sequence |
| GET | `/api/content/models/{publicId}/versions?before=5&limit=50` | Versions of one schema, newest first |
| GET | `/api/content/models/{publicId}/versions/{version}` | Exact schema selected by its public identity and logical version |
| GET | `/api/content/model-versions/{id}` | Exact types, properties, constraints, and enumeration options |
| GET | `/api/content/items?after=0&limit=50` | Content identities with latest and active versions |
| GET | `/api/content/items/{publicId}` | One identity with current latest and active version metadata |
| GET | `/api/content/items/{publicId}/revisions?before=5&limit=50` | Content history, newest first |
| GET | `/api/content/items/{publicId}/revisions/{version}` | Exact schema, root type, root value, and creation time |
| GET | `/api/content/items/{publicId}/values?ids=101,102` | Flat batch of values with child references |

Identity and version numbers are JSON strings. Integer and decimal literal values are strings; booleans remain booleans. Timestamps use UTC, UUIDs use the dashed format, and binary values use Base64. This preserves integer and decimal precision in React, TypeScript, and mobile clients.

List responses contain `items` and nullable `nextCursor`. Use `after` for ascending identity lists and `before` for descending version lists. An omitted cursor starts the list. `activeSequence` includes deselection events, so an active version can be null even when its sequence is nonzero.

A revision response includes `rootValueId`. Read that node, then request its referenced children in batches. Each object member contains its property definition, code, and value identifier; each array member contains its position and value identifier. A batch returns values in requested identifier order. Duplicate, empty, or oversized batches are rejected. Missing values and values belonging to another content item return 404 for the whole batch.

## Creating and editing schemas

The catalog exposes nine kinds: `text`, `integer`, `decimal`, `boolean`, `timestamp`, `uuid`, `binary`, `object`, and `array`. It also exposes the eight built-in constraints with their argument kinds and applicable value kinds. Use the catalog rather than inferring a constraint's argument type from the JSON value.

| Method | Path | Operation |
| --- | --- | --- |
| POST | `/api/content/models` | Create a model identity and its first immutable schema version |
| POST | `/api/content/models/{publicId}/versions` | Create a schema version from a selected base snapshot |
| POST | `/api/content/models/{publicId}/activations` | Select or deselect an active version independently |

```http
POST /api/content/models
Content-Type: application/json

{
  "code": "website",
  "types": [
    {
      "code": "title",
      "kind": "text",
      "constraints": [
        { "code": "min_length", "value": "1" },
        { "code": "max_length", "value": "120" }
      ]
    },
    {
      "code": "page",
      "kind": "object",
      "properties": [
        { "code": "title", "valueTypeCode": "title", "isRequired": true }
      ]
    }
  ]
}
```

Model, type, and property codes match `^[a-z][a-z0-9_]*$` and contain at most 128 characters. A model code is unique and immutable. Type codes are unique within a snapshot; property codes are unique within their owner type. Input references use these codes. Responses contain the exact stored definition identifiers.

Only object types define `properties`; each property selects a `valueTypeCode` and can have its own `constraints`. An array type requires `itemTypeCode`. Every referenced type must be included in the submitted snapshot. Scalar types can define `enumeration` as an ordered array of direct scalar values. Omit it or use null to disable the enumeration; an empty enumeration is rejected. Enumeration values must be distinct under their scalar type's equality rules. Constraint arguments use `value`, with the kind supplied by the catalog. Explicit null scalar values are rejected.

To revise a schema, POST `{ "baseVersion": "1", "expectedLatestVersion": "2", "types": [...] }` to its versions endpoint. `types` contains the complete desired snapshot, including unchanged types. The writer compares each type's own definition with the selected base. It reuses unchanged type and literal identifiers, then creates changed types and every ancestor whose exact dependency changes. Recursive type graphs are supported; an affected strongly connected group is rebuilt with references to the new group. Unrelated subgraphs retain their identifiers. Property and rule order do not cause copies; enumeration order is part of the definition.

The base can be older than the latest version. An unchanged historical snapshot creates a new version that shares all its original type definitions. Reuse is selected from that base snapshot. The transaction acquires the model's advisory lock before checking `expectedLatestVersion`; concurrent edits produce one committed version and a 409 for a stale request. There is no automatic merge. Invalid definitions roll back the entire new version, including newly created model identities.

Successful create and revise operations return 201, the full schema DTO, and its Location. They do not activate the schema. Existing content retains its exact model version and type identifiers after schema edits or activation changes; this API does not migrate content to a different schema.

## Creating content

Choose an existing model version and a root type from its schema response, then submit:

```http
POST /api/content/items
Content-Type: application/json

{
  "modelVersionId": "1",
  "typeDefinitionId": "10",
  "root": {
    "properties": {
      "title": { "value": "First page" },
      "body": { "items": [] }
    }
  }
}
```

The identifiers and properties in this example must match the selected schema. A scalar input contains `value`; an object contains `properties`; an array contains `items`. Child types are inferred from the schema. Integer and decimal inputs accept an exact JSON number or a numeric string. Explicit null content is not supported. `reuseValueId` selects an existing value of the same content item and exact expected type instead of describing a new value.

A successful write returns 201, a revision DTO, and its Location. The new item is not activated automatically.

## Editing a branch

```http
POST /api/content/items/{publicId}/revisions
Content-Type: application/json

{
  "baseVersion": "2",
  "expectedLatestVersion": "3",
  "changes": [
    { "path": "/body/0/title", "value": { "value": "Updated title" } }
  ]
}
```

`baseVersion` chooses the tree to edit; `expectedLatestVersion` protects against concurrent edits. A stale latest version returns 409. The base keeps its exact model version and root type.

Paths use JSON Pointer escaping and address existing object properties or array positions. Empty path replaces the root. Changes must be distinct and must not overlap by ancestor and descendant. The service builds all changes before saving, creates each affected ancestor once, and reuses unchanged node identifiers. References shared through another path keep their original values.

To change an object's shape or an array's length, replace that parent and supply `reuseValueId` inputs for children that should remain shared. An empty `changes` array creates a revision that references the base root without copying any values. This also restores historical content while preserving newer revisions.

## Selecting active versions

```http
POST /api/content/items/{publicId}/activations
Content-Type: application/json

{ "version": "2", "expectedSequence": "0" }
```

Use `/api/content/models/{publicId}/activations` for a schema. `expectedSequence` is `"0"` before the first choice and otherwise matches `activeSequence` from the identity list. A stale sequence returns 409. A null version records deselection. These operations append history entries; no prior row is modified.

## Validation and limits

Handled request errors use Problem Details: 400 for invalid input or schema violations, 404 for missing resources, 409 for conflicting expected versions or sequences, and 413 for an oversized HTTP body. Failed writes roll back the complete transaction. PostgreSQL constraints remain authoritative for required properties, enumerations, scalar payloads, array positions, and custom constraint arguments.

`ContentOptions` configures input limits. Defaults are 1,000 assembled nodes and child references, depth 64, 100 replacements, 100 values per batch, 100 rows per page, 1,048,576 UTF-16 code units per text value, one MiB per binary value, and a two-MiB HTTP request body. Shared subtrees are not expanded while editing. The configurable depth limit cannot exceed 256. API configuration can override these values under the `Content` section. Cancellation flows through database operations.

Schema defaults are 128 types, 128 properties per type, 128 values per enumeration, 2,048 total elements, and 4,096 UTF-16 code units per pattern. Total elements count types, properties, type and property constraints, and enumeration entries. The catalog returns the configured schema limits. Length and item-count arguments are nonnegative integers; `multiple_of` requires a positive decimal. Patterns use PostgreSQL regular-expression syntax and are validated by PostgreSQL. Numeric scalar limits are signed 64-bit integers and values exactly representable by .NET `decimal`; timestamps require an explicit timezone and finite microsecond precision.

## Verification

Use a disposable PostgreSQL database initialized by the current initial migration. Set `ORDYCMS_TEST_CONNECTION`, then run:

```shell
dotnet run --project src/server/tests/OrdyCMS.Content.Api.IntegrationTests
dotnet run --project src/server/tests/OrdyCMS.Schema.Api.IntegrationTests
```

Each executable starts a local in-process HTTP server and checks the real endpoints against PostgreSQL. Content checks cover EF writes, normalized storage, sharing, history, conflicts, and rollback. Schema checks cover all nine kinds, rules and enumerations, recursive sharing, historical restoration, literal reuse, concurrent creation and revision, rollback, pinned content, and bounded performance fixtures. They leave committed fixtures in the disposable database.

## Forms and block layouts

Schema creation and revision accept an optional `designer` alongside the existing `types`. See [the HTTP records](DesignerContracts.cs) and [the executable example](../tests/OrdyCMS.Schema.Api.IntegrationTests/DesignerScenarios.cs). Submit a form for each object and only its own properties. Each ordinary field binds to one property code. Composition fields are expanded by the server into the returned property definitions. An area field has an `areaType` and lives in the layout. It has no duplicate property in the data graph. Clients without a designer continue to use ordinary objects, arrays and scalars.

A block type identifies the data type, optional settings type, permitted sizes and ordered slots. A slot identifies the area type, local code, size and position in the block's internal grid. A list uses unit spans. An area permits blocks matching any listed type or group and enforces every matching quota. A material referencing a schema with a designer starts at a document type or the generated `ordy_shared_area` type.

Create or revise a material with `layout.areas` in slot order. Send every slot, including empty ones, and a distinct `occurrenceId` per local block. To keep existing content and settings when moving a block use `reuseValueId` separately on its content and settings. To share newly created data in a single request set `reuseOccurrenceId` on the second occurrence and send an empty properties map for its content. A revision with no field edits uses `changes: []`. Omitting the layout on revision reuses the base layout. The depth limit is 12 areas including references, subject to the configured content depth and node budget.

For an independently versioned area create a material with the generated type, an empty root object, `layout.sharedType`, `layout.name` and one area with code `root`. Use `GET /api/content/model-versions/{id}/shared-areas` to list versions for that exact schema. In a compatible slot send `source` with `publicId` and `version` and an empty `blocks` array. The server verifies each reference and records the exact source revision. Activations never retarget an existing reference.

Read the precise item revision to obtain `layout`. Revision lists are summaries. Resolve `contentValueId` and `settingsValueId` using the owning item's value batch endpoint. For a shared slot use `GET /api/content/items/{source.publicId}/revisions/{source.version}`, verify its `id` against `sourceRevisionId` and resolve that revision's values on the source item. Read slot dimensions from the immutable designer using the block and slot codes. Clients choose their rendering and responsive behavior.

## Legacy standalone widget types

`GET /api/content/widgets` returns the latest name, public ID, code, number of fields and publication state of each widget. Use `activeName` and `activeVersion` to select the published version. Embedded elements remain part of the owning schema. The field target catalog exposes a published standalone root as `{publicId}@{version}:{code}`.

Create a widget through `POST /api/content/models` with code `ordy_widget_{code}` and `designer.widget = { code, conditions }`. The root is an element form with one ordered group of fields. Each member has a distinct `fieldRef` containing the field public ID and exact version. Adding or changing a reference requires the published field version. Unchanged references can keep older versions. The existing model versions and activations endpoints handle edits and publication independently.

A condition has `source`, `value`, `field` and `effect`. The two field codes belong to the same widget. A boolean source compares against the strings `true` and `false`. A choice source matches a selected API value. Missing and hidden sources never match. At least one show rule must match when present. A matching hide rule wins. A visible field is required by its field definition or a matching require rule. The API validates the resulting values of the pinned widget revision on both full writes and partial edits. Explicitly supplied hidden values are retained.

## Legacy page types

Use `GET /api/content/pages` for the latest and published page summaries. Create a draft with `POST /api/content/pages`. The request contains `code`, `name` and an ordered `slots` array. Each slot contains a unique `code`, a `label`, the widget's `publicId`, its exact `version` as a string and a `width` of 1 to 12 columns. Up to 64 placements can share widget types while keeping independent values.

Use `POST /api/content/pages/{publicId}/versions` with `baseVersion`, `expectedLatestVersion` and `page`. New or replaced placements require a published widget version. The server derives nested types and conditions from those versions. Reordering placements preserves unchanged types. Existing model read and activation endpoints serve page versions and publication history.

Read the order and dimensions from `designer.page.slots`. Each slot code is a required object property of the document. Its value is validated against the pinned widget and its own conditional fields. Renderers can choose their own layout for each device.

## Legacy site types and published sites

Use `GET /api/content/sites` to list versioned site types. Create a draft with `POST /api/content/sites` using `code`, `name` and an ordered `nodes` array. Each node has a unique `code`, a `label`, the page type's `publicId`, its exact `version` as a string, a `parent` code and a `slug`. The home page has a null parent and an empty slug. Use lowercase letters, digits and single hyphens between words for child slugs. Sibling slugs must be unique. A tree supports 1 to 64 nodes and up to 12 levels including the home page.

Send `baseVersion`, `expectedLatestVersion` and `site` to `POST /api/content/sites/{publicId}/versions`. The model version and activation endpoints serve site types. New placements pin published pages. Their widget versions remain those selected by the page author. Use `designer.site.nodes` for hierarchy, sibling order and projected widget placements.

Each site instance is a content item. The document contains text properties `site_name` and `domain` and one required page object per node code. Page objects are direct properties even for deep paths. A route change does not require nesting all descendant content again. Use the existing item revision and activation endpoints to save and publish the instance. Publishing a domain claimed by another site returns HTTP 409.

`GET /api/content/sites/{publicId}/instances` lists the latest instance headers for a site type. `GET /api/content/sites/published?domain=example.org` resolves the published content revision independently of later drafts. Use its model version ID, root value ID and content public ID to read the schema and values. An unpublished domain returns HTTP 404.

## Static instances

Use the same item and revision endpoints for every instance. Set `isStatic` to true or false on creation or revision. On revision, omitting it keeps the base version's flag. A flag-only revision accepts `changes: []` and reuses the same value graph. Names come from the normal content fields.

`GET /api/content/models/{modelPublicId}/static?version={modelVersion}&code={typeCode}` lists compatible published instances. A model with a single document type can omit `code`. In the creation form, `includeDrafts=true` also shows the latest static drafts. Opening an entry in this list reuses its identity. The page and widget pickers use the published list only.

Set a page slot or site page to `{"instancePublicId":"<instance GUID>"}` in the properties map. Send the same structure as a replacement at a path such as `/poll`, `/home` or `/home/poll`. Replace the entire position with a local object to detach.

In `GET /api/content/items/{owner}/values?ids=...`, a linked value carries its stable `instancePublicId`. Its `instance` contains the live name, instance ID, published revision number and root value ID. Load the referenced values under the target ID using `GET /api/content/items/{instance.publicId}/values?ids={instance.rootValueId}` and the target schema. Revalidate cached references after publication. An unavailable target has no resolved instance and prevents publication.

`GET /api/content/items/{id}/usages` returns the latest and published owners, placement codes and labels. Identical positions are combined. Published links prevent withdrawal and publication of a nonstatic target version. A draft also protects its targets against removal.

`POST /api/content/items/{id}/removals` takes `expectedLatestVersion` and `expectedSequence`. A stale counter or a live reference returns HTTP 409. A successful removal returns HTTP 204, withdraws the item if necessary, and appends a removal record. Historical versions and values remain stored.
