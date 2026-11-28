using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed record SchemaLiteralDraft(string Key, LiteralValue Literal);
internal sealed record SchemaRuleDraft(string Code, SchemaLiteralDraft Argument);
internal sealed record SchemaPropertyDraft(string Code, string ValueTypeCode, bool IsRequired, SchemaRuleDraft[] Rules);
internal sealed record SchemaTypeDraft(string Code, string Kind, string? ItemTypeCode,
    SchemaPropertyDraft[] Properties, SchemaRuleDraft[] Rules, SchemaLiteralDraft[]? Enumeration)
{
    public string Signature() => SchemaDefinitionDraft.Signature(Kind, ItemTypeCode,
        Properties.Select(property => new SchemaPropertyShape(property.Code, property.ValueTypeCode, property.IsRequired,
            property.Rules.Select(rule => new SchemaRuleShape(rule.Code, rule.Argument.Key)).ToArray())),
        Rules.Select(rule => new SchemaRuleShape(rule.Code, rule.Argument.Key)), Enumeration?.Select(literal => literal.Key));

    public IEnumerable<string> Dependencies() => Properties.Select(property => property.ValueTypeCode)
        .Concat(ItemTypeCode is null ? [] : new[] { ItemTypeCode });
}

internal sealed record SchemaRuleShape(string Code, string Key);
internal sealed record SchemaPropertyShape(string Code, string ValueTypeCode, bool IsRequired, SchemaRuleShape[] Rules);

internal static class SchemaDefinitionDraft
{
    public static Dictionary<string, SchemaTypeDraft> Create(
        IReadOnlyList<SchemaTypeInput>? inputs, SchemaCatalogDto catalog, ContentOptions options)
    {
        Require(inputs is not null && inputs.Count > 0 && inputs.Count <= options.MaxSchemaTypes,
            $"A schema must contain between 1 and {options.MaxSchemaTypes} types.");
        var kinds = catalog.Kinds.ToDictionary(kind => kind.Code, StringComparer.Ordinal);
        var rules = catalog.Constraints.ToDictionary(rule => rule.Code, StringComparer.Ordinal);
        var source = new Dictionary<string, SchemaTypeInput>(StringComparer.Ordinal);
        var elements = (long)inputs.Count;
        foreach (var input in inputs)
        {
            Require(input is not null, "A type definition is required.");
            ValidateCode(input.Code, "Type code");
            Require(source.TryAdd(input.Code, input), "Type codes must be distinct.");
            Require(input.Kind is not null && kinds.ContainsKey(input.Kind), "The type kind does not exist.");
            Require(input.Properties is null || input.Properties.Count <= options.MaxSchemaProperties,
                "The type exceeds the configured property limit.");
            Require(input.Enumeration is null || input.Enumeration.Count > 0 && input.Enumeration.Count <= options.MaxSchemaEnumValues,
                "An enumeration must contain values within the configured limit.");
            elements += (input.Properties?.Count ?? 0) + (input.Constraints?.Count ?? 0) + (input.Enumeration?.Count ?? 0);
            if (input.Properties is not null)
            {
                foreach (var property in input.Properties)
                {
                    Require(property is not null, "A property definition is required.");
                    elements += property.Constraints?.Count ?? 0;
                }
            }
            Require(elements <= options.MaxSchemaElements, "The schema exceeds the configured element limit.");
        }
        var result = new Dictionary<string, SchemaTypeDraft>(StringComparer.Ordinal);
        foreach (var input in source.Values)
        {
            Require(input.Kind == "object" || input.Properties is null || input.Properties.Count == 0,
                "Only object types can define properties.");
            Require(input.Kind == "array" || input.ItemTypeCode is null, "Only array types can define an item type.");
            if (input.Kind == "array")
            {
                Require(input.ItemTypeCode is not null && source.ContainsKey(input.ItemTypeCode), "The array item type does not exist.");
            }
            Require(input.Enumeration is null || kinds[input.Kind].IsScalar, "Only scalar types can define enumerations.");
            var propertyCodes = new HashSet<string>(StringComparer.Ordinal);
            var properties = (input.Properties ?? []).Select(property =>
            {
                ValidateCode(property.Code, "Property code");
                Require(propertyCodes.Add(property.Code), "Property codes must be distinct within a type.");
                Require(property.ValueTypeCode is not null && source.TryGetValue(property.ValueTypeCode, out _),
                    "The property value type does not exist.");
                return new SchemaPropertyDraft(property.Code, property.ValueTypeCode, property.IsRequired,
                    CreateRules(property.Constraints, source[property.ValueTypeCode].Kind, rules, options));
            }).OrderBy(property => property.Code, StringComparer.Ordinal).ToArray();
            var enumeration = input.Enumeration?.Select(value => CreateLiteral(input.Kind, value, options)).ToArray();
            Require(enumeration is null || enumeration.Select(value => value.Key).Distinct(StringComparer.Ordinal).Count() == enumeration.Length,
                "Enumeration values must be distinct.");
            result.Add(input.Code, new SchemaTypeDraft(input.Code, input.Kind, input.ItemTypeCode, properties,
                CreateRules(input.Constraints, input.Kind, rules, options), enumeration));
        }
        return result;
    }

    public static void ValidateCode(string? code, string name)
    {
        Require(code is not null && code.Length is > 0 and <= 128 && code[0] is >= 'a' and <= 'z'
            && code.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'),
            $"{name} must start with a lowercase letter and contain at most 128 lowercase letters, digits or underscores.");
    }

