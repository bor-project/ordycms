using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class FieldBindings
{
    internal static async Task ValidateAsync(
        ContentDbContext database,
        Designer designer,
        Designer? basis,
        IReadOnlyDictionary<string, SchemaTypeDraft> types,
        CancellationToken token)
    {
        var definitions = await ResolveAsync(database, designer, token).ConfigureAwait(false);
        var optional = await WidgetSchema.ValidateAsync(database, designer, basis, types, definitions, token).ConfigureAwait(false);
        var widget = designer.Widget is not null || designer.Page is not null || designer.Site is not null;
        var children = await FieldDefinitionValidator.ResolveListFieldsAsync(database, definitions.Values, token).ConfigureAwait(false);
        var optionalMembers = NestedLists(designer, definitions, children, types);
        var slots = designer.Page?.Slots ?? designer.Site?.Nodes.SelectMany(node => node.Slots!) ?? [];
        foreach (var slot in slots.DistinctBy(item => item.TypeCode))
        {
            foreach (var rule in slot.Conditions!)
            {
                if (rule.Effect is "show" or "hide")
                {
                    var key = (slot.TypeCode!, rule.Field);
                    optionalMembers.Add(key);
                }
            }
        }
        foreach (var form in designer.Types)
        {
            foreach (var field in References(form))
            {
                var definition = definitions[field.FieldRef!];
                var property = types[form.Code].Properties.Single(item => item.Code == field.Code);
                var key = (form.Code, field.Code);
                var conditional = optionalMembers.Contains(key) || form.Code == designer.Widget?.Code && optional.Contains(field.Code);
                ValidateProperty(definition, property, types, conditional, widget);
            }
        }
    }

    internal static IEnumerable<FormField> References(FormType form) =>
        form.Tabs.SelectMany(tab => tab.Groups).SelectMany(group => group.Fields)
            .Where(item => item.FieldRef is not null);

    internal static IEnumerable<FormField> EffectiveReferences(
        FormType form,
        IReadOnlyDictionary<string, FormType> forms) =>
        Placements(form, forms).Select(placement => placement.Field);

    internal static IEnumerable<Placement> Placements(
        FormType form,
        IReadOnlyDictionary<string, FormType> forms)
    {
        var seen = new HashSet<string>();
        var pending = new Stack<(FormType Form, string[] Path)>();
        var root = (form, new[] { form.Label });
        pending.Push(root);
        while (pending.TryPop(out var entry))
        {
            var current = entry.Form;
            if (!seen.Add(current.Code))
            {
                continue;
            }
            foreach (var field in References(current))
            {
                yield return new Placement(field, current.Code, entry.Path);
            }
            foreach (var code in current.Compositions)
            {
                var child = forms[code];
                var path = entry.Path.Append(child.Label).ToArray();
                var nested = (child, path);
                pending.Push(nested);
            }
        }
    }

    internal static async Task<HashSet<(long Version, string Item)>> ListItemsAsync(
        ContentDbContext database,
        IReadOnlyDictionary<long, Designer> forms,
        CancellationToken token)
    {
        var references = forms.SelectMany(entry => entry.Value.Types.SelectMany(form =>
            References(form).Select(field => (entry.Key, form.Code, field.Code)))).ToHashSet();
        if (references.Count == 0)
        {
            return [];
        }
        var ids = forms.Keys.ToArray();
        var rows = await database.ModelTypes.AsNoTracking()
            .Where(item => ids.Contains(item.ModelVersionId))
            .SelectMany(item => item.TypeDefinition.PropertyDefinitionOwnerTypes
                .Where(property => property.ValueType.ArrayDefinitionTypeDefinition!.ItemType.ValueKindCode == "object")
                .Select(property => new
                {
                    Version = item.ModelVersionId,
                    Owner = property.OwnerType.Code,
                    Field = property.Code,
                    Item = property.ValueType.ArrayDefinitionTypeDefinition!.ItemType.Code
                })).ToArrayAsync(token).ConfigureAwait(false);
        var items = new HashSet<(long, string)>();
        foreach (var row in rows)
        {
            var reference = (row.Version, row.Owner, row.Field);
            if (references.Contains(reference))
            {
                var item = (row.Version, row.Item);
                items.Add(item);
            }
        }
        return items;
    }

    internal sealed record Placement(FormField Field, string Owner, string[] Path);

    internal static async Task<Dictionary<FieldReference, FieldDefinition>> ResolveAsync(
        ContentDbContext database,
        Designer designer,
        CancellationToken token)
    {
        var references = designer.Types.SelectMany(References).Select(item => item.FieldRef!).Distinct().ToArray();
        if (references.Length == 0)
        {
            return [];
        }

        var pins = references.ToDictionary(item => item, item =>
        {
            var version = ContentIdentifiers.Positive(item.Version, "version");
            if (item.Version != ContentIdentifiers.Format(version))
            {
                throw new ContentRequestException(ContentError.InvalidRequest, "Проверьте номер версии поля.");
            }
            return (item.PublicId, version);
        });
        var versions = pins.Values.ToArray();
        var index = await FieldStore.ResolveVersionsAsync(database, versions, true, token).ConfigureAwait(false);
        var ids = index.Values.ToArray();
        var definitions = await DesignStore.ReadDesignsAsync<FieldDefinition>(database, ids, token).ConfigureAwait(false);
        return pins.ToDictionary(pin => pin.Key, pin => definitions[index[pin.Value]]);
    }

    private static HashSet<(string, string)> NestedLists(
        Designer designer,
        IReadOnlyDictionary<FieldReference, FieldDefinition> definitions,
        IReadOnlyDictionary<string, FieldDefinition> children,
        IReadOnlyDictionary<string, SchemaTypeDraft> types)
    {
        var forms = designer.Types.ToDictionary(form => form.Code);
        var nested = new HashSet<(string, string)>();
        foreach (var owner in designer.Types)
        {
            foreach (var placement in References(owner))
            {
                var field = definitions[placement.FieldRef!];
                if (field.Kind != "list")
                {
                    continue;
                }
                var property = types[owner.Code].Properties.Single(item => item.Code == placement.Code);
                var array = types[property.ValueTypeCode];
                if (array.ItemTypeCode is not string itemCode || !forms.TryGetValue(itemCode, out var itemForm)
                    || itemForm.Role != "element")
                {
                    throw Incompatible(field);
                }
                var allowed = NestedMembers(field, children);
                var members = types[itemCode].Properties.Where(member => member.Code.StartsWith("children_", StringComparison.Ordinal))
                    .ToDictionary(member => member.Code);
                if (members.Count != allowed.Count)
                {
                    throw Incompatible(field);
                }
                var references = References(itemForm).ToDictionary(control => control.Code);
                foreach (var (pin, code) in allowed)
                {
                    if (!members.TryGetValue(code, out var member) || member.IsRequired
                        || !references.TryGetValue(code, out var bound) || bound.FieldRef is not { } target
                        || pin != $"{target.PublicId:D}@{target.Version}")
                    {
                        throw Incompatible(field);
                    }
                    var key = (itemCode, code);
                    nested.Add(key);
                }
            }
        }
        return nested;
    }

    internal static Dictionary<string, string> NestedMembers(
        FieldDefinition list,
        IReadOnlyDictionary<string, FieldDefinition> children)
    {
        var members = new Dictionary<string, string>();
        if (list.Level == 3)
        {
            for (var index = 0; index < list.Rules!.Count; index++)
            {
                var id = list.Rules[index].Id;
                if (children[id].Kind == "list")
                {
                    members[id] = $"children_{index}";
                }
            }
        }
        return members;
    }

    private static void ValidateProperty(
        FieldDefinition field,
        SchemaPropertyDraft property,
        IReadOnlyDictionary<string, SchemaTypeDraft> types,
        bool conditional,
        bool widget)
    {
        var required = field.Required && !conditional;
        if (widget && required != property.IsRequired)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Проверьте обязательные поля и условия их отображения.");
        }
        if (required && !property.IsRequired)
        {
            throw Incompatible(field);
        }

        var type = types[property.ValueTypeCode];
        var rules = property.Rules.Concat(type.Rules).ToList();
        var list = field.Kind == "list";
        if (field.Many || list)
        {
            if (type.Kind != "array")
            {
                throw Incompatible(field);
            }
            var min = list ? field.Min : field.ManyMin;
            var max = list ? field.Max : field.ManyMax;
            CheckRule(field, rules, "min_items", "integer", min);
            CheckRule(field, rules, "max_items", "integer", max);
            if (widget && rules.Count > 0)
            {
                throw Incompatible(field);
            }
            type = types[type.ItemTypeCode!];
            rules = type.Rules.ToList();
        }

        var expected = field.Kind switch
        {
            "flag" => "boolean",
            "number" when field.Format == "decimal" => "decimal",
            "number" => "integer",
            "list" => "object",
            _ => "text"
        };
        if (type.Kind != expected || widget && field.Kind != "options" && type.Enumeration is not null)
        {
            throw Incompatible(field);
        }
        switch (field.Kind)
        {
            case "text":
            case "email":
                CheckRule(field, rules, "min_length", "integer", field.Min);
                CheckRule(field, rules, "max_length", "integer", field.Max);
                CheckRule(field, rules, "pattern", "text", field.Pattern);
                break;
            case "number":
                CheckRule(field, rules, "minimum", "decimal", field.Min);
                CheckRule(field, rules, "maximum", "decimal", field.Max);
                break;
            case "options":
                var codes = field.Pairs!.Select(pair => pair[1]);
                CheckChoices(field, type, codes);
                break;
            case "list":
                var members = type.Properties.ToDictionary(member => member.Code);
                var staticLink = field.StaticItems && field.Level != 3;
                if (!members.TryGetValue("type", out var tag) || !tag.IsRequired || types[tag.ValueTypeCode].Kind != "text"
                    || !members.TryGetValue("value", out var value) || !value.IsRequired || types[value.ValueTypeCode].Kind != "text"
                    || (widget || staticLink) && staticLink != members.ContainsKey("static_id")
                    || members.TryGetValue("static_id", out var source) && (source.IsRequired || types[source.ValueTypeCode].Kind != "text"))
                {
                    throw Incompatible(field);
                }
                if (widget)
                {
                    foreach (var member in members.Values.Where(item => item.Code is "type" or "value" or "static_id"))
                    {
                        var helper = types[member.ValueTypeCode];
                        if (member.Rules.Length > 0 || helper.Rules.Length > 0 || member.Code != "type" && helper.Enumeration is not null)
                        {
                            throw Incompatible(field);
                        }
                    }
                }
                var targets = field.Rules!.Select(rule => rule.Id);
                CheckChoices(field, types[tag.ValueTypeCode], targets);
                break;
        }
        if (widget && rules.Count > 0)
        {
            throw Incompatible(field);
        }
    }

    private static void CheckChoices(
        FieldDefinition field,
        SchemaTypeDraft type,
        IEnumerable<string> values)
    {
        var keys = values.Select(value => "text\0" + value).ToHashSet(StringComparer.Ordinal);
        var actual = type.Enumeration?.Select(item => item.Key);
        if (actual is null || !keys.SetEquals(actual))
        {
            throw Incompatible(field);
        }
    }

    private static void CheckRule(
        FieldDefinition field,
        List<SchemaRuleDraft> rules,
        string code,
        string kind,
        string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }
        var literal = new LiteralDto(kind, value);
        var key = SchemaDefinitionDraft.LiteralKey(literal);
        var index = rules.FindIndex(rule => rule.Code == code && rule.Argument.Key == key);
        if (index >= 0)
        {
            rules.RemoveAt(index);
        }
        else if (value != "0" || code is not ("min_items" or "min_length"))
        {
            throw Incompatible(field);
        }
    }

    private static ContentRequestException Incompatible(FieldDefinition field) =>
        new(ContentError.InvalidRequest, $"Восстановите тип и ограничения поля «{field.Name}» или снимите привязку.");
}
