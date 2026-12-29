using System.Text.Json;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class PageSchema
{
    internal const string Prefix = "ordy_page_";

    internal static async Task<CreateSchemaRequest> CompileAsync(
        ContentDbContext database,
        PageDefinition page,
        PageDefinition? basis,
        CancellationToken token)
    {
        SchemaDefinitionDraft.ValidateCode(page.Code, "Page code");
        var modelCode = Prefix + page.Code;
        SchemaDefinitionDraft.ValidateCode(modelCode, "Model code");
        FormCompiler.Label(page.Name);
        if (basis is not null && basis.Code != page.Code)
        {
            throw Invalid("Нельзя менять код существующей страницы.");
        }

        var pins = ValidateSlots(page.Slots);
        var versions = await FieldStore.ResolveVersionsAsync(database, pins, false, token).ConfigureAwait(false);
        var ids = versions.Values.ToArray();
        var designs = await DesignStore.ReadDesignsAsync<Designer>(database, ids, token).ConfigureAwait(false);
        if (designs.Count != ids.Length || designs.Values.Any(design => design.Widget is null))
        {
            throw Invalid("Добавьте самостоятельный виджет из каталога.");
        }

        var previous = basis?.Slots.ToDictionary(slot => slot.Code);
        var additions = page.Slots.Where(slot => previous is null || !previous.TryGetValue(slot.Code, out var before)
            || before.PublicId != slot.PublicId || before.Version != slot.Version)
            .Select(slot => (slot.PublicId, slot.Version)).ToHashSet();
        const string message = "Выберите опубликованные версии добавляемых или изменённых виджетов.";
        await DesignCatalog.RequirePublishedAsync(database, additions, message, token).ConfigureAwait(false);

        var schemas = await ContentReader.ReadTypesAsync(database, ids, token).ConfigureAwait(false);
        var widgets = new Dictionary<(Guid, string), WidgetDefinition>();
        var types = new Dictionary<string, SchemaTypeInput>();
        var forms = new Dictionary<string, FormType>();
        foreach (var (pin, id) in versions)
        {
            var widget = ProjectWidget(page.Code, id, designs[id], schemas[id], types, forms);
            var number = ContentIdentifiers.Format(pin.Item2);
            var key = (pin.Item1, number);
            widgets.Add(key, widget);
        }

        var slots = page.Slots.Select(slot =>
        {
            var widget = widgets[(slot.PublicId, slot.Version)];
            return slot with { TypeCode = widget.Code, Conditions = widget.Conditions };
        }).ToArray();
        var properties = slots.Select(slot => new SchemaPropertyInput(slot.Code, slot.TypeCode!, true)).ToArray();
        var root = new SchemaTypeInput(page.Code, "object", Properties: properties);
        var fields = slots.Select(slot => new FormField(slot.Code, slot.Label)).ToArray();
        var groups = new[] { new FormGroup("Виджеты", fields) };
        var tabs = new[] { new FormTab("Состав", groups) };
        var empty = Array.Empty<string>();
        var form = new FormType(page.Code, page.Name, "document", empty, empty, tabs);
        var definition = page with { Slots = slots };
        var pageForms = forms.Values.Prepend(form).ToArray();
        var editors = Array.Empty<FieldEditor>();
        var blocks = Array.Empty<BlockType>();
        var areas = Array.Empty<AreaType>();
        var designer = new Designer(pageForms, editors, blocks, areas, Page: definition);
        var inputs = types.Values.Prepend(root).ToArray();
        return new CreateSchemaRequest(modelCode, inputs, designer);
    }

    private static (Guid PublicId, long Version)[] ValidateSlots(IReadOnlyList<PageSlot> slots)
    {
        if (slots is not { Count: >= 1 and <= 64 })
        {
            throw Invalid("Разместите на странице от 1 до 64 виджетов.");
        }

        var codes = new HashSet<string>();
        var pins = new HashSet<(Guid, long)>();
        foreach (var slot in slots)
        {
            if (slot is null || slot.PublicId == Guid.Empty)
            {
                throw Invalid("Выберите виджет для каждого места на странице.");
            }
            SchemaDefinitionDraft.ValidateCode(slot.Code, "Slot code");
            FormCompiler.Label(slot.Label);
            if (!codes.Add(slot.Code))
            {
                throw Invalid("Укажите разные коды для мест размещения виджетов.");
            }
            if (slot.Width is < 1 or > 12)
            {
                throw Invalid("Укажите ширину виджета от 1 до 12 колонок.");
            }
            var number = ContentIdentifiers.Positive(slot.Version, "version");
            if (ContentIdentifiers.Format(number) != slot.Version)
            {
                throw Invalid("Проверьте номер версии виджета.");
            }
            var pin = (slot.PublicId, number);
            pins.Add(pin);
        }
        return pins.ToArray();
    }

    private static WidgetDefinition ProjectWidget(
        string pageCode,
        long versionId,
        Designer designer,
        TypeSchemaDto[] schema,
        Dictionary<string, SchemaTypeInput> types,
        Dictionary<string, FormType> forms)
    {
        var widget = designer.Widget!;
        var codes = schema.ToDictionary(type => type.Id, type =>
        {
            var code = type.Code == widget.Code ? $"widget_{versionId}" : $"value_{type.Id}";
            return code == pageCode ? code + "_" : code;
        });
        var objects = designer.Types.ToDictionary(form => form.Code);
        var root = schema.Single(type => type.Code == widget.Code);
        foreach (var type in schema)
        {
            var code = codes[type.Id];
            if (types.ContainsKey(code))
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
            types.Add(code, projected);
            if (objects.TryGetValue(type.Code, out var form))
            {
                var mapped = form with { Code = code };
                forms.Add(code, mapped);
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

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
