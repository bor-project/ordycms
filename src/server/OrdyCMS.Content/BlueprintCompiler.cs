using System.Globalization;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using Member = OrdyCMS.Content.BlueprintGraph.Member;

namespace OrdyCMS.Content;

internal sealed class BlueprintCompiler
{
    internal const string Prefix = "ordy_type_";

    private readonly FieldTypeRegistry _registry;
    private readonly ContentOptions _limits;

    /// <summary>
    /// ctor
    /// </summary>
    public BlueprintCompiler(FieldTypeRegistry registry, ContentOptions limits)
    {
        _registry = registry;
        _limits = limits;
    }

    internal static string ModelPrefix(string kind)
    {
        if (kind is not ("widget" or "page" or "site"))
        {
            throw Invalid("Выберите виджет, страницу или сайт.");
        }
        return $"{Prefix}{kind}_";
    }

    public async Task<CreateSchemaRequest> CompileAsync(
        ContentDbContext database,
        Blueprint input,
        Blueprint? basis,
        Guid? ownerId,
        CancellationToken token)
    {
        if (input is null || input.Fields is null || input.Children is null)
        {
            throw Invalid("Задайте тип, поля и правила состава.");
        }
        var prefix = ModelPrefix(input.Kind);
        SchemaDefinitionDraft.ValidateCode(input.Code, "Type code");
        if (input.Code.Length > 111 || input.Code == FormCompiler.SharedAreaCode)
        {
            throw Invalid("Укажите свободный код типа длиной до 111 символов.");
        }
        var modelCode = prefix + input.Code;
        SchemaDefinitionDraft.ValidateCode(modelCode, "Model code");
        FormCompiler.Label(input.Name);
        if (basis is not null && (basis.Kind != input.Kind || basis.Code != input.Code))
        {
            throw Invalid("Сохраните исходные вид и код типа.");
        }
        if (input.Kind == "page" && input.Code == "path")
        {
            throw Invalid("Код path зарезервирован для адреса страницы.");
        }

        var graph = new BlueprintGraph(input.Code);
        var regions = Regions(input);
        await WidgetNesting.ValidateParentsAsync(database, input, ownerId, token).ConfigureAwait(false);
        var members = new List<Member>();
        var isSite = input.Kind == "site";
        if (isSite)
        {
            var text = graph.Alias("site_text");
            var type = new SchemaTypeInput(text, "text");
            graph.Add(type);
            var name = new Member("site_name", "Название сайта", text);
            var domain = new Member("domain", "Домен", text);
            members.Add(name);
            members.Add(domain);
        }
        await AddFieldsAsync(database, graph, input, members, regions, token).ConfigureAwait(false);
        var result = input with { Regions = regions };
        if (regions.Count > 0)
        {
            result = await BindAsync(database, graph, result, basis, token).ConfigureAwait(false);
            WidgetNesting.ValidateTree(result, ownerId, _limits);
            AddComposition(graph, result, members);
        }
        graph.AddObject(input.Code, input.Name, members);
        return graph.Build(modelCode, result);
    }

    private async Task AddFieldsAsync(
        ContentDbContext database,
        BlueprintGraph graph,
        Blueprint input,
        List<Member> members,
        IReadOnlyList<RegionRule> regions,
        CancellationToken token)
    {
        if (input.Fields.Count > _limits.MaxSchemaProperties)
        {
            throw Invalid("Сократите число полей.");
        }
        var used = regions.Select(region => region.Code).ToHashSet();
        if (input.Kind != "widget")
        {
            used.Add("skeleton");
        }
        if (input.Kind == "site")
        {
            used.Add("site_name");
            used.Add("domain");
        }
        var conditions = input.Conditions ?? [];
        var conditional = conditions.Where(rule => rule?.Effect is "hide" or "show")
            .Select(rule => rule.Field).ToHashSet();
        var fields = new Dictionary<string, FieldDefinition>();
        foreach (var field in input.Fields)
        {
            if (field is null || string.IsNullOrEmpty(field.Code) || field.Code.Length > 117 || !used.Add(field.Code))
            {
                throw Invalid("Задайте разные коды полей и областей. Системные коды использовать нельзя.");
            }
            FormCompiler.Label(field.Name);
            SchemaDefinitionDraft.ValidateCode(field.Code, "Field code");
            fields.Add(field.Code, field);
            var candidate = "field_" + field.Code;
            var code = graph.Alias(candidate);
            var scalar = await _registry.CompileAsync(database, field, code, _limits, token).ConfigureAwait(false);
            graph.Add(scalar);
            if (field.Many)
            {
                var many = "many_" + field.Code;
                code = graph.Alias(many);
                graph.AddArray(code, scalar.Code, field.ManyMin, field.ManyMax);
            }
            var required = field.Required && !conditional.Contains(field.Code);
            var member = new Member(field.Code, field.Name, code, required);
            members.Add(member);
        }
        WidgetConditionRules.Validate(conditions, fields);
    }

