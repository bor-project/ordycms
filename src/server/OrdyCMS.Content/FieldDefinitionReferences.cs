using System.Globalization;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static partial class FieldDefinitionValidator
{
    private sealed record Pin(Guid PublicId, long Version, string? TypeCode);

    private static async Task ValidateReferencesAsync(
        ContentDbContext database,
        Guid? publicId,
        FieldDefinition field,
        ContentOptions options,
        CancellationToken token)
    {
        if (field.Kind == "list")
        {
            await ValidateListAsync(database, publicId, field, options, token).ConfigureAwait(false);
            return;
        }

        if (field.Kind is "relationship" or "join")
        {
            var depth = field.MaxDepth ?? "1";
            var levels = Whole(depth);
            var withinLimit = levels <= 12;
            Require(withinLimit, "Укажите глубину раскрытия от 0 до 12.");
            var filter = field.Filter is null or "all" or "static" or "current";
            Require(filter, "Выберите фильтр объектов.");
            var targets = field.Targets;
            if (targets is not { Count: > 0 } || targets.Count > options.MaxSchemaTypes)
            {
                throw Invalid("Выберите допустимые типы объектов.");
            }
            var pins = targets.Select(ParsePin).ToArray();
            ValidateDistinct(pins);
            var models = new Dictionary<Pin, int>();
            foreach (var pin in pins)
            {
                var hasType = pin.TypeCode is not null;
                Require(hasType, "Выберите виджет или страницу для связи.");
                models.Add(pin, 0);
            }
            await ResolveFormsAsync(database, models, false, token).ConfigureAwait(false);
            if (field.Kind == "relationship")
            {
                var mode = field.VersionMode is null or "active" or "pinned";
                Require(mode, "Выберите версию связанного объекта.");
                return;
            }
            var sorting = field.Sort is null or "name" or "newest" or "oldest";
            Require(sorting, "Выберите сортировку объектов.");
        }

        var source = field.Kind == "join" ? field.ReverseField : field.Source;
        var reference = ParsePin(source);
        var different = reference.TypeCode is null && reference.PublicId != publicId;
        Require(different, "Выберите другое исходное поле.");
        var pinsToRead = new HashSet<Pin> { reference };
        var fields = await ResolveFieldsAsync(database, pinsToRead, token).ConfigureAwait(false);
        var input = fields.Values.Single();
        var compatible = field.Kind switch
        {
            "join" => input.Kind is "relationship" or "media",
            "slug" => input.Kind == "text",
            "computed" when input.Kind != "computed" => field.Operation switch
            {
                "count" => input.Kind == "list" || input.Many,
                "sum" => input.Kind == "number",
                "length" or "lower" or "upper" or null => input.Kind is "text" or "email" or "rich" or "code" or "slug",
                _ => false
            },
            _ => false
        };
        Require(compatible, "Выберите подходящий тип исходного поля.");
    }

    private static async Task ValidateListAsync(
        ContentDbContext database,
        Guid? publicId,
        FieldDefinition field,
        ContentOptions options,
        CancellationToken token)
    {
        var minimum = field.Min ?? "0";
        var (min, max) = Bounds(minimum, field.Max);
        var rules = field.Rules;
        if (rules is not { Count: > 0 } || rules.Count > options.MaxSchemaTypes)
        {
            throw Invalid("Проверьте количество допустимых типов.");
        }
        var validLevel = field.Level is 1 or 2 or 3;
        Require(validLevel, "Выберите схемы полей, виджетов или страниц.");
        var depth = field.Depth ?? "5";
        var limit = field.Nested ? Whole(depth) : 1;
        var depthValid = !field.Nested || limit is >= 2 and <= 12;
        Require(depthValid, "Задайте глубину от 2 до 12 уровней.");

        var floor = 0L;
        var ceiling = 0L;
        var pins = new List<Pin>();
        foreach (var rule in rules)
        {
            if (rule is null)
            {
                throw Invalid("Заполните все правила списка.");
            }
            var pin = ParsePin(rule.Id);
            pins.Add(pin);
            var (low, high) = Bounds(rule.Min, rule.Max);
            floor += low;
            ceiling += high;
        }
        ValidateDistinct(pins);
        var minimumFits = floor <= max;
        Require(minimumFits, "Сумма минимумов по типам превышает общий максимум.");
        var maximumFits = ceiling >= min;
        Require(maximumFits, "Увеличьте лимиты типов или уменьшите общий минимум.");

        var remaining = options.MaxSchemaElements;
        var pending = pins.ToDictionary(pin => pin, _ => field.Level);
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var forms = new Dictionary<Pin, int>();
            var members = new HashSet<Pin>();
            foreach (var (pin, level) in pending)
            {
                if (level == 3)
                {
                    var standalone = pin.TypeCode is null;
                    Require(standalone, "Выберите поле для каждого правила списка.");
                    members.Add(pin);
                }
                else
                {
                    var hasType = pin.TypeCode is not null;
                    Require(hasType, "Выберите виджет или страницу для каждого правила.");
                    forms.Add(pin, level);
                }
            }
            remaining -= forms.Count;
            if (remaining < 0)
            {
                throw Invalid("Уменьшите число вложенных элементов списка.");
            }
            if (forms.Count > 0)
            {
                var bound = await ResolveFormsAsync(database, forms, true, token).ConfigureAwait(false);
                members.UnionWith(bound);
            }
            remaining -= members.Count;
            if (remaining < 0)
            {
                throw Invalid("Уменьшите число вложенных элементов списка.");
            }
            var cycle = members.Any(pin => pin.PublicId == publicId);
            if (cycle)
            {
                throw Invalid("Уберите прямую или вложенную ссылку списка на себя.");
            }
            if (members.Count == 0)
            {
                return;
            }
            var fields = await ResolveFieldsAsync(database, members, token).ConfigureAwait(false);
            pending.Clear();
            limit--;
            foreach (var child in fields.Values)
            {
                if (child.Kind != "list")
                {
                    continue;
                }
                Require(field.Nested, "Разрешите вложенные списки или уберите этот тип.");
                var canDescend = limit > 0;
                Require(canDescend, "Увеличьте допустимую глубину списка.");
                foreach (var rule in child.Rules!)
                {
                    var next = ParsePin(rule.Id);
                    pending.TryAdd(next, child.Level);
                }
            }
        }
    }

    private static void ValidateDistinct(IEnumerable<Pin> pins)
    {
        var seen = new HashSet<(Guid, string?)>();
        foreach (var pin in pins)
        {
            var key = (pin.PublicId, pin.TypeCode);
            var distinct = seen.Add(key);
            Require(distinct, "Выберите каждый тип только один раз.");
        }
    }

    private static Pin ParsePin(string? value)
    {
        if (value is not { Length: > 37 and <= 185 })
        {
            throw Invalid("Выберите версию типа.");
        }
        var parts = value.Split(':', 2);
        var head = parts[0].Split('@', 2);
        var structured = head.Length == 2;
        Require(structured, "Укажите версию типа.");
        var validGuid = Guid.TryParseExact(head[0], "D", out var id);
        var validVersion = long.TryParse(head[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version);
        var canonical = $"{id:D}@{version}";
        var identified = validGuid && validVersion && version > 0 && canonical == parts[0];
        Require(identified, "Проверьте идентификатор и версию типа.");
        var typeCode = parts.Length == 2 ? parts[1] : null;
        if (typeCode is not null)
        {
            SchemaDefinitionDraft.ValidateCode(typeCode, "Type code");
        }
        return new Pin(id, version, typeCode);
    }

    internal static Task<Dictionary<string, FieldDefinition>> ResolveListFieldsAsync(
        ContentDbContext database,
        IEnumerable<FieldDefinition> parents,
        CancellationToken token)
    {
        var pins = parents.Where(field => field.Kind == "list" && field.Level == 3)
            .SelectMany(field => field.Rules!).Select(rule => ParsePin(rule.Id)).ToHashSet();
        return ResolveFieldsAsync(database, pins, token);
    }

    private static async Task<Dictionary<string, FieldDefinition>> ResolveFieldsAsync(
        ContentDbContext database,
        HashSet<Pin> pins,
        CancellationToken token)
    {
        if (pins.Count == 0)
        {
            return [];
        }
        var targets = await ResolveAsync(database, pins, true, token).ConfigureAwait(false);
        var ids = targets.Values.ToArray();
        var fields = await DesignStore.ReadDesignsAsync<FieldDefinition>(database, ids, token).ConfigureAwait(false);
        var allFound = fields.Count == ids.Length;
        Require(allFound, "Не найдена версия поля. Выберите другую версию.");
        return targets.ToDictionary(item => $"{item.Key.Item1:D}@{item.Key.Item2}", item => fields[item.Value]);
    }

    private static async Task<HashSet<Pin>> ResolveFormsAsync(
        ContentDbContext database,
        Dictionary<Pin, int> pins,
        bool collectBindings,
        CancellationToken token)
    {
        var targets = await ResolveAsync(database, pins.Keys, false, token).ConfigureAwait(false);
        var ids = targets.Values.ToArray();
        var designers = await DesignStore.ReadDesignsAsync<Designer>(database, ids, token).ConfigureAwait(false);
        var items = await FieldBindings.ListItemsAsync(database, designers, token).ConfigureAwait(false);
        var members = new HashSet<Pin>();
        foreach (var (pin, level) in pins)
        {
            var key = (pin.PublicId, pin.Version);
            var versionId = targets[key];
            var designer = designers.GetValueOrDefault(versionId);
            var type = designer?.Types.FirstOrDefault(form => form.Code == pin.TypeCode);
            if (type is null || designer is null)
            {
                throw Invalid("Выберите существующую версию виджета или страницы.");
            }
            var item = (versionId, type.Code);
            if (designer.Site is not null || items.Contains(item) || designer.Page is not null && designer.Page.Code != type.Code)
            {
                throw Invalid("Выберите схему виджета или страницы.");
            }
            var validRole = level switch
            {
                1 => type.Role == "document",
                2 => type.Role == "element",
                _ => type.Role is "document" or "element"
            };
            Require(validRole, "Проверьте, что выбранная схема подходит для списка или связи.");
            if (collectBindings)
            {
                var forms = designer.Types.ToDictionary(form => form.Code);
                var bindings = designer.Page is null
                    ? FieldBindings.EffectiveReferences(type, forms)
                    : designer.Types.SelectMany(FieldBindings.References);
                foreach (var binding in bindings)
                {
                    var entry = binding.FieldRef!;
                    var version = ContentIdentifiers.Positive(entry.Version, "Version");
                    var reference = new Pin(entry.PublicId, version, null);
                    members.Add(reference);
                }
            }
        }
        return members;
    }

    private static Task<Dictionary<(Guid, long), long>> ResolveAsync(
        ContentDbContext database,
        IEnumerable<Pin> pins,
        bool fields,
        CancellationToken token)
    {
        var versions = pins.Select(pin => (pin.PublicId, pin.Version)).Distinct().ToArray();
        return FieldStore.ResolveVersionsAsync(database, versions, fields, token);
    }
}
