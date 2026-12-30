using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal sealed class MediaFields
{
    private readonly Dictionary<(string Owner, string Code), FieldDefinition> _fields = [];
    private readonly Dictionary<string, FieldDefinition> _listTypes = [];

    internal void Add(
        string owner,
        string code,
        FieldDefinition field,
        IReadOnlyDictionary<string, FieldDefinition>? children = null)
    {
        var key = (owner, code);
        if (field.Kind == "media")
        {
            _fields[key] = field;
        }
        if (field is not { Kind: "list", Level: 3 } || children is null)
        {
            return;
        }

        foreach (var rule in field.Rules!)
        {
            var child = children[rule.Id];
            if (child.Kind == "media")
            {
                _listTypes[rule.Id] = child;
                _fields[key] = field;
            }
        }
    }

    internal async Task BindAsync(
        ContentDbContext database,
        long revisionId,
        IMediaBindings? provider,
        CancellationToken token)
    {
        if (_fields.Count == 0)
        {
            return;
        }

        var owners = _fields.Keys.Select(key => key.Owner).Distinct().ToArray();
        var codes = _fields.Keys.Select(key => key.Code).Distinct().ToArray();
        var reachable = RevisionGraph.Values(database, revisionId);
        var members = await database.ObjectMembers.AsNoTracking()
            .Where(member => reachable.Contains(member.ObjectValueId)
                && owners.Contains(member.PropertyDefinition.OwnerType.Code)
                && codes.Contains(member.PropertyDefinition.Code))
            .Select(member => new
            {
                Owner = member.PropertyDefinition.OwnerType.Code,
                member.PropertyDefinition.Code,
                member.MemberValueId,
                Text = member.MemberValue.LiteralValue!.LiteralText!.Value
            })
            .ToArrayAsync(token).ConfigureAwait(false);
        var bindings = new Dictionary<(Guid Id, string Code), MediaBinding>();
        var arrays = new HashSet<(long Id, FieldDefinition Field, string Code)>();
        foreach (var member in members)
        {
            var key = (member.Owner, member.Code);
            if (!_fields.TryGetValue(key, out var field))
            {
                continue;
            }

            if (field.Many || field.Kind == "list")
            {
                var array = (member.MemberValueId, field, member.Code);
                arrays.Add(array);
            }
            else
            {
                Collect(bindings, field, member.Code, member.Text);
            }
        }
        if (arrays.Count != 0)
        {
            await CollectArraysAsync(database, arrays, bindings, token).ConfigureAwait(false);
        }

        if (bindings.Count == 0)
        {
            return;
        }
        if (provider is null)
        {
            throw new ContentRequestException(ContentError.Conflict,
                "Медиатека недоступна. Обратитесь к администратору, чтобы сохранить файлы в этом объекте.");
        }
        var values = bindings.Values.ToArray();
        await provider.BindAsync(database, revisionId, values, token).ConfigureAwait(false);
    }

    private async Task CollectArraysAsync(
        ContentDbContext database,
        HashSet<(long Id, FieldDefinition Field, string Code)> arrays,
        Dictionary<(Guid Id, string Code), MediaBinding> bindings,
        CancellationToken token)
    {
        var ids = arrays.Select(array => array.Id).Distinct().ToArray();
        var hasLists = _listTypes.Count > 0;
        var rows = await database.ArrayItems.AsNoTracking()
            .Where(item => ids.Contains(item.ArrayValueId))
            .Select(item => new
            {
                item.ArrayValueId,
                Text = item.ItemValue.LiteralValue!.LiteralText!.Value,
                Pin = hasLists ? item.ItemValue.ObjectMemberObjectValues
                    .Where(part => part.PropertyDefinition.Code == "type")
                    .Select(part => part.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault() : null,
                Value = hasLists ? item.ItemValue.ObjectMemberObjectValues
                    .Where(part => part.PropertyDefinition.Code == "value")
                    .Select(part => part.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault() : null
            })
            .ToArrayAsync(token).ConfigureAwait(false);
        var items = rows.ToLookup(row => row.ArrayValueId);
        foreach (var (id, field, code) in arrays)
        {
            foreach (var row in items[id])
            {
                if (field.Kind == "media")
                {
                    Collect(bindings, field, code, row.Text);
                }
                else if (row.Pin is not null && _listTypes.TryGetValue(row.Pin, out var child))
                {
                    Collect(bindings, child, code, row.Value);
                }
            }
        }
    }

    private static void Collect(
        Dictionary<(Guid Id, string Code), MediaBinding> bindings,
        FieldDefinition field,
        string code,
        string? value)
    {
        if (!Guid.TryParseExact(value, "D", out var id) || id == Guid.Empty || value != id.ToString("D"))
        {
            var message = $"Выберите файл из медиатеки для поля «{field.Name}».";
            throw new ContentRequestException(ContentError.InvalidRequest, message);
        }

        var key = (id, code);
        var kinds = field.MediaTypes is { Count: > 0 } ? field.MediaTypes : BuiltInFieldTypes.MediaKinds;
        var size = string.IsNullOrEmpty(field.MaxSizeMb)
            ? default(int?) : int.Parse(field.MaxSizeMb, CultureInfo.InvariantCulture);
        if (bindings.TryGetValue(key, out var current))
        {
            kinds = current.Kinds.Intersect(kinds).ToArray();
            if (kinds.Count == 0)
            {
                var message = $"Выберите другой формат файла для поля «{field.Name}».";
                throw new ContentRequestException(ContentError.InvalidRequest, message);
            }
            if (!size.HasValue || current.MaxSizeMb < size)
            {
                size = current.MaxSizeMb;
            }
        }
        bindings[key] = new MediaBinding(id, code, kinds, size);
    }
}
