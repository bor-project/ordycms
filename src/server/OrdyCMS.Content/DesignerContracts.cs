using System.Text.Json.Serialization;

namespace OrdyCMS.Content.Contracts;

public sealed record Designer(
    IReadOnlyList<FormType> Types,
    IReadOnlyList<FieldEditor> Editors,
    IReadOnlyList<BlockType> Blocks,
    IReadOnlyList<AreaType> Areas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WidgetDefinition? Widget = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PageDefinition? Page = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SiteDefinition? Site = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Blueprint? Blueprint = null);

internal interface ISchemaPlacement
{
    string Code { get; }
    string Label { get; }
    Guid PublicId { get; }
    string Version { get; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SiteDefinition(
    string Code,
    string Name,
    IReadOnlyList<SiteNode> Nodes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SiteNode(
    string Code,
    string Label,
    Guid PublicId,
    string Version,
    string? Parent,
    string Slug,
    string? TypeCode = null,
    IReadOnlyList<PageSlot>? Slots = null) : ISchemaPlacement;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PageDefinition(
    string Code,
    string Name,
    IReadOnlyList<PageSlot> Slots);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PageSlot(
    string Code,
    string Label,
    Guid PublicId,
    string Version,
    int Width,
    string? TypeCode = null,
    IReadOnlyList<WidgetCondition>? Conditions = null) : ISchemaPlacement;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WidgetDefinition(
    string Code,
    IReadOnlyList<WidgetCondition> Conditions);

public sealed record WidgetSummary(
    Guid PublicId,
    string Code,
    string LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    string Name,
    int FieldCount,
    string? ActiveName);

public sealed record FormType(
    string Code,
    string Label,
    string Role,
    IReadOnlyList<string> Compositions,
    IReadOnlyList<string> Children,
    IReadOnlyList<FormTab> Tabs);

public sealed record FormTab(string Label, IReadOnlyList<FormGroup> Groups);

public sealed record FormGroup(string Label, IReadOnlyList<FormField> Fields);

public sealed record FieldReference(Guid PublicId, string Version);

public sealed record FormField(
    string Code,
    string Label,
    string? Editor = null,
    string? AreaType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldReference? FieldRef = null);

public sealed record FieldEditor(string Code, string Label, string Kind, string Key);

public sealed record AreaType(
    string Code,
    string Label,
    string Mode,
    int Columns,
    int Min,
    int Max,
    IReadOnlyList<AreaRule> Rules);

public sealed record AreaRule(string? Block, string? Group, int Min, int Max);

public sealed record BlockType(
    string Code,
    string Label,
    string Group,
    string Icon,
    string? View,
    string ContentType,
    string? SettingsType,
    IReadOnlyList<int> Widths,
    int MinRows,
    int MaxRows,
    IReadOnlyList<AreaSlot> Areas,
    int Columns = 12);

public sealed record AreaSlot(string Code, string Label, string AreaType, int Width, int Rows);

public sealed record AreaSource(Guid PublicId, string Version);

public sealed record LayoutInput(
    IReadOnlyList<AreaInput> Areas,
    string? SharedType = null,
    string? Name = null);

public sealed record AreaInput(string Code, IReadOnlyList<BlockInput> Blocks, AreaSource? Source = null);

public sealed record BlockInput(
    string OccurrenceId,
    string Block,
    int Width,
    int Rows,
    ContentValueInput Content,
    ContentValueInput? Settings,
    IReadOnlyList<AreaInput> Areas,
    string? ReuseOccurrenceId = null);

public sealed record LayoutDto(
    IReadOnlyList<AreaDto> Areas,
    string? SharedType = null,
    string? Name = null);

public sealed record AreaDto(
    string Code,
    string AreaType,
    int Columns,
    IReadOnlyList<BlockDto> Blocks,
    AreaSource? Source,
    string? SourceRevisionId);

public sealed record BlockDto(
    string OccurrenceId,
    string Block,
    int Width,
    int Rows,
    string ContentValueId,
    string? SettingsValueId,
    IReadOnlyList<AreaDto> Areas);

public sealed record SharedAreaDto(Guid PublicId, string Version, string Name, string AreaType, bool Active);
