using System.Text.Json;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

public interface IFieldType
{
    FieldType Descriptor { get; }

    ValueTask<SchemaTypeInput> CompileAsync(
        FieldDefinition field,
        string code,
        CancellationToken token);
}

public interface IFieldTypeCatalog
{
    IReadOnlyList<FieldType> Types { get; }
}

internal sealed class FieldTypeRegistry : IFieldTypeCatalog
{
    private static readonly IReadOnlyList<FieldType> Defaults = BuiltInFieldTypes.All;
    private readonly Dictionary<string, IFieldType> _extensions = new();

    public IReadOnlyList<FieldType> Types { get; }

    /// <summary>
    /// ctor
    /// </summary>
    static FieldTypeRegistry()
    {
        foreach (var descriptor in Defaults)
        {
            FieldControlValidator.Validate(descriptor);
        }
    }

    /// <summary>
    /// ctor
    /// </summary>
    public FieldTypeRegistry(IEnumerable<IFieldType> extensions)
    {
        var types = new List<FieldType>(Defaults);
        foreach (var extension in extensions)
        {
            var descriptor = extension.Descriptor;
            FieldControlValidator.Validate(descriptor);
            if (Defaults.Any(type => type.Kind == descriptor.Kind) || !_extensions.TryAdd(descriptor.Kind, extension))
            {
                throw new InvalidOperationException("A field extension must use a distinct kind.");
            }
            types.Add(descriptor);
        }
        Types = types;
    }

    internal async ValueTask<SchemaTypeInput> CompileAsync(
        ContentDbContext database,
        FieldDefinition field,
        string code,
        ContentOptions options,
        CancellationToken token)
    {
        if (string.IsNullOrEmpty(field.Kind))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите тип поля.");
        }
        if (_extensions.TryGetValue(field.Kind, out var extension))
        {
            var scalar = await extension.CompileAsync(field, code, token).ConfigureAwait(false);
            if (scalar.Code != code || scalar.Kind is "object" or "array")
            {
                throw new InvalidOperationException("A field extension must supply a scalar with the requested code.");
            }
            return scalar;
        }

        if (!Defaults.Any(type => type.Kind == field.Kind))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите доступный тип поля.");
        }
        await FieldDefinitionValidator.ValidateAsync(database, null, field, options, token).ConfigureAwait(false);
        var rules = new List<SchemaRuleInput>();
        if (field.Kind is "text" or "email")
        {
            AddRule(rules, "min_length", field.Min);
            AddRule(rules, "max_length", field.Max);
            AddRule(rules, "pattern", field.Pattern);
        }
        if (field.Kind == "number")
        {
            AddRule(rules, "minimum", field.Min);
            AddRule(rules, "maximum", field.Max);
        }
        var kind = field.Kind switch
        {
            "flag" => "boolean",
            "number" => field.Format == "decimal" ? "decimal" : "integer",
            _ => "text"
        };
        var enumeration = field.Kind == "options"
            ? field.Pairs!.Select(pair => JsonSerializer.SerializeToElement(pair[1])).ToArray()
            : null;
        return new SchemaTypeInput(code, kind, Constraints: rules, Enumeration: enumeration);
    }

    internal static void AddRule(
        List<SchemaRuleInput> rules,
        string code,
        string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            var literal = JsonSerializer.SerializeToElement(value);
            var rule = new SchemaRuleInput(code, literal);
            rules.Add(rule);
        }
    }
}
