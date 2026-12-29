using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

internal static class WidgetConditionRules
{
    internal static void Validate(
        IReadOnlyList<WidgetCondition> conditions,
        IReadOnlyDictionary<string, FieldDefinition> fields)
    {
        if (conditions is null || conditions.Count > 128)
        {
            throw Invalid("Укажите до 128 условий виджета.");
        }

        var groups = new Dictionary<(string Source, string Value, string Field), HashSet<string>>();
        foreach (var rule in conditions)
        {
            if (rule is null || string.IsNullOrEmpty(rule.Source) || string.IsNullOrEmpty(rule.Field)
                || rule.Source == rule.Field || !fields.TryGetValue(rule.Source, out var source)
                || !fields.TryGetValue(rule.Field, out var field))
            {
                throw Invalid("Выберите два разных поля из состава виджета.");
            }
            if (rule.Effect is not ("show" or "hide" or "require"))
            {
                throw Invalid("Выберите действие для условия виджета.");
            }
            if (rule.Effect == "require" && field.Kind is "computed" or "join")
            {
                throw Invalid("Для обязательного ввода выберите редактируемое поле.");
            }
            var valid = source.Kind switch
            {
                "flag" => rule.Value is "true" or "false",
                "options" => source.Pairs!.Any(pair => pair[1] == rule.Value),
                _ => false
            };
            if (!valid)
            {
                throw Invalid("Укажите значение логического поля или вариант перечисления из выбранной версии.");
            }

            var key = (rule.Source, rule.Value, rule.Field);
            if (!groups.TryGetValue(key, out var effects))
            {
                effects = [];
                groups.Add(key, effects);
            }
            if (!effects.Add(rule.Effect))
            {
                throw Invalid("Уберите повторяющееся условие виджета.");
            }
            if (effects.Count > 1 && effects.Contains("hide"))
            {
                throw Invalid("Проверьте условия. Скрытое поле нельзя одновременно показывать или требовать.");
            }
        }

        var dependencies = conditions.ToLookup(rule => rule.Field, rule => rule.Source);
        var visiting = new HashSet<string>();
        var complete = new HashSet<string>();
        foreach (var field in dependencies)
        {
            Visit(field.Key);
        }

        void Visit(string code)
        {
            if (complete.Contains(code))
            {
                return;
            }
            if (!visiting.Add(code))
            {
                throw Invalid("Поля в условиях зависят друг от друга по кругу. Уберите одну из зависимостей.");
            }
            foreach (var source in dependencies[code])
            {
                Visit(source);
            }
            visiting.Remove(code);
            complete.Add(code);
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
