using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal sealed record SchemaSource(long VersionId, Designer Design)
{
    internal static void ValidatePlacements(IReadOnlyList<ISchemaPlacement> placements)
    {
        var codes = new HashSet<string>();
        foreach (var item in placements)
        {
            if (item is null || item.PublicId == Guid.Empty)
            {
                throw Invalid("Выберите тип для каждого элемента.");
            }
            SchemaDefinitionDraft.ValidateCode(item.Code, "Placement code");
            FormCompiler.Label(item.Label);
            if (!codes.Add(item.Code))
            {
                throw Invalid("Укажите разные коды для элементов.");
            }
        }
    }

    internal static async Task<Dictionary<(Guid, string), SchemaSource>> ReadAsync(
        ContentDbContext database,
        IEnumerable<ISchemaPlacement> placements,
        Func<Designer, bool> accepts,
        string message,
        CancellationToken token)
    {
        var pins = placements.Select(placement =>
        {
            var number = ContentIdentifiers.Positive(placement.Version, "version");
            if (ContentIdentifiers.Format(number) != placement.Version)
            {
                throw Invalid("Проверьте номер версии выбранного типа.");
            }
            return (placement.PublicId, number);
        }).Distinct().ToArray();
        var versions = await FieldStore.ResolveVersionsAsync(database, pins, false, token).ConfigureAwait(false);
        var ids = versions.Values.ToArray();
        var designs = await DesignStore.ReadDesignsAsync<Designer>(database, ids, token).ConfigureAwait(false);
        if (designs.Count != ids.Length || !designs.Values.All(accepts))
        {
            throw Invalid(message);
        }

        var sources = new Dictionary<(Guid, string), SchemaSource>();
        foreach (var ((publicId, version), id) in versions)
        {
            var number = ContentIdentifiers.Format(version);
            var key = (publicId, number);
            var source = new SchemaSource(id, designs[id]);
            sources.Add(key, source);
        }
        return sources;
    }

    internal static Task RequirePublicationsAsync(
        ContentDbContext database,
        IReadOnlyList<ISchemaPlacement> placements,
        IReadOnlyList<ISchemaPlacement>? basis,
        string message,
        CancellationToken token)
    {
        var previous = basis?.ToDictionary(item => item.Code);
        var additions = placements.Where(item => previous is null || !previous.TryGetValue(item.Code, out var before)
            || before.PublicId != item.PublicId || before.Version != item.Version)
            .Select(item => (item.PublicId, item.Version)).ToHashSet();
        return DesignCatalog.RequirePublishedAsync(database, additions, message, token);
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