    private static IReadOnlyList<RegionRule> Regions(Blueprint input)
    {
        var widget = input.Kind == "widget";
        var site = input.Kind == "site";
        var regions = input.Regions ?? [];
        if (widget)
        {
            if (input.Children.Count != 0 || input.Min != 0 || input.Max != 0)
            {
                throw Invalid("Задайте допустимые виджеты и их количество в каждом списке.");
            }
            if (input.Fields.Count == 0 && regions.Count == 0)
            {
                throw Invalid("Добавьте в виджет хотя бы одно поле или список виджетов.");
            }
        }
        else
        {
            ValidateList(input.Children, input.Min, input.Max, site);
            if (regions.Count == 0)
            {
                var name = site ? "Страница" : "Содержимое";
                regions = [new RegionRule("children", name, 12, [], 0, 0)];
            }
        }
        if (regions.Count > 64)
        {
            throw Invalid("Оставьте до 64 областей.");
        }
        var codes = new HashSet<string>();
        foreach (var region in regions)
        {
            if (region is null || region.Children is null || region.Width is < 1 or > 12)
            {
                throw Invalid("Укажите для каждой области ширину от 1 до 12 колонок.");
            }
            if (widget && region.Width != 12)
            {
                throw Invalid("Для списка виджетов укажите ширину 12.");
            }
            FormCompiler.Label(region.Name);
            SchemaDefinitionDraft.ValidateCode(region.Code, "Region code");
            var reserved = region.Code == "skeleton" || widget && region.Code == "children"
                || site && region.Code is "site_name" or "domain";
            if (reserved || region.Code.Length > 117 || !codes.Add(region.Code))
            {
                throw Invalid("Укажите разные коды областей. Системные коды использовать нельзя.");
            }
            if (region.Code == "children")
            {
                if (region.Children.Count > 0 || region.Min != 0 || region.Max != 0)
                {
                    throw Invalid("Задайте правила основной области в составе типа.");
                }
            }
            else
            {
                ValidateList(region.Children, region.Min, region.Max, false);
            }
        }
        if (!widget && !codes.Contains("children"))
        {
            throw Invalid("Добавьте основную область с кодом children.");
        }
        return regions;
    }

    private static void ValidateList(
        IReadOnlyList<ChildRule> children,
        int min,
        int max,
        bool site)
    {
        if (children.Count is < 1 or > 64 || children.Any(rule => rule is null || rule.PublicId == Guid.Empty))
        {
            throw Invalid("Укажите от 1 до 64 разрешённых типов в каждом списке.");
        }
        if (children.DistinctBy(rule => rule.PublicId).Count() != children.Count)
        {
            throw Invalid("Выберите по одной версии каждого разрешённого типа.");
        }
        if (site && min < 1)
        {
            throw Invalid("Для сайта нужна хотя бы одна страница.");
        }
        if (min < 0 || min > max || max is < 1 or > 1000
            || children.Count(rule => rule.Required) > max || children.All(rule => rule.Unique) && min > children.Count)
        {
            throw Invalid("Согласуйте минимум и максимум с обязательностью и уникальностью типов.");
        }
    }

    internal static IEnumerable<ChildRule> Rules(Blueprint blueprint) =>
        blueprint.Children.Concat((blueprint.Regions ?? []).SelectMany(region => region.Children));

