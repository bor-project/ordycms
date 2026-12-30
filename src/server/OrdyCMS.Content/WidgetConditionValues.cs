using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class WidgetConditionValues
{
    internal static async Task<HashSet<(long, string)>> ValidateAsync(
        ContentDbContext database,
        long revisionId,
        Designer designer,
        IReadOnlyDictionary<string, FormType> forms,
        IReadOnlyDictionary<FieldReference, FieldDefinition> definitions,
        CancellationToken token)
    {
        var scopes = new Dictionary<(string Page, string Slot), Scope>();
        var types = new Dictionary<string, RuleSet>();
        if (designer.Widget is { Conditions.Count: > 0 } widget)
        {
            var key = ("", "");
            AddScope(key, null, widget.Code, widget.Conditions);
        }
        else if (designer.Page is { } page)
        {
            AddPage("", null, page.Slots);
        }
        else if (designer.Site is { } site)
        {
            foreach (var node in site.Nodes)
            {
                AddPage(node.Code, node.Label, node.Slots!);
            }
        }
        if (scopes.Count == 0)
        {
            return [];
        }

        var conditions = types.Values.SelectMany(type => type.Conditions).ToArray();
        var sources = conditions.Select(rule => rule.Source).ToHashSet();
        var targets = conditions.Select(rule => rule.Field);
        var relevant = sources.Union(targets).ToArray();
        var slots = scopes.Keys.Select(key => key.Slot).Distinct().ToArray();
        var pages = scopes.Keys.Select(key => key.Page).Distinct().ToArray();
        var roots = database.ContentRoots.AsNoTracking().Where(root => root.ContentRevisionId == revisionId);
        var members = roots.SelectMany(root => root.RootValue.ObjectMemberObjectValues);
        var owners = designer.Site is not null
            ? members.Where(node => pages.Contains(node.PropertyDefinition.Code) && node.MemberValue.ContentRevisionId == revisionId)
                .SelectMany(node => node.MemberValue.ObjectMemberObjectValues.Where(slot => slots.Contains(slot.PropertyDefinition.Code)),
                    (node, slot) => new { Page = node.PropertyDefinition.Code, Slot = slot.PropertyDefinition.Code, Value = slot.MemberValue })
            : designer.Page is not null
                ? members.Where(member => slots.Contains(member.PropertyDefinition.Code))
                    .Select(member => new { Page = "", Slot = member.PropertyDefinition.Code, Value = member.MemberValue })
                : roots.Select(root => new { Page = "", Slot = "", Value = root.RootValue });
        var occurrences = await owners.Where(owner => owner.Value.ContentRevisionId == revisionId && owner.Value.InstanceReference == null)
            .Select(owner => new
            {
                owner.Page,
                owner.Slot,
                owner.Value.Id,
                Members = owner.Value.ObjectMemberObjectValues
                    .Where(member => relevant.Contains(member.PropertyDefinition.Code))
                    .Select(member => new Member
                    {
                        Code = member.PropertyDefinition.Code,
                        ValueId = member.MemberValueId,
                        Flag = (bool?)member.MemberValue.LiteralValue!.LiteralBoolean!.Value,
                        Text = member.MemberValue.LiteralValue!.LiteralText!.Value,
                        HasItems = member.MemberValue.ArrayItemArrayValues.Any()
                    }).ToArray()
            }).ToArrayAsync(token).ConfigureAwait(false);
        var choices = occurrences.SelectMany(owner => owner.Members)
            .Where(member => member.HasItems && sources.Contains(member.Code))
            .Select(member => member.ValueId).Distinct().ToArray();
        var options = new HashSet<(long, string)>();
        if (choices.Length > 0)
        {
            var selected = await database.ArrayItems.AsNoTracking().Where(item => choices.Contains(item.ArrayValueId))
                .Select(item => new { item.ArrayValueId, item.ItemValue.LiteralValue!.LiteralText!.Value })
                .ToArrayAsync(token).ConfigureAwait(false);
            foreach (var item in selected)
            {
                var option = (item.ArrayValueId, item.Value);
                options.Add(option);
            }
        }

        var hidden = new HashSet<(long, string)>();
        foreach (var owner in occurrences)
        {
            var key = (owner.Page, owner.Slot);
            if (!scopes.TryGetValue(key, out var scope))
            {
                continue;
            }
            var values = owner.Members.ToDictionary(member => member.Code);
            Validate(owner.Id, scope, values, options, hidden);
        }
        return hidden;

        void AddPage(string node, string? label, IReadOnlyList<PageSlot> placements)
        {
            foreach (var slot in placements)
            {
                if (slot.Conditions is { Count: > 0 })
                {
                    var path = label is null ? slot.Label : $"{label} / {slot.Label}";
                    var key = (node, slot.Code);
                    AddScope(key, path, slot.TypeCode!, slot.Conditions);
                }
            }
        }

        void AddScope(
            (string, string) key,
            string? label,
            string type,
            IReadOnlyList<WidgetCondition> rules)
        {
            if (!types.TryGetValue(type, out var ruleSet))
            {
                var references = FieldBindings.References(forms[type]);
                var fields = references.ToDictionary(field => field.Code, field => definitions[field.FieldRef!]);
                ruleSet = new RuleSet(rules, fields);
                types.Add(type, ruleSet);
            }
            var scope = new Scope(label, ruleSet);
            scopes.Add(key, scope);
        }
    }

    internal static void Validate(
        long ownerId,
        Scope scope,
        IReadOnlyDictionary<string, Member> values,
        HashSet<(long, string)> options,
        HashSet<(long, string)> hidden)
    {
        var fields = scope.Rules.Fields;
        var rules = scope.Rules.Conditions.ToLookup(rule => rule.Field);
        var visibility = new Dictionary<string, bool>();
        foreach (var group in rules)
        {
            var code = group.Key;
            if (!Visible(code))
            {
                var key = (ownerId, code);
                hidden.Add(key);
                continue;
            }

            var field = fields[code];
            if (!field.Required && !group.Any(rule => rule.Effect == "require" && Matches(rule)))
            {
                continue;
            }

            var present = values.TryGetValue(code, out var value)
                && (field.Many || field.Kind == "list"
                    ? value.HasItems
                    : value.Text is null || !string.IsNullOrWhiteSpace(value.Text));
            if (!present)
            {
                var message = scope.Label is null
                    ? $"Заполните поле «{field.Name}» в виджете."
                    : $"Заполните поле «{field.Name}» в виджете «{scope.Label}».";
                throw new ContentRequestException(ContentError.InvalidRequest, message);
            }
        }

        bool Visible(string code)
        {
            if (visibility.TryGetValue(code, out var known))
            {
                return known;
            }
            var group = rules[code];
            var shown = !group.Any(rule => rule.Effect == "show")
                || group.Any(rule => rule.Effect == "show" && Matches(rule));
            var visible = shown && !group.Any(rule => rule.Effect == "hide" && Matches(rule));
            visibility[code] = visible;
            return visible;
        }

        bool Matches(WidgetCondition rule)
        {
            if (!values.TryGetValue(rule.Source, out var value) || !Visible(rule.Source))
            {
                return false;
            }
            var option = (value.ValueId, rule.Value);
            return fields[rule.Source].Kind switch
            {
                "flag" => value.Flag == (rule.Value == "true"),
                "options" when fields[rule.Source].Many => options.Contains(option),
                _ => value.Text == rule.Value
            };
        }
    }

    internal sealed record Scope(string? Label, RuleSet Rules);

    internal sealed record RuleSet(
        IReadOnlyList<WidgetCondition> Conditions,
        IReadOnlyDictionary<string, FieldDefinition> Fields);

    internal sealed record Member
    {
        public required string Code { get; init; }
        public long ValueId { get; init; }
        public bool? Flag { get; init; }
        public string? Text { get; init; }
        public bool HasItems { get; init; }
    }
}
