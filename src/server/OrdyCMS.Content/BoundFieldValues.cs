using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal static class BoundFieldValues
{
    internal static async Task ValidateAsync(
        ContentDbContext database,
        ContentRevision revision,
        Designer designer,
        MediaFields media,
        ContentOptions options,
        CancellationToken token)
    {
        if (designer.Site is not null || designer.Blueprint?.Kind == "site")
        {
            await SiteValues.ValidateAsync(database, revision.Id, token).ConfigureAwait(false);
        }
        if (designer.Blueprint is { } blueprint)
        {
            await BlueprintValues.ValidateAsync(database, revision.Id, blueprint, media, token).ConfigureAwait(false);
            return;
        }
        var definitions = await FieldBindings.ResolveAsync(database, designer, token).ConfigureAwait(false);
        if (definitions.Count == 0)
        {
            return;
        }

        var bindings = new Dictionary<(string Owner, string Property), FieldDefinition>();
        var forms = designer.Types.ToDictionary(form => form.Code);
        var children = await FieldDefinitionValidator.ResolveListFieldsAsync(database, definitions.Values, token)
            .ConfigureAwait(false);
        var hidden = await WidgetConditionValues.ValidateAsync(database, revision.Id, designer, forms, definitions, token)
            .ConfigureAwait(false);
        foreach (var form in designer.Types)
        {
            foreach (var field in FieldBindings.EffectiveReferences(form, forms))
            {
                var definition = definitions[field.FieldRef!];
                media.Add(form.Code, field.Code, definition, children);
                if (definition.Kind == "list" || FieldDefinitionValidator.NeedsScalarCheck(definition))
                {
                    bindings[(form.Code, field.Code)] = definition;
                }
            }
        }
        if (bindings.Count == 0)
        {
            return;
        }
        var owners = bindings.Keys.Select(key => key.Owner).Distinct().ToArray();
        var names = bindings.Keys.Select(key => key.Property).Distinct().ToArray();
        var rows = await database.ObjectMembers.AsNoTracking()
            .Where(member => member.ObjectValue.ContentRevisionId == revision.Id
                && owners.Contains(member.ObjectValue.TypeDefinition.Code) && names.Contains(member.PropertyDefinition.Code))
            .Select(member => new
            {
                member.ObjectValueId,
                Owner = member.ObjectValue.TypeDefinition.Code,
                member.PropertyDefinition.Code,
                member.MemberValueId,
                Text = member.MemberValue.LiteralValue!.LiteralText!.Value
            }).ToArrayAsync(token).ConfigureAwait(false);
        var lists = new HashSet<(long ValueId, FieldDefinition Field)>();
        var arrays = new HashSet<(long ValueId, FieldDefinition Field)>();
        foreach (var row in rows)
        {
            var key = (row.Owner, row.Code);
            var member = (row.ObjectValueId, row.Code);
            if (hidden.Contains(member) || !bindings.TryGetValue(key, out var field))
            {
                continue;
            }
            if (field.Kind == "list")
            {
                var list = (row.MemberValueId, field);
                lists.Add(list);
            }
            else if (field.Many)
            {
                var array = (row.MemberValueId, field);
                arrays.Add(array);
            }
            else
            {
                var input = row.Text ?? string.Empty;
                FieldDefinitionValidator.ValidateScalar(database, field, input);
            }
        }
        if (arrays.Count != 0)
        {
            var keys = arrays.Select(pair => pair.ValueId).Distinct().ToArray();
            var items = await database.ArrayItems.AsNoTracking()
                .Where(item => keys.Contains(item.ArrayValueId))
                .Select(item => new { item.ArrayValueId, Text = item.ItemValue.LiteralValue!.LiteralText!.Value })
                .ToArrayAsync(token).ConfigureAwait(false);
            var contents = items.ToLookup(item => item.ArrayValueId);
            foreach (var array in arrays)
            {
                foreach (var item in contents[array.ValueId])
                {
                    var input = item.Text ?? string.Empty;
                    FieldDefinitionValidator.ValidateScalar(database, array.Field, input);
                }
            }
        }
        if (lists.Count == 0)
        {
            return;
        }

        var ids = lists.Select(row => row.ValueId).Distinct().ToArray();
        var data = await database.ArrayItems.AsNoTracking().Where(item => ids.Contains(item.ArrayValueId))
            .Select(item => new ListEntry
            {
                ListId = item.ArrayValueId,
                ValueId = item.ItemValueId,
                Type = item.ItemValue.ObjectMemberObjectValues.Where(member => member.PropertyDefinition.Code == "type")
                    .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault(),
                Value = item.ItemValue.ObjectMemberObjectValues.Where(member => member.PropertyDefinition.Code == "value")
                    .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault(),
                Children = item.ItemValue.ObjectMemberObjectValues
                    .Where(member => member.PropertyDefinition.Code.StartsWith("children_"))
                    .Select(member => member.PropertyDefinition.Code).ToArray(),
                Source = item.ItemValue.ObjectMemberObjectValues.Where(member => member.PropertyDefinition.Code == "static_id")
                    .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault()
            })
            .ToArrayAsync(token).ConfigureAwait(false);
        var values = data.ToLookup(item => item.ListId);
        var sources = new Dictionary<Guid, string>();
        var scalars = new Dictionary<string, List<string>>();
        foreach (var list in lists)
        {
            var entries = values[list.ValueId];
            var nested = FieldBindings.NestedMembers(list.Field, children);
            ValidateEntries(list.Field, entries, sources, nested, scalars);
        }
        foreach (var (pin, inputs) in scalars)
        {
            var child = children[pin];
            await FieldDefinitionValidator.ValidateListValuesAsync(database, child, inputs, options, token).ConfigureAwait(false);
        }
        await StaticFieldItems.ValidateAsync(database, revision.ContentItemId, sources, token).ConfigureAwait(false);
    }

    private static void ValidateEntries(
        FieldDefinition field,
        IEnumerable<ListEntry> entries,
        Dictionary<Guid, string> expected,
        IReadOnlyDictionary<string, string> nested,
        Dictionary<string, List<string>> scalars)
    {
        var counts = field.Rules!.ToDictionary(rule => rule.Id, _ => 0);
        var instances = new HashSet<long>();
        var sources = new HashSet<Guid>();
        foreach (var item in entries)
        {
            if (item.Type is null || !counts.ContainsKey(item.Type))
            {
                throw new ContentRequestException(ContentError.InvalidRequest, "Выберите разрешённый тип элемента списка.");
            }
            counts[item.Type]++;
            if (nested.TryGetValue(item.Type, out var selected))
            {
                if (item.Children.Length != 1 || item.Children[0] != selected || item.Value != "")
                {
                    throw new ContentRequestException(ContentError.InvalidRequest,
                        "Заполните вложенный список выбранного типа и уберите лишние значения.");
                }
            }
            else if (item.Children.Length > 0)
            {
                throw new ContentRequestException(ContentError.InvalidRequest, "Уберите вложенный список другого типа.");
            }
            else if (field.Level == 3)
            {
                if (!scalars.TryGetValue(item.Type, out var inputs))
                {
                    inputs = [];
                    scalars[item.Type] = inputs;
                }
                var value = item.Value ?? string.Empty;
                inputs.Add(value);
            }
            if (!field.Repeats && !instances.Add(item.ValueId))
            {
                throw new ContentRequestException(ContentError.InvalidRequest, "Уберите повторяющийся экземпляр из списка.");
            }
            if (item.Source is not null)
            {
                if (field.Level == 3 || !field.StaticItems || !Guid.TryParseExact(item.Source, "D", out var id)
                    || !field.Repeats && !sources.Add(id) || expected.TryGetValue(id, out var type) && type != item.Type)
                {
                    throw new ContentRequestException(ContentError.InvalidRequest, "Проверьте статические ссылки и повторы в списке.");
                }
                expected[id] = item.Type;
            }
        }
        foreach (var rule in field.Rules!)
        {
            var count = counts[rule.Id];
            var minimum = string.IsNullOrEmpty(rule.Min) ? 0 : int.Parse(rule.Min, CultureInfo.InvariantCulture);
            var maximum = string.IsNullOrEmpty(rule.Max) ? int.MaxValue : int.Parse(rule.Max, CultureInfo.InvariantCulture);
            if (count < minimum || count > maximum)
            {
                throw new ContentRequestException(ContentError.InvalidRequest,
                    $"Проверьте количество элементов каждого типа в списке «{field.Name}».");
            }
        }
    }

    private sealed record ListEntry
    {
        public long ListId { get; init; }
        public long ValueId { get; init; }
        public string? Type { get; init; }
        public string? Source { get; init; }
        public string? Value { get; init; }
        public required string[] Children { get; init; }
    }
}