    private async Task<Blueprint> BindAsync(
        ContentDbContext database,
        BlueprintGraph graph,
        Blueprint input,
        Blueprint? basis,
        CancellationToken token)
    {
        var references = Rules(input).Select(rule => (rule.PublicId, rule.Version)).ToHashSet();
        if (references.Count >= _limits.MaxSchemaTypes)
        {
            throw Invalid("Сократите число разных версий дочерних типов.");
        }
        var pins = references.Select(pin =>
        {
            var number = ContentIdentifiers.Positive(pin.Version, "version");
            if (ContentIdentifiers.Format(number) != pin.Version)
            {
                throw Invalid("Укажите номер версии дочернего типа.");
            }
            return (pin.PublicId, number);
        }).ToArray();
        if (basis is not null)
        {
            var previous = Rules(basis).Select(rule => (rule.PublicId, rule.Version));
            references.ExceptWith(previous);
        }
        const string message = "Для добавления выберите опубликованную версию типа.";
        var editingWidget = basis?.Kind == "widget";
        await DesignCatalog.RequirePublishedAsync(database, references, message, token, editingWidget).ConfigureAwait(false);
        var versions = await FieldStore.ResolveVersionsAsync(database, pins, false, token).ConfigureAwait(false);
        var versionIds = versions.Values.ToArray();
        var designs = await DesignStore.ReadDesignsAsync<Designer>(database, versionIds, token).ConfigureAwait(false);
        var types = await ContentReader.ReadTypesAsync(database, versionIds, token).ConfigureAwait(false);
        var kind = input.Kind == "site" ? "page" : "widget";
        var children = input.Children.Select(child => Bind(child, kind)).ToArray();
        var regions = input.Regions!.Select(region =>
        {
            var nested = region.Children.Select(child => Bind(child, "widget")).ToArray();
            return region with { Children = nested };
        }).ToArray();
        return input with { Children = children, Regions = regions };

        ChildRule Bind(ChildRule child, string expectedKind)
        {
            var version = ContentIdentifiers.Positive(child.Version, "version");
            var id = versions[(child.PublicId, version)];
            if (!designs.TryGetValue(id, out var designer) || designer.Blueprint?.Kind != expectedKind)
            {
                throw Invalid("Для основного списка сайта выберите страницы. В другие области добавляйте виджеты.");
            }
            return graph.Import(child, id, designer, types[id]);
        }
    }

    private static string AddSkeleton(
        BlueprintGraph graph,
        Blueprint input,
        List<Member> members)
    {
        var text = graph.Alias("layout_text");
        var integer = graph.Alias("layout_width");
        var item = graph.Alias("layout_item");
        var list = graph.Alias("layout_list");
        var keyType = new SchemaTypeInput(text, "text");
        var widthType = new SchemaTypeInput(integer, "integer");
        graph.Add(keyType);
        graph.Add(widthType);
        var entry = new Member[] { new("key", "Область", text), new("width", "Ширина", integer) };
        graph.AddObject(item, "Размещение", entry);
        var count = input.Regions!.Count.ToString(CultureInfo.InvariantCulture);
        graph.AddArray(list, item, count, count);
        var skeleton = new Member("skeleton", "Разметка", list);
        members.Add(skeleton);
        return text;
    }

    private static void AddComposition(
        BlueprintGraph graph,
        Blueprint input,
        List<Member> members)
    {
        var text = input.Kind == "widget" ? null : AddSkeleton(graph, input, members);
        foreach (var region in input.Regions!)
        {
            var primary = region.Code == "children";
            var children = primary ? input.Children : region.Children;
            var min = (primary ? input.Min : region.Min).ToString(CultureInfo.InvariantCulture);
            var max = (primary ? input.Max : region.Max).ToString(CultureInfo.InvariantCulture);
            var choices = new List<Member>();
            if (primary && input.Kind == "site")
            {
                var path = new Member("path", "Адрес", text!);
                choices.Add(path);
            }
            foreach (var child in children)
            {
                var target = child.Target!;
                var member = new Member(target.Code, target.Name, child.TypeCode!, false);
                choices.Add(member);
            }
            var container = "entry_" + region.Code;
            var values = "list_" + region.Code;
            var itemCode = graph.Alias(container);
            var listCode = graph.Alias(values);
            graph.AddObject(itemCode, region.Name, choices);
            graph.AddArray(listCode, itemCode, min, max);
            var property = new Member(region.Code, region.Name, listCode);
            members.Add(property);
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
