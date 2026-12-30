using System.Text.Json.Serialization;

namespace OrdyCMS.Content.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Blueprint(
    string Kind,
    string Code,
    string Name,
    IReadOnlyList<FieldDefinition> Fields,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WidgetCondition>? Conditions,
    IReadOnlyList<ChildRule> Children,
    int Min,
    int Max,
    IReadOnlyList<RegionRule>? Regions = null,
    bool AllowLayout = true,
    bool IsPrivate = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AllowedParents = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegionRule(
    string Code,
    string Name,
    int Width,
    IReadOnlyList<ChildRule> Children,
    int Min,
    int Max);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChildRule(
    Guid PublicId,
    string Version,
    bool Required,
    bool Unique,
    string? TypeCode = null,
    Blueprint? Target = null);

public sealed record CreateBlueprintVersionRequest(
    string BaseVersion,
    string ExpectedLatestVersion,
    Blueprint Blueprint);

public sealed record BlueprintSummary(
    Guid PublicId,
    string Code,
    string Name,
    string LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    string? ActiveName,
    IReadOnlyList<Guid> Children,
    IReadOnlyList<Guid> ActiveChildren,
    bool IsPrivate,
    IReadOnlyList<Guid> AllowedParents,
    bool ActiveIsPrivate,
    IReadOnlyList<Guid> ActiveAllowedParents);
