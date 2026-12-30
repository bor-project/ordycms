using System.Text.Json;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal sealed class DocumentSchemaBuilder
{
    private readonly string _rootCode;
    private readonly Dictionary<string, SchemaTypeInput> _types = [];
    private readonly Dictionary<string, FormType> _forms = [];
    private readonly Dictionary<(Guid, string), WidgetDefinition> _widgets = [];

    /// <summary>
    /// ctor
    /// </summary>
    private DocumentSchemaBuilder(string rootCode)
    {
        _rootCode = rootCode;
    }

    internal static async Task<DocumentSchemaBuilder> LoadAsync(
        ContentDbContext database,
        string rootCode,
        IEnumerable<PageSlot> slots,
        int maxWidgets,
        CancellationToken token)
    {
        var unique = slots.DistinctBy(slot => (slot.PublicId, slot.Version)).ToArray();
        if (unique.Length > maxWidgets)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Сократите число разных версий виджетов.");
        }

        const string message = "Добавьте самостоятельный виджет из каталога.";
        var sources = await SchemaSource.ReadAsync(database, unique, design => design.Widget is not null, message, token)
            .ConfigureAwait(false);
        var ids = sources.Values.Select(source => source.VersionId).ToArray();
        var schemas = await ContentReader.ReadTypesAsync(database, ids, token).ConfigureAwait(false);
        var builder = new DocumentSchemaBuilder(rootCode);
        foreach (var (pin, source) in sources)
        {
            var widget = builder.ProjectWidget(source, schemas[source.VersionId]);
            builder._widgets.Add(pin, widget);
        }
        return builder;
    }

    internal PageDefinition AddPage(PageDefinition page, long? versionId = null)
    {
        var alias = $"page_{versionId}";
        var code = versionId.HasValue ? NestedCode(alias) : _rootCode;
        var slots = page.Slots.Select(slot =>
        {
            var widget = _widgets[(slot.PublicId, slot.Version)];
            return slot with { TypeCode = widget.Code, Conditions = widget.Conditions };
        }).ToArray();
        var properties = slots.Select(slot => new SchemaPropertyInput(slot.Code, slot.TypeCode!, true)).ToArray();
        var fields = slots.Select(slot => new FormField(slot.Code, slot.Label)).ToArray();
        AddObject(code, page.Name, "Виджеты", properties, fields);
        return page with { Code = code, Slots = slots };
    }

    internal void AddSite(SiteDefinition site)
    {
        var textCode = NestedCode("site_text");
        var text = new SchemaTypeInput(textCode, "text");
        _types.Add(textCode, text);
        var properties = new List<SchemaPropertyInput>
        {
            new("site_name", textCode, true),
            new("domain", textCode, true)
        };
        var fields = new List<FormField>
        {
            new("site_name", "Название сайта"),
            new("domain", "Домен")
        };
        foreach (var node in site.Nodes)
        {
            var property = new SchemaPropertyInput(node.Code, node.TypeCode!, true);
            var field = new FormField(node.Code, node.Label);
            properties.Add(property);
            fields.Add(field);
        }
        AddObject(site.Code, site.Name, "Сайт", properties, fields);
    }

    internal CreateSchemaRequest Build(string modelCode, PageDefinition? page = null, SiteDefinition? site = null)
    {
        var forms = _forms.Values.OrderByDescending(form => form.Code == _rootCode).ToArray();
        var editors = Array.Empty<FieldEditor>();
        var blocks = Array.Empty<BlockType>();
        var areas = Array.Empty<AreaType>();
        var designer = new Designer(forms, editors, blocks, areas, Page: page, Site: site);
        var inputs = _types.Values.OrderByDescending(type => type.Code == _rootCode).ToArray();
        return new CreateSchemaRequest(modelCode, inputs, designer);
    }

    private void AddObject(
        string code,
        string name,
        string group,
        IReadOnlyList<SchemaPropertyInput> properties,
        IReadOnlyList<FormField> fields)
    {
        var type = new SchemaTypeInput(code, "object", Properties: properties);
        var groups = new[] { new FormGroup(group, fields) };
        var tabs = new[] { new FormTab("Состав", groups) };
        var empty = Array.Empty<string>();
        var role = code == _rootCode ? "document" : "element";
        var form = new FormType(code, name, role, empty, empty, tabs);
        _forms.Add(code, form);
        _types.Add(code, type);
    }

    private string NestedCode(string code) => code == _rootCode ? code + "_" : code;

    private WidgetDefinition ProjectWidget(SchemaSource source, TypeSchemaDto[] schema)
    {
        var widget = source.Design.Widget!;
        var codes = schema.ToDictionary(type => type.Id, type =>
        {
            var code = type.Code == widget.Code ? $"widget_{source.VersionId}" : $"value_{type.Id}";
            return NestedCode(code);
        });
        var objects = source.Design.Types.ToDictionary(form => form.Code);
        var root = schema.Single(type => type.Code == widget.Code);
        foreach (var type in schema)
        {
            var code = codes[type.Id];
            if (_types.ContainsKey(code))
            {
                continue;
            }

            var properties = type.Properties.Select(property =>
            {
                var rules = Rules(property.Constraints);
                return new SchemaPropertyInput(property.Code, codes[property.TypeDefinitionId], property.IsRequired, rules);
            }).ToArray();
            var constraints = Rules(type.Constraints);
            var enumeration = type.Enumeration?.Select(Literal).ToArray();
            var item = type.ItemTypeId is null ? null : codes[type.ItemTypeId];
            var projected = new SchemaTypeInput(code, type.Kind, item, properties, constraints, enumeration);
            _types.Add(code, projected);
            if (objects.TryGetValue(type.Code, out var form))
            {
                var mapped = form with { Code = code };
                _forms.Add(code, mapped);
            }
        }
        return widget with { Code = codes[root.Id] };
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
}
