using System.Diagnostics.CodeAnalysis;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

internal sealed class FormCompiler
{
    internal const string SharedAreaCode = "ordy_shared_area";

    private readonly Dictionary<string, SchemaTypeDraft> _types;
    private readonly ContentOptions _limits;
    private readonly Dictionary<string, FormType> _forms;
    private readonly Dictionary<string, FieldEditor> _editors;
    private readonly Dictionary<string, BlockType> _blocks;
    private readonly Dictionary<string, AreaType> _areas;
    private readonly HashSet<string> _stack = [];
    private readonly HashSet<string> _complete = [];
    private int _remaining;

    /// <summary>
    /// ctor
    /// </summary>
    public FormCompiler(
        Designer designer,
        Dictionary<string, SchemaTypeDraft> types,
        SchemaCatalogDto catalog,
        ContentOptions limits)
    {
        _types = types;
        _limits = limits;
        _remaining = limits.MaxSchemaElements;
        _forms = Index(designer.Types, type => type.Code);
        _editors = Index(designer.Editors, editor => editor.Code);
        _blocks = Index(designer.Blocks, block => block.Code);
        _areas = Index(designer.Areas, area => area.Code);
        foreach (var editor in _editors.Values)
        {
            Label(editor.Label);
            Label(editor.Key);
            var scalar = catalog.Kinds.Any(kind => kind.Code == editor.Kind && kind.IsScalar);
            Check(scalar, "Выберите для редактора простой тип данных.");
        }
    }

    public void Compile()
    {
        var objects = _types.Values.Where(type => type.Kind == "object").Select(type => type.Code).ToHashSet();
        var match = objects.SetEquals(_forms.Keys) && !_types.ContainsKey(SharedAreaCode);
        Check(match, "Задайте одну форму для каждого объекта. Код ordy_shared_area зарезервирован.");
        foreach (var type in _types.Values)
        {
            var referenced = type.Dependencies().Any(code => Role(code, "composition"));
            Check(!referenced, "Подключите композицию к форме. Для отдельного значения выберите вложенный элемент.");
        }
        foreach (var form in _forms.Values)
        {
            CompileForm(form);
        }
        foreach (var block in _blocks.Values)
        {
            CheckBlock(block);
        }
        foreach (var area in _areas.Values)
        {
            CheckArea(area);
        }
        if (_areas.Count > 0)
        {
            var shared = new SchemaTypeDraft(SharedAreaCode, "object", null, [], [], null);
            _types.Add(SharedAreaCode, shared);
        }
    }

    private void CompileForm(FormType form)
    {
        if (_complete.Contains(form.Code))
        {
            return;
        }
        var entered = _stack.Count < _limits.MaxDepth && _stack.Add(form.Code);
        Check(entered, "Проверьте глубину и исключите циклы в композициях.");
        Label(form.Label);
        Check(form.Role is "document" or "element" or "composition", "Выберите роль типа.");
        var type = _types[form.Code];
        var properties = type.Properties.ToDictionary(property => property.Code);
        var codes = new HashSet<string>();
        foreach (var tab in Entries(form.Tabs))
        {
            Label(tab.Label);
            foreach (var group in Entries(tab.Groups))
            {
                Label(group.Label);
                foreach (var field in Entries(group.Fields))
                {
                    SchemaDefinitionDraft.ValidateCode(field.Code, "Field code");
                    Label(field.Label);
                    var added = codes.Add(field.Code);
                    Check(added, "Каждое поле можно разместить на форме только один раз.");
                    if (field.AreaType is not null)
                    {
                        var valid = form.Role == "document" && field.Editor is null && field.FieldRef is null
                            && _areas.ContainsKey(field.AreaType)
                            && !properties.ContainsKey(field.Code);
                        Check(valid, "Выберите существующий тип области и уникальный код поля документа.");
                        continue;
                    }
                    if (!properties.TryGetValue(field.Code, out var property))
                    {
                        throw Invalid("Поле формы должно ссылаться на собственное свойство типа.");
                    }
                    if (field.Editor is not null)
                    {
                        var compatible = _editors.TryGetValue(field.Editor, out var editor)
                            && editor.Kind == _types[property.ValueTypeCode].Kind;
                        Check(compatible, "Выберите редактор, совместимый с типом свойства.");
                    }
                }
            }
        }
        var covered = properties.Keys.All(codes.Contains);
        Check(covered, "Разместите каждое свойство на форме.");
        var children = new HashSet<string>();
        foreach (var code in Entries(form.Children))
        {
            var valid = form.Role == "document" && Role(code, "document") && children.Add(code);
            Check(valid, "Выберите разные дочерние документы.");
        }
        var sources = new HashSet<string>();
        foreach (var code in Entries(form.Compositions))
        {
            var valid = Role(code, "composition") && sources.Add(code);
            Check(valid, "Выберите разные композиции.");
            CompileForm(_forms[code]);
            foreach (var inherited in _types[code].Properties)
            {
                var added = codes.Add(inherited.Code);
                Check(added, "В композициях совпадают коды полей. Задайте разные коды.");
                properties.Add(inherited.Code, inherited);
            }
        }
        Check(codes.Count <= _limits.MaxSchemaProperties, "Уменьшите число полей формы.");
        _types[form.Code] = type with { Properties = properties.Values.OrderBy(property => property.Code, StringComparer.Ordinal).ToArray() };
        _stack.Remove(form.Code);
        _complete.Add(form.Code);
    }

