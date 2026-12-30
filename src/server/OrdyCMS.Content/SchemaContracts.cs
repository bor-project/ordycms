using System.Text.Json;

namespace OrdyCMS.Content.Contracts;

public sealed record SchemaKindDto(string Code, bool IsScalar);

public sealed record SchemaConstraintDefinitionDto(string Code, string ArgumentKind, IReadOnlyList<string> ApplicableKinds);

public sealed record SchemaLimitsDto(int MaxTypes, int MaxPropertiesPerType, int MaxEnumerationItems,
    int MaxElements, int MaxPatternLength, int MaxCodeLength);

public sealed record SchemaCatalogDto(IReadOnlyList<SchemaKindDto> Kinds,
    IReadOnlyList<SchemaConstraintDefinitionDto> Constraints, SchemaLimitsDto Limits);

public sealed record SchemaRuleInput(string Code, JsonElement Value);

public sealed record SchemaPropertyInput(string Code, string ValueTypeCode, bool IsRequired = false,
    IReadOnlyList<SchemaRuleInput>? Constraints = null);

public sealed record SchemaTypeInput(string Code, string Kind, string? ItemTypeCode = null,
    IReadOnlyList<SchemaPropertyInput>? Properties = null, IReadOnlyList<SchemaRuleInput>? Constraints = null,
    IReadOnlyList<JsonElement>? Enumeration = null);

public sealed record CreateSchemaRequest(
    string Code,
    IReadOnlyList<SchemaTypeInput> Types,
    Designer? Designer = null);

public sealed record CreateSchemaVersionRequest(
    string BaseVersion,
    string ExpectedLatestVersion,
    IReadOnlyList<SchemaTypeInput> Types,
    Designer? Designer = null);

public sealed record CreatePageVersionRequest(
    string BaseVersion,
    string ExpectedLatestVersion,
    PageDefinition Page);

public sealed record CreateSiteVersionRequest(
    string BaseVersion,
    string ExpectedLatestVersion,
    SiteDefinition Site);
