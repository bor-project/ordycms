using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class SiteSchema
{
    internal const string Prefix = "ordy_site_";

    internal static async Task<CreateSchemaRequest> CompileAsync(
        ContentDbContext database,
        SiteDefinition site,
        SiteDefinition? basis,
        ContentOptions options,
        CancellationToken token)
    {
        SchemaDefinitionDraft.ValidateCode(site.Code, "Site code");
        var modelCode = Prefix + site.Code;
        SchemaDefinitionDraft.ValidateCode(modelCode, "Model code");
        FormCompiler.Label(site.Name);
        if (basis is not null && basis.Code != site.Code)
        {
            throw Invalid("Нельзя менять код существующего типа сайта.");
        }
        ValidateTree(site.Nodes);

        const string pageMessage = "Добавьте самостоятельную страницу из каталога.";
        var sources = await SchemaSource.ReadAsync(database, site.Nodes, design => design.Page is not null, pageMessage, token)
            .ConfigureAwait(false);
        const string message = "Выберите опубликованные версии добавляемых или изменённых страниц.";
        var previous = basis?.Nodes;
        await SchemaSource.RequirePublicationsAsync(database, site.Nodes, previous, message, token).ConfigureAwait(false);

        var slots = sources.Values.SelectMany(source => source.Design.Page!.Slots);
        var maxWidgets = options.MaxSchemaTypes - sources.Count - 2;
        var builder = await DocumentSchemaBuilder.LoadAsync(database, site.Code, slots, maxWidgets, token)
            .ConfigureAwait(false);
        var pages = sources.ToDictionary(entry => entry.Key, entry =>
        {
            var source = entry.Value;
            return builder.AddPage(source.Design.Page!, source.VersionId);
        });
        var nodes = site.Nodes.Select(node =>
        {
            var page = pages[(node.PublicId, node.Version)];
            return node with { TypeCode = page.Code, Slots = page.Slots };
        }).ToArray();
        var definition = site with { Nodes = nodes };
        builder.AddSite(definition);
        return builder.Build(modelCode, site: definition);
    }

    private static void ValidateTree(IReadOnlyList<SiteNode> nodes)
    {
        if (nodes is not { Count: >= 1 and <= 64 })
        {
            throw Invalid("Добавьте от 1 до 64 страниц.");
        }
        SchemaSource.ValidatePlacements(nodes);
        var index = nodes.ToDictionary(node => node.Code);
        var paths = new HashSet<(string Parent, string Slug)>();
        var roots = 0;
        foreach (var node in nodes)
        {
            if (node.Code is "site_name" or "domain")
            {
                throw Invalid("Коды site_name и domain зарезервированы для свойств сайта.");
            }

            if (node.Parent is null)
            {
                roots++;
                if (node.Slug != string.Empty)
                {
                    throw Invalid("Оставьте адрес главной страницы пустым.");
                }
                continue;
            }

            if (!index.ContainsKey(node.Parent))
            {
                throw Invalid("Выберите существующую родительскую страницу.");
            }
            if (!ValidSlug(node.Slug))
            {
                throw Invalid("Укажите в адресе от 1 до 80 строчных латинских букв и цифр. Разделяйте слова одним дефисом.");
            }
            var path = (node.Parent, node.Slug);
            if (!paths.Add(path))
            {
                throw Invalid("Укажите разные адреса для страниц с одним родителем.");
            }
        }
        if (roots != 1)
        {
            throw Invalid("Выберите одну главную страницу.");
        }

        foreach (var node in nodes)
        {
            var visited = new HashSet<string>();
            var current = node;
            while (current.Parent is { } parent)
            {
                if (!visited.Add(current.Code))
                {
                    throw Invalid("Страница не может быть родителем самой себя или своего предка.");
                }
                if (visited.Count >= 12)
                {
                    throw Invalid("Сократите вложенность страниц до 12 уровней с учётом главной страницы.");
                }
                current = index[parent];
            }
        }
    }

    private static bool ValidSlug(string? value) =>
        value is { Length: > 0 and <= 80 }
        && value[0] != '-' && value[^1] != '-' && !value.Contains("--", StringComparison.Ordinal)
        && value.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
