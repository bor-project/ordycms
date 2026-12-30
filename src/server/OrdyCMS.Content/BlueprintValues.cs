using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class BlueprintValues
{
    internal static IEnumerable<RegionRule> Regions(Blueprint type)
    {
        foreach (var region in type.Regions ?? [])
        {
            yield return region.Code == "children"
                ? region with { Children = type.Children, Min = type.Min, Max = type.Max }
                : region;
        }
    }

    internal static IEnumerable<ChildRule> Children(Blueprint type)
    {
        foreach (var child in Regions(type).SelectMany(region => region.Children))
        {
            yield return child;
            foreach (var nested in Children(child.Target!))
            {
                yield return nested;
            }
        }
    }

    internal static async Task ValidateAsync(
        ContentDbContext database,
        long revisionId,
        Blueprint root,
        MediaFields media,
        CancellationToken token)
    {
        var index = Children(root).DistinctBy(child => child.TypeCode)
            .ToDictionary(child => child.TypeCode!, child => child.Target!);
        index.Add(root.Code, root);
        foreach (var (owner, type) in index)
        {
            foreach (var field in type.Fields)
            {
                media.Add(owner, field.Code, field);
            }
        }
        var codes = index.Keys.ToArray();
        var owners = await database.DataValues.AsNoTracking()
            .Where(value => value.ContentRevisionId == revisionId && value.InstanceReference == null
                && codes.Contains(value.TypeDefinition.Code))
            .Select(value => new
            {
                value.Id,
                value.TypeDefinition.Code,
                Members = value.ObjectMemberObjectValues.Select(member => new WidgetConditionValues.Member
                {
                    Code = member.PropertyDefinition.Code,
                    ValueId = member.MemberValueId,
                    Flag = (bool?)member.MemberValue.LiteralValue!.LiteralBoolean!.Value,
                    Text = member.MemberValue.LiteralValue!.LiteralText!.Value,
                    HasItems = member.MemberValue.ArrayItemArrayValues.Any()
                }).ToArray()
            }).ToArrayAsync(token).ConfigureAwait(false);
        var arrays = owners.SelectMany(row => row.Members).Where(member => member.HasItems)
            .Select(member => member.ValueId).Distinct().ToArray();
        var rows = await database.ArrayItems.AsNoTracking().Where(item => arrays.Contains(item.ArrayValueId))
            .OrderBy(item => item.Position)
            .Select(item => new
            {
                item.ArrayValueId,
                Text = item.ItemValue.LiteralValue!.LiteralText!.Value,
                Parts = item.ItemValue.ObjectMemberObjectValues.Select(member => new Part
                {
                    Code = member.PropertyDefinition.Code,
                    Text = member.MemberValue.LiteralValue!.LiteralText!.Value,
                    Number = (long?)member.MemberValue.LiteralValue!.LiteralInteger!.Value
                }).ToArray()
            }).ToArrayAsync(token).ConfigureAwait(false);
        var choices = rows.Where(row => row.Text != null).Select(row => (row.ArrayValueId, row.Text!)).ToHashSet();
        var entries = rows.ToLookup(row => row.ArrayValueId, row => row.Parts);
        var texts = rows.ToLookup(row => row.ArrayValueId, row => row.Text);
        var hidden = new HashSet<(long, string)>();
        foreach (var owner in owners)
        {
            var definition = index[owner.Code];
            var values = owner.Members.ToDictionary(member => member.Code);
            if (definition.Conditions is { Count: > 0 })
            {
                var fields = definition.Fields.ToDictionary(field => field.Code);
                var rules = new WidgetConditionValues.RuleSet(definition.Conditions, fields);
                var scope = new WidgetConditionValues.Scope(definition.Name, rules);
                WidgetConditionValues.Validate(owner.Id, scope, values, choices, hidden);
            }
            foreach (var field in definition.Fields)
            {
                var key = (owner.Id, field.Code);
                if (hidden.Contains(key) || !values.TryGetValue(field.Code, out var value))
                {
                    continue;
                }
                if (field.Required && field.Many && !value.HasItems)
                {
                    var message = $"Заполните поле «{field.Name}».";
                    throw Invalid(message);
                }
                if (!FieldDefinitionValidator.NeedsScalarCheck(field))
                {
                    continue;
                }
                if (field.Many)
                {
                    foreach (var entry in texts[value.ValueId])
                    {
                        var input = entry ?? "";
                        FieldDefinitionValidator.ValidateScalar(database, field, input);
                    }
                }
                else
                {
                    var input = value.Text ?? "";
                    FieldDefinitionValidator.ValidateScalar(database, field, input);
                }
            }
            var regions = Regions(definition).ToArray();
            if (definition.Kind != "widget")
            {
                var layout = entries[values["skeleton"].ValueId].ToArray();
                ValidateSkeleton(regions, layout, definition.AllowLayout);
            }
            foreach (var region in regions)
            {
                var pages = definition.Kind == "site" && region.Code == "children";
                var items = entries[values[region.Code].ValueId].ToArray();
                ValidateRegion(region, items, pages);
            }
        }
    }

    private static void ValidateSkeleton(
        RegionRule[] regions,
        Part[][] rows,
        bool editable)
    {
        var pending = regions.Select(region => region.Code).ToHashSet();
        for (var index = 0; index < rows.Length; index++)
        {
            var key = rows[index].SingleOrDefault(part => part.Code == "key")?.Text;
            var width = rows[index].SingleOrDefault(part => part.Code == "width")?.Number;
            if (key is null || !pending.Remove(key) || width is not (>= 1 and <= 12))
            {
                throw Invalid("Проверьте состав и ширину областей разметки.");
            }
            if (!editable && (regions[index].Code != key || regions[index].Width != width))
            {
                throw Invalid("Восстановите разметку, заданную в схеме.");
            }
        }
        if (pending.Count != 0)
        {
            throw Invalid("Добавьте недостающие области разметки.");
        }
    }

    private static void ValidateRegion(RegionRule region, Part[][] rows, bool pages)
    {
        if (rows.Length < region.Min || rows.Length > region.Max)
        {
            var message = $"В области «{region.Name}» должно быть от {region.Min} до {region.Max} элементов.";
            throw Invalid(message);
        }
        var counts = region.Children.ToDictionary(rule => rule.Target!.Code, _ => 0);
        var paths = new HashSet<string>();
        foreach (var row in rows)
        {
            var selected = row.Where(part => !pages || part.Code != "path").ToArray();
            if (selected.Length != 1 || !counts.TryGetValue(selected[0].Code, out var count))
            {
                throw Invalid("Для каждого элемента списка выберите один разрешённый тип.");
            }
            counts[selected[0].Code] = count + 1;
            if (pages)
            {
                var path = row.SingleOrDefault(part => part.Code == "path")?.Text;
                if (path is null || !ValidPath(path) || !paths.Add(path))
                {
                    throw Invalid("Укажите разные адреса страниц, например / и /news.");
                }
            }
        }
        if (pages && !paths.Contains("/"))
        {
            throw Invalid("Укажите адрес / для главной страницы.");
        }
        foreach (var rule in region.Children)
        {
            var count = counts[rule.Target!.Code];
            if (rule.Required && count == 0 || rule.Unique && count > 1)
            {
                var message = $"Проверьте количество элементов «{rule.Target.Name}» в области «{region.Name}».";
                throw Invalid(message);
            }
        }
    }

    private static bool ValidPath(string path)
    {
        if (path == "/")
        {
            return true;
        }
        if (path.Length is < 2 or > 512 || path[0] != '/')
        {
            return false;
        }
        var pieces = path[1..].Split('/');
        return pieces.Length <= 12 && pieces.All(part => part.Length is >= 1 and <= 80
            && part[0] != '-' && part[^1] != '-' && !part.Contains("--", StringComparison.Ordinal)
            && part.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'));
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);

    private sealed record Part
    {
        public required string Code { get; init; }
        public string? Text { get; init; }
        public long? Number { get; init; }
    }
}
