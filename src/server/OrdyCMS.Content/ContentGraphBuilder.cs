using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed record ContentGraphValue(long Id, DataValue? Node)
{
    public static ContentGraphValue Existing(long id) => new(id, null);

    public static ContentGraphValue Created(DataValue node) => new(0, node);
}

internal sealed class ContentGraphBuilder
{
    private readonly ContentDbContext _database;
    private readonly ContentRevision _revision;
    private readonly long _itemId;
    private readonly ContentOptions _options;
    private readonly Dictionary<long, SchemaType> _types = [];
    private readonly Dictionary<long, long> _arrayTypes = [];
    private readonly Dictionary<long, IReadOnlyDictionary<string, SchemaProperty>> _properties = [];
    private readonly Dictionary<long, ExistingNode> _existing = [];
    internal InstanceBindings Bindings { get; } = new();
    private int _visited;

    /// <summary>
    /// ctor
    /// </summary>
    public ContentGraphBuilder(ContentDbContext database, ContentRevision revision, long itemId, ContentOptions options)
    {
        _database = database;
        _revision = revision;
        _itemId = itemId;
        _options = options;
    }

    public async Task<ContentGraphValue> BuildAsync(ContentValueInput input, long typeId, int depth, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Visit(depth);
        if (input is null || input.MakeStatic)
        {
            throw Invalid("A content value is required.");
        }
        var type = await TypeAsync(typeId, cancellationToken).ConfigureAwait(false);
        if (input.InstancePublicId is { } publicId)
        {
            var placement = depth is 1 or 2 || depth > 0 && depth % 3 == 0;
            if (type.Kind != "object" || !placement || input.Value.ValueKind != JsonValueKind.Undefined
                || input.Properties is not null || input.Items is not null || input.ReuseValueId is not null)
            {
                throw Invalid("Выберите статический экземпляр или заполните поля.");
            }
            var reference = NewNode(typeId);
            Bindings.Bind(reference, type.Code, publicId);
            return ContentGraphValue.Created(reference);
        }
        if (input.ReuseValueId is not null)
        {
            if (input.Value.ValueKind != JsonValueKind.Undefined || input.Properties is not null || input.Items is not null)
            {
                throw Invalid("A reused value must not include a scalar, properties or items.");
            }
            var reusedId = ContentIdentifiers.Positive(input.ReuseValueId, nameof(input.ReuseValueId));
            var reused = await ExistingAsync(reusedId, cancellationToken).ConfigureAwait(false);
            if (_itemId == 0 || reused.ItemId != _itemId || reused.TypeId != typeId)
            {
                throw Invalid("A reused value must belong to this content item and have the exact expected type.");
            }
            return ContentGraphValue.Existing(reusedId);
        }
        var node = NewNode(typeId);
        if (type.Kind == "object")
        {
            if (input.Value.ValueKind != JsonValueKind.Undefined || input.Properties is null || input.Items is not null)
            {
                throw Invalid("An object value requires only a properties map.");
            }
            if (input.Properties.Count > _options.MaxNodes)
            {
                throw Invalid("The object exceeds the configured node limit.");
            }
            var definitions = await PropertiesAsync(typeId, cancellationToken).ConfigureAwait(false);
            foreach (var required in definitions.Values.Where(property => property.IsRequired))
            {
                if (!input.Properties.ContainsKey(required.Code))
                {
                    throw Invalid("A required object property is missing.");
                }
            }
            foreach (var entry in input.Properties.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                if (!definitions.TryGetValue(entry.Key, out var property))
                {
                    throw Invalid("An object property is not defined by its type.");
                }
                var child = await BuildAsync(entry.Value, property.TypeId, depth + 1, cancellationToken).ConfigureAwait(false);
                AddMember(node, property.Id, child);
            }
        }
        else if (type.Kind == "array")
        {
            if (input.Value.ValueKind != JsonValueKind.Undefined || input.Properties is not null || input.Items is null)
            {
                throw Invalid("An array value requires only an items list.");
            }
            if (input.Items.Count > _options.MaxNodes)
            {
                throw Invalid("The array exceeds the configured node limit.");
            }
            var itemType = await ArrayTypeAsync(typeId, cancellationToken).ConfigureAwait(false);
            for (var index = 0; index < input.Items.Count; index++)
            {
                var child = await BuildAsync(input.Items[index], itemType, depth + 1, cancellationToken).ConfigureAwait(false);
                AddItem(node, index, child);
            }
        }
        else
        {
            if (input.Value.ValueKind == JsonValueKind.Undefined || input.Properties is not null || input.Items is not null)
            {
                throw Invalid("A scalar value requires only a scalar payload.");
            }
            node.LiteralValue = ContentScalarValues.Create(type.Kind, input.Value, _options);
        }
        return ContentGraphValue.Created(node);
    }