    public static string Signature(TypeSchemaDto type, IReadOnlyDictionary<string, string> codes) => Signature(
        type.Kind, type.ItemTypeId is null ? null : codes[type.ItemTypeId],
        type.Properties.Select(property => new SchemaPropertyShape(property.Code, codes[property.TypeDefinitionId], property.IsRequired,
            property.Constraints.Select(rule => new SchemaRuleShape(rule.Code, LiteralKey(rule.Argument))).ToArray())),
        type.Constraints.Select(rule => new SchemaRuleShape(rule.Code, LiteralKey(rule.Argument))),
        type.Enumeration?.Select(LiteralKey));

    public static string Signature(string kind, string? itemTypeCode, IEnumerable<SchemaPropertyShape> properties,
        IEnumerable<SchemaRuleShape> rules, IEnumerable<string>? enumeration) => JsonSerializer.Serialize(new
        {
            Kind = kind, ItemTypeCode = itemTypeCode,
            Properties = properties.OrderBy(property => property.Code, StringComparer.Ordinal).Select(property => new
            {
                property.Code, property.ValueTypeCode, property.IsRequired,
                Rules = property.Rules.OrderBy(rule => rule.Code, StringComparer.Ordinal).ToArray()
            }).ToArray(),
            Rules = rules.OrderBy(rule => rule.Code, StringComparer.Ordinal).ToArray(), Enumeration = enumeration?.ToArray()
        });

    public static string LiteralKey(LiteralDto literal) => literal.Kind + "\0" + (literal.Kind switch
    {
        "integer" or "decimal" => NumberKey(Convert.ToString(literal.Value, CultureInfo.InvariantCulture)!),
        "boolean" => Convert.ToBoolean(literal.Value, CultureInfo.InvariantCulture) ? "true" : "false",
        "uuid" => Guid.Parse((string)literal.Value).ToString("D"),
        "timestamp" => DateTimeOffset.Parse((string)literal.Value, CultureInfo.InvariantCulture).UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture),
        _ => (string)literal.Value
    });

    public static string LiteralKey(LiteralValue literal) => LiteralKey(new LiteralDto(literal.ValueKindCode, literal.ValueKindCode switch
    {
        "text" => literal.LiteralText!.Value,
        "integer" => literal.LiteralInteger!.Value.ToString(CultureInfo.InvariantCulture),
        "decimal" => literal.LiteralDecimal!.Value.ToString("G29", CultureInfo.InvariantCulture),
        "boolean" => literal.LiteralBoolean!.Value,
        "uuid" => literal.LiteralUuid!.Value.ToString("D"),
        "timestamp" => literal.LiteralTimestamp!.Value.ToString("O", CultureInfo.InvariantCulture),
        "binary" => Convert.ToBase64String(literal.LiteralBinary!.Value),
        _ => throw new InvalidOperationException("The scalar kind is unsupported.")
    }));

    private static SchemaRuleDraft[] CreateRules(IReadOnlyList<SchemaRuleInput>? inputs, string kind,
        IReadOnlyDictionary<string, SchemaConstraintDefinitionDto> definitions, ContentOptions options)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        return (inputs ?? []).Select(input =>
        {
            Require(input is not null && input.Code is not null && definitions.ContainsKey(input.Code), "The constraint does not exist.");
            Require(codes.Add(input.Code), "Constraint codes must be distinct within an owner.");
            var definition = definitions[input.Code];
            Require(definition.ApplicableKinds.Contains(kind), "The constraint does not apply to the value kind.");
            var literal = CreateLiteral(definition.ArgumentKind, input.Value, options);
            if (input.Code is "min_length" or "max_length" or "min_items" or "max_items")
            {
                Require(literal.Literal.LiteralInteger!.Value >= 0, "The constraint requires a nonnegative integer argument.");
            }
            if (input.Code == "multiple_of")
            {
                Require(literal.Literal.LiteralDecimal!.Value > 0, "The multiple_of constraint requires a positive argument.");
            }
            if (input.Code == "pattern")
            {
                Require(literal.Literal.LiteralText!.Value.Length <= options.MaxSchemaPatternLength,
                    "The pattern exceeds the configured length limit.");
            }
            return new SchemaRuleDraft(input.Code, literal);
        }).OrderBy(rule => rule.Code, StringComparer.Ordinal).ToArray();
    }

    private static SchemaLiteralDraft CreateLiteral(string kind, JsonElement value, ContentOptions options)
    {
        var literal = ContentScalarValues.Create(kind, value, options);
        return new SchemaLiteralDraft(LiteralKey(literal), literal);
    }

    private static string NumberKey(string text)
    {
        var negative = text.StartsWith('-');
        var unsigned = negative ? text[1..] : text;
        var exponentIndex = unsigned.IndexOfAny(['e', 'E']);
        var significand = exponentIndex < 0 ? unsigned : unsigned[..exponentIndex];
        var decimalIndex = significand.IndexOf('.');
        var fraction = decimalIndex < 0 ? 0 : significand.Length - decimalIndex - 1;
        var digits = significand.Replace(".", "", StringComparison.Ordinal).TrimStart('0');
        if (digits.Length == 0)
        {
            return "0";
        }
        var exponent = exponentIndex < 0 ? 0L : long.Parse(unsigned.AsSpan(exponentIndex + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var trimmed = digits.TrimEnd('0');
        return $"{(negative ? "-" : "")}{trimmed}:{exponent - fraction + digits.Length - trimmed.Length}";
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, message);
        }
    }
}