    private void CheckBlock(BlockType block)
    {
        Label(block.Label);
        Label(block.Icon);
        Label(block.Group);
        if (block.View is not null)
        {
            Label(block.View);
        }
        var valid = Role(block.ContentType, "element") && (block.SettingsType is null || Role(block.SettingsType, "element"));
        Check(valid, "Выберите вложенные типы для содержимого и настроек блока.");
        var widths = block.Widths;
        var sizes = widths is { Count: > 0 and <= 48 } && widths.All(width => width is >= 1 and <= 48)
            && widths.Distinct().Count() == widths.Count && block.Columns is >= 1 and <= 48
            && block.MinRows >= 1 && block.MaxRows <= 100 && block.MinRows <= block.MaxRows;
        Check(sizes, "Проверьте ширину, высоту и внутренние колонки блока.");
        var slots = Index(block.Areas, slot => slot.Code);
        foreach (var slot in slots.Values)
        {
            Label(slot.Label);
            var allowed = slot.AreaType is not null && _areas.ContainsKey(slot.AreaType) &&
                slot.Width >= 1 && slot.Width <= block.Columns && slot.Rows is >= 1 and <= 100;
            Check(allowed, "Проверьте тип области и её размер во внутренней сетке блока.");
        }
    }

    private void CheckArea(AreaType area)
    {
        Label(area.Label);
        Check(area.Mode is "list" or "grid" && area.Columns is >= 1 and <= 48, "Проверьте режим и число колонок области.");
        CheckRange(area.Min, area.Max);
        var rules = Entries(area.Rules);
        Check(rules.Count > 0, "Разрешите в области хотя бы один блок или группу.");
        var codes = new HashSet<(string?, string?)>();
        foreach (var rule in rules)
        {
            CheckRange(rule.Min, rule.Max);
            var valid = codes.Add((rule.Block, rule.Group)) && (rule.Block is null) != (rule.Group is null)
                && rule.Min <= area.Max;
            Check(valid, "Задайте одно правило на каждый тип или группу и проверьте минимум.");
            var matches = _blocks.Values.Any(block =>
                (block.Code == rule.Block || block.Group == rule.Group)
                && (area.Mode == "list" || block.Widths.Any(width => width <= area.Columns)));
            Check(matches, "В группе должен быть хотя бы один блок, который помещается в область.");
        }
    }

    private bool Role(string code, string role) =>
        code is not null && _forms.TryGetValue(code, out var form) && form.Role == role;

    private Dictionary<string, T> Index<T>(IReadOnlyList<T> entries, Func<T, string> key) where T : class
    {
        var result = new Dictionary<string, T>();
        foreach (var entry in Entries(entries))
        {
            var code = key(entry);
            SchemaDefinitionDraft.ValidateCode(code, "Designer code");
            var unique = result.TryAdd(code, entry);
            Check(unique, "Задайте разные коды элементов конструктора.");
        }
        return result;
    }

    private IReadOnlyList<T> Entries<T>(IReadOnlyList<T>? entries) where T : class
    {
        if (entries is null || entries.Count > _remaining || entries.Any(entry => entry is null))
        {
            throw Invalid("Заполните все элементы конструктора и проверьте их количество.");
        }
        _remaining -= entries.Count;
        return entries;
    }

    internal static void Label(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 160 || value != value.Trim() || value.Contains('\0'))
        {
            throw Invalid("Укажите название от 1 до 160 символов без пробелов по краям.");
        }
    }

    private static void CheckRange(int min, int max)
    {
        Check(min >= 0 && min <= max && max <= 1000, "Укажите минимум и максимум от 0 до 1000 в правильном порядке.");
    }

    private static void Check([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid)
        {
            throw Invalid(message);
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
