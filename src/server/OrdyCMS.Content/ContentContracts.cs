using System.Text.Json;
using System.Text.Json.Serialization;

namespace OrdyCMS.Content.Contracts;

public sealed record ContentPage<T>(IReadOnlyList<T> Items, string? NextCursor);

public sealed record ModelSummaryDto(string Id, Guid PublicId, string Code, string? LatestVersion, string? ActiveVersion, string ActiveSequence);

public sealed record ModelVersionDto(string Id, string Version, DateTime CreatedAt);

public sealed record ModelSchemaDto(
    string Id,
    Guid ModelPublicId,
    string Version,
    IReadOnlyList<TypeSchemaDto> Types,
    Designer? Designer = null);

public sealed record TypeSchemaDto(string Id, string Code, string Kind, IReadOnlyList<PropertySchemaDto> Properties,
    string? ItemTypeId, IReadOnlyList<ConstraintDto> Constraints, IReadOnlyList<LiteralDto>? Enumeration);

public sealed record PropertySchemaDto(string Id, string Code, string TypeDefinitionId, bool IsRequired, IReadOnlyList<ConstraintDto> Constraints);

public sealed record ConstraintDto(string Code, LiteralDto Argument);

public sealed record LiteralDto(string Kind, object Value);

public sealed record ContentItemDto(
    string Id,
    Guid PublicId,
    string? LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    string? Name = null,
    string? SharedType = null,
    string? SiteName = null,
    string? Domain = null,
    bool IsStatic = false);

public sealed record ContentRevisionDto(
    string Id,
    Guid ContentPublicId,
    string Version,
    string ModelVersionId,
    string TypeDefinitionId,
    string RootValueId,
    DateTime CreatedAt,
    LayoutDto? Layout = null,
    bool IsStatic = false);

public sealed record StaticInstanceDto(
    Guid PublicId,
    string Name,
    string Version,
    string RootValueId,
    bool IsPublished);

public sealed record InstanceUsageDto(
    Guid PublicId,
    string Version,
    string Name,
    string? Page,
    string? Slot,
    string? PageLabel,
    string? SlotLabel,
    bool IsPublished);

public sealed record ContentValueDto(
    string Id,
    string TypeDefinitionId,
    LiteralDto? Literal,
    IReadOnlyList<ObjectMemberDto> Properties,
    IReadOnlyList<ArrayItemDto> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? InstancePublicId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StaticInstanceDto? Instance = null);

public sealed record ObjectMemberDto(string PropertyDefinitionId, string Code, string ValueId);

public sealed record ArrayItemDto(int Position, string ValueId);

public sealed record ContentValueInput
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MakeStatic { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Value { get; init; }

    public IReadOnlyDictionary<string, ContentValueInput>? Properties { get; init; }

    public IReadOnlyList<ContentValueInput>? Items { get; init; }

    public string? ReuseValueId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? InstancePublicId { get; init; }
}

public sealed record CreateContentRequest(
    string ModelVersionId,
    string TypeDefinitionId,
    ContentValueInput Root,
    LayoutInput? Layout = null,
    bool IsStatic = false);

public sealed record ContentReplacement(string Path, ContentValueInput Value);

public sealed record CreateRevisionRequest(
    string BaseVersion,
    string ExpectedLatestVersion,
    IReadOnlyList<ContentReplacement> Changes,
    LayoutInput? Layout = null,
    bool? IsStatic = null);

public sealed record RemoveContentRequest(string ExpectedLatestVersion, string ExpectedSequence);

public sealed record ActivationRequest(string? Version, string ExpectedSequence);

public sealed record ActivationDto(string Id, string Sequence, string? Version, DateTime CreatedAt);
