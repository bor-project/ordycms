using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class WidgetSchema
{
    internal const string Prefix = "ordy_widget_";

    internal static void ValidateCreation(string modelCode, WidgetDefinition? widget)
    {
        if (widget is null)
        {
            if (modelCode.StartsWith(Prefix, StringComparison.Ordinal))
            {
                throw Invalid("Начало кода ordy_widget_ зарезервировано для виджетов.");
            }
            return;
        }

        SchemaDefinitionDraft.ValidateCode(widget.Code, "Widget code");
        if (modelCode != Prefix + widget.Code)
        {
            throw Invalid("Код схемы не совпадает с кодом виджета. Обновите страницу и повторите сохранение.");
        }
    }

    internal static void ValidateRevision(WidgetDefinition? basis, WidgetDefinition? widget)
    {
        if ((basis is null) != (widget is null) || basis?.Code != widget?.Code)
        {
            throw Invalid("Для другого кода или типа схемы создайте новый виджет.");
        }
    }

    internal static FormType Root(Designer designer) =>
        designer.Types.SingleOrDefault(form => form.Code == designer.Widget!.Code)
        ?? throw Invalid("Добавьте форму с кодом виджета.");

    internal static async Task<HashSet<string>> ValidateAsync(
        ContentDbContext database,
        Designer designer,
        Designer? basis,
        IReadOnlyDictionary<string, SchemaTypeDraft> types,
        IReadOnlyDictionary<FieldReference, FieldDefinition> definitions,
        CancellationToken token)
    {
        if (designer.Widget is not { } widget)
        {
            return [];
        }

        var root = Root(designer);
        ValidateStructure(designer, root, types);
        var members = root.Tabs[0].Groups[0].Fields;
        var fields = new Dictionary<string, FieldDefinition>();
        var pins = new HashSet<FieldReference>();
        foreach (var member in members)
        {
            if (member.FieldRef is not { } pin || !pins.Add(pin))
            {
                throw Invalid("Выберите разные поля из каталога.");
            }
            var definition = definitions[pin];
            if (definition.Code != member.Code || definition.Name != member.Label)
            {
                throw Invalid("Название или код не совпадает с версией поля. Выберите поле заново.");
            }
            fields.Add(member.Code, definition);
        }

        WidgetConditionRules.Validate(widget.Conditions, fields);
        if (basis is not null)
        {
            var previous = Root(basis);
            var retained = FieldBindings.References(previous).Select(member => member.FieldRef!);
            pins.ExceptWith(retained);
        }
        if (pins.Count > 0)
        {
            var selected = pins.Select(pin => (pin.PublicId, pin.Version)).ToHashSet();
            const string message = "Выберите опубликованные версии добавляемых или изменённых полей.";
            await DesignCatalog.RequirePublishedAsync(database, selected, message, token).ConfigureAwait(false);
        }

        return widget.Conditions.Where(rule => rule.Effect is "show" or "hide")
            .Select(rule => rule.Field).ToHashSet();
    }

    private static void ValidateStructure(
        Designer designer,
        FormType root,
        IReadOnlyDictionary<string, SchemaTypeDraft> types)
    {
        if (designer.Areas.Count > 0 || designer.Blocks.Count > 0 || designer.Editors.Count > 0)
        {
            throw Invalid("Для виджета выберите только поля из каталога.");
        }

        foreach (var form in designer.Types)
        {
            if (form.Role != "element" || form.Children.Count > 0 || form.Compositions.Count > 0
                || form.Tabs.Count != 1 || form.Tabs[0].Groups.Count != 1 || form.Tabs[0].Groups[0].Fields.Count == 0)
            {
                throw Invalid("Разместите поля виджета в одной группе. Добавьте хотя бы одно поле.");
            }
            if (form.Code == root.Code)
            {
                continue;
            }

            foreach (var member in form.Tabs[0].Groups[0].Fields)
            {
                var valid = member.FieldRef is null
                    ? member.Code is "type" or "value" or "static_id"
                    : member.Code.StartsWith("children_", StringComparison.Ordinal);
                if (!valid)
                {
                    throw Invalid("Состав списка изменён. Выберите поле списка заново.");
                }
            }
        }

        var pending = new Stack<string>();
        var reached = new HashSet<string>();
        pending.Push(root.Code);
        while (pending.TryPop(out var code))
        {
            if (reached.Add(code))
            {
                foreach (var child in types[code].Dependencies())
                {
                    if (child == root.Code)
                    {
                        throw Invalid("Поле виджета не может ссылаться на сам виджет.");
                    }
                    pending.Push(child);
                }
            }
        }
        if (reached.Count != types.Count)
        {
            throw Invalid("Уберите типы, которые не используются в полях виджета.");
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
