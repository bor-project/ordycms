using System.Text.Json.Serialization;

namespace OrdyCMS.Content.Contracts;

public sealed record FieldType(
    string Kind,
    string Name,
    IReadOnlyList<FieldControl> Controls)
{
    public IReadOnlyList<string> Settings => Controls
        .Select(control => control.Key)
        .Where(key => key is not ("name" or "code"))
        .ToArray();
}

public sealed record FieldControl(
    string Key,
    string Label,
    string Tab,
    int Order,
    string Editor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FieldChoice>? Choices = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Min = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Max = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Group = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldCondition? When = null);

public sealed record FieldChoice(
    string Value,
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldCondition? When = null);

public sealed record FieldCondition(
    string Key,
    IReadOnlyList<string> Values);