    public async Task<ContentGraphValue> ReplaceAsync(
        long valueId, ContentReplacementTree changes, int depth, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var existing = await ExistingAsync(valueId, cancellationToken).ConfigureAwait(false);
        if (changes.Replacement is not null)
        {
            return await BuildAsync(changes.Replacement, existing.TypeId, depth, cancellationToken).ConfigureAwait(false);
        }
        Visit(depth);
        var parent = NewNode(existing.TypeId);
        if (existing.Kind == "object")
        {
            var members = await _database.ObjectMembers.AsNoTracking().Where(member => member.ObjectValueId == valueId)
                .OrderBy(member => member.PropertyDefinitionId)
                .Select(member => new ExistingMember(member.PropertyDefinitionId, member.PropertyDefinition.Code, member.MemberValueId))
                .Take(QueryLimit()).ToArrayAsync(cancellationToken).ConfigureAwait(false);
            if (members.Length > _options.MaxNodes)
            {
                throw Invalid("The changed object exceeds the configured node limit.");
            }
            var codes = members.Select(member => member.Code).ToHashSet(StringComparer.Ordinal);
            if (changes.Children.Keys.Any(code => !codes.Contains(code)))
            {
                throw Invalid("A replacement path does not exist in the base content version.");
            }
            foreach (var member in members)
            {
                var child = changes.Children.TryGetValue(member.Code, out var branch)
                    ? await ReplaceAsync(member.ValueId, branch, depth + 1, cancellationToken).ConfigureAwait(false)
                    : ReuseUnchanged(member.ValueId, depth + 1);
                AddMember(parent, member.PropertyId, child);
            }
        }
        else if (existing.Kind == "array")
        {
            var items = await _database.ArrayItems.AsNoTracking().Where(item => item.ArrayValueId == valueId)
                .OrderBy(item => item.Position).Select(item => new ExistingItem(item.Position, item.ItemValueId))
                .Take(QueryLimit()).ToArrayAsync(cancellationToken).ConfigureAwait(false);
            if (items.Length > _options.MaxNodes)
            {
                throw Invalid("The changed array exceeds the configured node limit.");
            }
            var branches = new Dictionary<int, ContentReplacementTree>();
            foreach (var entry in changes.Children)
            {
                if ((entry.Key.Length > 1 && entry.Key[0] == '0') ||
                    !int.TryParse(entry.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= items.Length)
                {
                    throw Invalid("A replacement array index does not exist in the base content version.");
                }
                branches.Add(index, entry.Value);
            }
            foreach (var item in items)
            {
                var child = branches.TryGetValue(item.Position, out var branch)
                    ? await ReplaceAsync(item.ValueId, branch, depth + 1, cancellationToken).ConfigureAwait(false)
                    : ReuseUnchanged(item.ValueId, depth + 1);
                AddItem(parent, item.Position, child);
            }
        }
        else
        {
            throw Invalid("A replacement path cannot descend through a scalar value.");
        }
        return ContentGraphValue.Created(parent);
    }

    private DataValue NewNode(long typeId)
    {
        var node = new DataValue { ContentRevision = _revision, TypeDefinitionId = typeId };
        _database.DataValues.Add(node);
        return node;
    }

    private void AddMember(DataValue parent, long propertyId, ContentGraphValue child)
    {
        var member = new ObjectMember { ObjectValue = parent, PropertyDefinitionId = propertyId };
        if (child.Node is not null)
        {
            member.MemberValue = child.Node;
        }
        else
        {
            member.MemberValueId = child.Id;
        }
        _database.ObjectMembers.Add(member);
    }

    private void AddItem(DataValue parent, int position, ContentGraphValue child)
    {
        var item = new ArrayItem { ArrayValue = parent, Position = position };
        if (child.Node is not null)
        {
            item.ItemValue = child.Node;
        }
        else
        {
            item.ItemValueId = child.Id;
        }
        _database.ArrayItems.Add(item);
    }

    private ContentGraphValue ReuseUnchanged(long id, int depth)
    {
        Visit(depth);
        return ContentGraphValue.Existing(id);
    }

    private async Task<SchemaType> TypeAsync(long id, CancellationToken cancellationToken)
    {
        if (_types.TryGetValue(id, out var cached))
        {
            return cached;
        }
        var type = await _database.ModelTypes.AsNoTracking()
            .Where(membership => membership.ModelVersionId == _revision.ModelVersionId && membership.TypeDefinitionId == id)
            .Select(membership => new SchemaType(membership.TypeDefinition.Code, membership.TypeDefinition.ValueKindCode))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw Invalid("The type does not belong to the selected model version.");
        _types.Add(id, type);
        return type;
    }

    private async Task<IReadOnlyDictionary<string, SchemaProperty>> PropertiesAsync(long typeId, CancellationToken cancellationToken)
    {
        if (_properties.TryGetValue(typeId, out var cached))
        {
            return cached;
        }
        var properties = await _database.PropertyDefinitions.AsNoTracking().Where(property => property.OwnerTypeId == typeId)
            .OrderBy(property => property.Id)
            .Select(property => new SchemaProperty(property.Id, property.Code, property.ValueTypeId, property.IsRequired))
            .Take(QueryLimit()).ToArrayAsync(cancellationToken).ConfigureAwait(false);
        if (properties.Length > _options.MaxNodes)
        {
            throw Invalid("The object type exceeds the configured node limit.");
        }
        var map = properties.ToDictionary(property => property.Code, StringComparer.Ordinal);
        _properties.Add(typeId, map);
        return map;
    }

    private async Task<long> ArrayTypeAsync(long typeId, CancellationToken cancellationToken)
    {
        if (_arrayTypes.TryGetValue(typeId, out var cached))
        {
            return cached;
        }
        var itemType = await _database.ArrayDefinitions.AsNoTracking().Where(definition => definition.TypeDefinitionId == typeId)
            .Select(definition => (long?)definition.ItemTypeId).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw Invalid("The array type does not define its item type.");
        _arrayTypes.Add(typeId, itemType);
        return itemType;
    }

    private async Task<ExistingNode> ExistingAsync(long id, CancellationToken cancellationToken)
    {
        if (_existing.TryGetValue(id, out var cached))
        {
            return cached;
        }
        var value = await _database.DataValues.AsNoTracking().Where(value => value.Id == id)
            .Select(value => new ExistingNode(value.Id, value.TypeDefinitionId, value.TypeDefinition.ValueKindCode,
                value.ContentRevision.ContentItemId))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw Invalid("The referenced content value does not exist.");
        _existing.Add(id, value);
        return value;
    }

    private int QueryLimit() => Math.Min(_options.MaxNodes, int.MaxValue - 1) + 1;

    private void Visit(int depth)
    {
        if (depth > _options.MaxDepth || _visited >= _options.MaxNodes)
        {
            throw Invalid("The content change exceeds the configured depth or node limit.");
        }
        _visited++;
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);

    private sealed record SchemaType(string Code, string Kind);

    private sealed record SchemaProperty(long Id, string Code, long TypeId, bool IsRequired);

    private sealed record ExistingNode(long Id, long TypeId, string Kind, long ItemId);

    private sealed record ExistingMember(long PropertyId, string Code, long ValueId);

    private sealed record ExistingItem(int Position, long ValueId);
}
