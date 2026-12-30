using System.Text.Json;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

internal sealed class BlueprintGraph
{
    private readonly string _root;
    private readonly Dictionary<string, SchemaTypeInput> _types = [];
    private readonly Dictionary<string, FormType> _forms = [];
    private readonly Dictionary<long, Blueprint> _targets = [];

    /// <summary>
    /// ctor
    /// </summary>
    public BlueprintGraph(string root)
    {
        _root = root;
    }

    public string Alias(string code)
    {
        if (code != _root)
        {
            return code;
        }
        return code.StartsWith("child_", StringComparison.Ordinal) ? code + "_" : "reserved_root_alias";
    }

    public void Add(SchemaTypeInput type) => _types.Add(type.Code, type);

    public void AddObject(
        string code,
        string name,
        IReadOnlyList<Member> members)
    {
        var properties = members.Select(item => new SchemaPropertyInput(item.Code, item.Type, item.Required)).ToArray();
        var fields = members.Select(item => new FormField(item.Code, item.Label)).ToArray();
        var groups = new[] { new FormGroup("Поля", fields) };
        var tabs = new[] { new FormTab("Состав", groups) };
        var empty = Array.Empty<string>();
        var role = code == _root ? "document" : "element";
        var form = new FormType(code, name, role, empty, empty, tabs);
        var type = new SchemaTypeInput(code, "object", Properties: properties);
        _forms.Add(code, form);
        Add(type);
    }

    public void AddArray(
        string code,
        string item,
        string? min,
        string? max)
    {
        var rules = new List<SchemaRuleInput>();
        FieldTypeRegistry.AddRule(rules, "min_items", min);
        FieldTypeRegistry.AddRule(rules, "max_items", max);
        var array = new SchemaTypeInput(code, "array", item, Constraints: rules);
        Add(array);
    }

    public ChildRule Import(
        ChildRule rule,
        long id,
        Designer designer,
        TypeSchemaDto[] schema)
    {
        var candidate = $"child_{id}";
        var typeCode = Alias(candidate);
        if (!_targets.TryGetValue(id, out var target))
        {
            var original = designer.Blueprint!;
            var aliases = new Dictionary<string, string> { [original.Code] = typeCode };
            var mapped = new Dictionary<string, Blueprint>();
            target = MapTarget(original);
            _targets.Add(id, target);
            Project(designer, schema, aliases);

            Blueprint MapTarget(Blueprint source)
            {
                var children = source.Children.Select(Map).ToArray();
                var regions = source.Regions?.Select(region =>
                {
                    var rules = region.Children.Select(Map).ToArray();
                    return region with { Children = rules };
                }).ToArray();
                return source with { Children = children, Regions = regions };
            }

            ChildRule Map(ChildRule child)
            {
                var sourceCode = child.TypeCode!;
                var nested = sourceCode.TrimEnd('_');
                var alias = Alias(nested);
                aliases[sourceCode] = alias;
                if (!mapped.TryGetValue(sourceCode, out var projection))
                {
                    projection = MapTarget(child.Target!);
                    mapped.Add(sourceCode, projection);
                }
                return child with { TypeCode = alias, Target = projection };
            }
        }
        return rule with { TypeCode = typeCode, Target = target };
    }

    private void Project(
        Designer designer,
        TypeSchemaDto[] schema,
        Dictionary<string, string> aliases)
    {
        var sources = schema.ToDictionary(type => type.Id);
        var forms = designer.Types.ToDictionary(form => form.Code);
        var root = schema.Single(type => type.Code == designer.Blueprint!.Code);
        Visit(root);

        string Visit(TypeSchemaDto source)
        {
            if (!aliases.TryGetValue(source.Code, out var code))
            {
                var candidate = $"nested_{source.Id}";
                code = Alias(candidate);
            }
            if (_types.ContainsKey(code))
            {
                return code;
            }
            var item = source.ItemTypeId is null ? null : Visit(sources[source.ItemTypeId]);
            var properties = source.Properties.Select(property =>
            {
                var child = Visit(sources[property.TypeDefinitionId]);
                var rules = Rules(property.Constraints);
                return new SchemaPropertyInput(property.Code, child, property.IsRequired, rules);
            }).ToArray();
            var constraints = Rules(source.Constraints);
            var enumeration = source.Enumeration?.Select(Literal).ToArray();
            var projected = new SchemaTypeInput(code, source.Kind, item, properties, constraints, enumeration);
            Add(projected);
            if (forms.TryGetValue(source.Code, out var form))
            {
                var nested = form with { Code = code, Role = "element" };
                _forms.Add(code, nested);
            }
            return code;
        }
    }

    private static SchemaRuleInput[] Rules(IReadOnlyList<ConstraintDto> constraints)
    {
        return constraints.Select(constraint =>
        {
            var argument = Literal(constraint.Argument);
            return new SchemaRuleInput(constraint.Code, argument);
        }).ToArray();
    }

    private static JsonElement Literal(LiteralDto value) => JsonSerializer.SerializeToElement(value.Value);

    public CreateSchemaRequest Build(string modelCode, Blueprint blueprint)
    {
        var forms = _forms.Values.OrderByDescending(form => form.Code == _root).ToArray();
        var types = _types.Values.OrderByDescending(type => type.Code == _root).ToArray();
        var designer = new Designer(forms, [], [], [], Blueprint: blueprint);
        return new CreateSchemaRequest(modelCode, types, designer);
    }

    internal sealed record Member(string Code, string Label, string Type, bool Required = true);
}
