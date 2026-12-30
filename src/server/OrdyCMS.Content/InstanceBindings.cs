using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed class InstanceBindings
{
    private readonly List<Binding> _bindings = [];

    internal bool IsStatic { get; set; }

    internal void Bind(DataValue value, string type, Guid publicId)
    {
        var binding = new Binding(value, type, publicId);
        _bindings.Add(binding);
    }

    internal async Task PrepareAsync(
        ContentDbContext database,
        ContentRevision revision,
        Designer? designer,
        CancellationToken token)
    {
        if (IsStatic)
        {
            var marker = new StaticInstance { ContentRevision = revision };
            database.StaticInstances.Add(marker);
        }
        if (_bindings.Count == 0)
        {
            return;
        }

        var slots = designer?.Page?.Slots ?? designer?.Site?.Nodes.SelectMany(node => node.Slots!) ?? [];
        var expected = slots.DistinctBy(slot => slot.TypeCode)
            .ToDictionary(slot => slot.TypeCode!, slot => (slot.PublicId, slot.Version));
        foreach (var page in designer?.Site?.Nodes ?? [])
        {
            var pin = (page.PublicId, page.Version);
            expected[page.TypeCode!] = pin;
        }
        if (designer?.Blueprint is { } root)
        {
            foreach (var rule in BlueprintValues.Children(root))
            {
                expected[rule.TypeCode!] = (rule.PublicId, rule.Version);
            }
        }
        if (_bindings.Any(binding => !expected.ContainsKey(binding.Type)))
        {
            throw Invalid("Здесь нельзя выбрать статический экземпляр. Заполните поля.");
        }
        var keys = _bindings.Select(binding => binding.PublicId).Distinct().ToArray();
        var instances = InstancePublication.Published(database);
        var ids = await instances.Where(row => keys.Contains(row.ContentRevision.ContentItem.PublicId))
            .Select(row => row.ContentRevision.ContentItemId).ToArrayAsync(token).ConfigureAwait(false);
        if (ids.Length != keys.Length)
        {
            throw Invalid("Выберите опубликованный статический экземпляр.");
        }
        await InstancePublication.LockTargetsAsync(database, ids, token).ConfigureAwait(false);
        var targets = await instances.Where(row => ids.Contains(row.ContentRevision.ContentItemId))
            .Select(row => new
            {
                row.ContentRevision.ContentItem.PublicId,
                row.ContentRevision.ContentItemId,
                Model = row.ContentRevision.ModelVersion.ModelDefinition.PublicId,
                row.ContentRevision.ModelVersion.Version
            }).ToDictionaryAsync(row => row.PublicId, token).ConfigureAwait(false);
        foreach (var binding in _bindings)
        {
            var slot = expected[binding.Type];
            if (!targets.TryGetValue(binding.PublicId, out var target) || target.Model != slot.PublicId
                || ContentIdentifiers.Format(target.Version) != slot.Version)
            {
                throw Invalid("Выберите опубликованный статический экземпляр нужного типа и версии.");
            }
            var link = new InstanceReference { DataValue = binding.Value, TargetContentItemId = target.ContentItemId };
            database.InstanceReferences.Add(link);
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);

    private sealed record Binding(DataValue Value, string Type, Guid PublicId);
}
