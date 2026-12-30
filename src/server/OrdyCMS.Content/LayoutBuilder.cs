using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed class LayoutBuilder
{
    private readonly ContentDbContext _database;
    private readonly ContentGraphBuilder _values;
    private readonly ContentRevision _revision;
    private readonly int _depth;
    private readonly ContentOptions _options;
    private readonly Dictionary<string, BlockInput> _occurrences = [];
    private readonly Dictionary<string, ContentGraphValue> _content = [];
    private readonly Dictionary<string, ContentGraphValue> _settings = [];
    private readonly Dictionary<AreaSource, SourceRevision> _sources = [];
    private readonly HashSet<long> _sourcePath = [];
    private Dictionary<string, long> _types = [];
    private Dictionary<string, BlockType> _blocks = [];
    private Dictionary<string, AreaType> _areas = [];
    private int _remaining;

    internal MediaFields Media { get; } = new();

    /// <summary>
    /// ctor
    /// </summary>
    public LayoutBuilder(
        ContentDbContext database,
        ContentGraphBuilder values,
        ContentRevision revision,
        ContentOptions options)
    {
        _database = database;
        _values = values;
        _revision = revision;
        _options = options;
        _depth = Math.Min(12, options.MaxDepth);
        _remaining = options.MaxNodes;
        _sourcePath.Add(revision.ContentItemId);
    }

    public async Task<LayoutDto?> SaveAsync(
        LayoutInput? layout,
        long? basis,
        CancellationToken token,
        bool nested = false)
    {
        var modelId = _revision.ModelVersionId;
        var designer = await DesignStore.ReadDesignAsync<Designer>(_database, modelId, token).ConfigureAwait(false);
        if (designer?.Blueprint is { IsPrivate: true } && (!basis.HasValue && !nested || !_values.Bindings.IsStatic))
        {
            throw Invalid("Этот виджет можно добавить только внутри разрешённого родительского виджета.");
        }
        if (basis.HasValue && layout is null)
        {
            await SaveValuesAsync(designer, token).ConfigureAwait(false);
            await DesignStore.ReuseLayoutAsync(_database, basis.Value, _revision.Id, token).ConfigureAwait(false);
            return await DesignStore.ReadLayoutAsync<LayoutDto>(_database, basis.Value, token).ConfigureAwait(false);
        }

        if (designer is null)
        {
            Require(layout is null, "Схема не содержит областей. Выберите схему с раскладкой.");
            await SaveValuesAsync(designer, token).ConfigureAwait(false);
            return null;
        }
        _types = await _database.ModelTypes.AsNoTracking().Where(binding => binding.ModelVersionId == modelId)
            .Select(binding => new { binding.TypeDefinition.Code, binding.TypeDefinitionId })
            .ToDictionaryAsync(binding => binding.Code, binding => binding.TypeDefinitionId, token)
            .ConfigureAwait(false);
        _areas = designer.Areas.ToDictionary(area => area.Code);
        _blocks = designer.Blocks.ToDictionary(block => block.Code);
        var typeCode = _types.FirstOrDefault(entry => entry.Value == _revision.TypeDefinitionId).Key;
        if (designer.Blueprint is { } blueprint && typeCode != blueprint.Code)
        {
            throw Invalid("Выберите корневой тип схемы. Вложенные виджеты добавляются в списке родителя.");
        }
        var roots = new List<Slot>();
        if (typeCode == FormCompiler.SharedAreaCode)
        {
            if (layout?.SharedType is null || !_areas.ContainsKey(layout.SharedType))
            {
                throw Invalid("Выберите тип общей области.");
            }
            FormCompiler.Label(layout.Name);
            if (basis.HasValue)
            {
                var original = await _database.RevisionLayouts.AsNoTracking()
                    .Where(entry => entry.ContentRevisionId == basis.Value)
                    .Select(entry => entry.SharedType).SingleAsync(token).ConfigureAwait(false);
                Require(layout.SharedType == original, "Сохраните область другого типа как новый экземпляр.");
            }
            var root = new Slot("root", layout.SharedType);
            roots.Add(root);
        }
        else
        {
            var form = designer.Types.SingleOrDefault(type => type.Code == typeCode);
            var widget = form is { Role: "element" } && designer.Widget?.Code == typeCode;
            Require(form is { Role: "document" } || widget, "Выберите документ или самостоятельный виджет.");
            Require(layout?.SharedType is null && layout?.Name is null, "Для общей области создайте отдельный экземпляр.");
            foreach (var field in form!.Tabs.SelectMany(tab => tab.Groups).SelectMany(group => group.Fields))
            {
                if (field.AreaType is not null)
                {
                    var slot = new Slot(field.Code, field.AreaType);
                    roots.Add(slot);
                }
            }
        }
        if (layout is null)
        {
            Require(roots.Count == 0, "Заполните области документа.");
            await SaveValuesAsync(designer, token).ConfigureAwait(false);
            return null;
        }

        await PrepareAsync(layout.Areas, roots, 1, token).ConfigureAwait(false);
        foreach (var input in _occurrences.Values)
        {
            var block = _blocks[input.Block];
            if (input.ReuseOccurrenceId is null)
            {
                var type = _types[block.ContentType];
                var value = await _values.BuildAsync(input.Content, type, 0, token).ConfigureAwait(false);
                _content.Add(input.OccurrenceId, value);
            }
            else if (input.Content is not { Properties.Count: 0, Items: null, ReuseValueId: null, InstancePublicId: null }
                || input.Content.Value.ValueKind != System.Text.Json.JsonValueKind.Undefined)
            {
                throw Invalid("При ссылке на другое вхождение оставьте содержимое блока пустым.");
            }
            if (input.Settings is not null)
            {
                var type = _types[block.SettingsType!];
                var value = await _values.BuildAsync(input.Settings, type, 0, token).ConfigureAwait(false);
                _settings.Add(input.OccurrenceId, value);
            }
        }
        foreach (var input in _occurrences.Values)
        {
            if (input.ReuseOccurrenceId is not null)
            {
                var source = ResolveOccurrence(input);
                _content.Add(input.OccurrenceId, source);
            }
        }
        await SaveValuesAsync(designer, token).ConfigureAwait(false);
        var areas = Describe(layout.Areas, roots);
        var result = new LayoutDto(areas, layout.SharedType, layout.Name);
        await DesignStore.WriteLayoutAsync(_database, _revision.Id, result, token).ConfigureAwait(false);
        return result;
    }

    private async Task SaveValuesAsync(Designer? designer, CancellationToken token)
    {
        await _values.Bindings.PrepareAsync(_database, _revision, designer, token).ConfigureAwait(false);
        await _database.SaveChangesAsync(token).ConfigureAwait(false);
        if (designer is not null)
        {
            await BoundFieldValues.ValidateAsync(_database, _revision, designer, Media, _options, token).ConfigureAwait(false);
        }
    }

    private ContentGraphValue ResolveOccurrence(BlockInput input)
    {
        var current = input;
        var visited = new HashSet<string>();
        while (current.ReuseOccurrenceId is { } id)
        {
            if (!visited.Add(id) || !_occurrences.TryGetValue(id, out var source)
                || _blocks[source.Block].ContentType != _blocks[input.Block].ContentType)
            {
                throw Invalid("Выберите существующий блок с тем же типом данных без циклических ссылок.");
            }
            current = source;
        }
        return _content[current.OccurrenceId];
    }

    private async Task PrepareAsync(
        IReadOnlyList<AreaInput> inputs,
        IReadOnlyList<Slot> slots,
        int depth,
        CancellationToken token)
    {
        Require(inputs is not null && inputs.Count == slots.Count, "Укажите все области в порядке, заданном схемой.");
        for (var index = 0; index < slots.Count; index++)
        {
            Visit(depth);
            var input = inputs[index];
            var slot = slots[index];
            var area = _areas[slot.Type];
            Require(input is not null && input.Code == slot.Code && input.Blocks is not null,
                "Проверьте код области, порядок и список блоков.");
            if (input.Source is not null)
            {
                Require(input.Blocks.Count == 0, "Удалите локальные блоки перед подключением общей области.");
                await ValidateSourceAsync(input.Source, area.Code, depth, token).ConfigureAwait(false);
                continue;
            }

            var counts = new Dictionary<AreaRule, int>();
            if (input.Blocks.Count < area.Min || input.Blocks.Count > area.Max)
            {
                throw Invalid($"В области «{area.Label}» должно быть от {area.Min} до {area.Max} блоков.");
            }
            foreach (var placement in input.Blocks)
            {
                Visit(depth);
                if (placement?.Block is null || !_blocks.TryGetValue(placement.Block, out var block))
                {
                    throw Invalid($"Выберите существующий блок для области «{area.Label}».");
                }
                var id = placement.OccurrenceId;
                var unique = id is { Length: > 0 and <= 80 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
                    && _occurrences.TryAdd(id, placement);
                Require(unique, "У каждого вхождения блока должен быть уникальный идентификатор.");
                Require((placement.Settings is null) == (block.SettingsType is null), "Проверьте настройки вхождения блока.");
                var matches = false;
                foreach (var rule in area.Rules)
                {
                    if (rule.Block == block.Code || rule.Group == block.Group)
                    {
                        matches = true;
                        counts[rule] = counts.GetValueOrDefault(rule) + 1;
                    }
                }
                if (!matches)
                {
                    throw Invalid($"Блок «{block.Label}» недоступен в области «{area.Label}». Выберите другой блок.");
                }
                var fits = area.Mode == "list"
                    ? placement.Width == 1 && placement.Rows == 1
                    : placement.Width <= area.Columns && block.Widths.Contains(placement.Width)
                        && placement.Rows >= block.MinRows && placement.Rows <= block.MaxRows;
                if (!fits)
                {
                    throw Invalid($"Выберите допустимые ширину и высоту блока «{block.Label}» в области «{area.Label}».");
                }
                var children = Slots(block);
                var next = depth + 1;
                await PrepareAsync(placement.Areas, children, next, token).ConfigureAwait(false);
            }
            foreach (var rule in area.Rules)
            {
                var count = counts.GetValueOrDefault(rule);
                if (count < rule.Min || count > rule.Max)
                {
                    var label = rule.Block is null ? rule.Group : _blocks[rule.Block].Label;
                    throw Invalid($"В области «{area.Label}» для «{label}» допустимо от {rule.Min} до {rule.Max} блоков.");
                }
            }
        }
    }

    private async Task ValidateSourceAsync(AreaSource source, string type, int depth, CancellationToken token)
    {
        if (!_sources.TryGetValue(source, out var saved))
        {
            var version = ContentIdentifiers.Positive(source.Version, nameof(source.Version));
            var revision = await _database.ContentRevisions.AsNoTracking()
                .Where(row => row.ContentItem.PublicId == source.PublicId && row.Version == version
                    && row.ModelVersionId == _revision.ModelVersionId)
                .Select(row => new { row.Id, row.ContentItemId })
                .SingleOrDefaultAsync(token).ConfigureAwait(false)
                ?? throw Invalid("Версия общей области не найдена в этой версии схемы. Выберите другую версию.");
            var layout = await DesignStore.ReadLayoutAsync<LayoutDto>(_database, revision.Id, token).ConfigureAwait(false)
                ?? throw Invalid("Выберите общую область вместо документа.");
            var id = ContentIdentifiers.Format(revision.Id);
            saved = new SourceRevision(revision.ContentItemId, id, layout);
            _sources.Add(source, saved);
        }
        Require(saved.Layout.SharedType == type, "Выберите общую область того же типа.");
        if (!_sourcePath.Add(saved.ItemId))
        {
            throw Invalid("Область ссылается на себя. Выберите другой экземпляр.");
        }
        var next = depth + 1;
        await VisitSavedAsync(saved.Layout.Areas, next, token).ConfigureAwait(false);
        _sourcePath.Remove(saved.ItemId);
    }

    private async Task VisitSavedAsync(IReadOnlyList<AreaDto> areas, int depth, CancellationToken token)
    {
        foreach (var area in areas)
        {
            Visit(depth);
            if (area.Source is not null)
            {
                await ValidateSourceAsync(area.Source, area.AreaType, depth, token).ConfigureAwait(false);
            }
            foreach (var block in area.Blocks)
            {
                Visit(depth);
                var next = depth + 1;
                await VisitSavedAsync(block.Areas, next, token).ConfigureAwait(false);
            }
        }
    }

    private AreaDto[] Describe(IReadOnlyList<AreaInput> inputs, IReadOnlyList<Slot> slots)
    {
        return inputs.Select((input, index) =>
        {
            var definition = _areas[slots[index].Type];
            var sourceId = input.Source is null ? null : _sources[input.Source].Id;
            var blocks = input.Blocks.Select(DescribeBlock).ToArray();
            return new AreaDto(input.Code, definition.Code, definition.Columns, blocks, input.Source, sourceId);
        }).ToArray();
    }

    private BlockDto DescribeBlock(BlockInput placement)
    {
        var id = placement.OccurrenceId;
        var content = ValueId(_content[id]);
        var settings = _settings.TryGetValue(id, out var value) ? ValueId(value) : null;
        var slots = Slots(_blocks[placement.Block]);
        var children = Describe(placement.Areas, slots);
        return new BlockDto(id, placement.Block, placement.Width, placement.Rows, content, settings, children);
    }

    private static string ValueId(ContentGraphValue value)
    {
        var id = value.Node?.Id ?? value.Id;
        return ContentIdentifiers.Format(id);
    }

    private static Slot[] Slots(BlockType block) =>
        block.Areas.Select(slot => new Slot(slot.Code, slot.AreaType)).ToArray();

    private void Visit(int depth)
    {
        if (depth > _depth || --_remaining < 0)
        {
            throw Invalid("Уменьшите число блоков или глубину вложенных областей и общих ссылок.");
        }
    }

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid)
        {
            throw Invalid(message);
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);

    private sealed record Slot(string Code, string Type);
    private sealed record SourceRevision(long ItemId, string Id, LayoutDto Layout);
}
