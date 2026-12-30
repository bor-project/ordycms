using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class PageSchema
{
    internal const string Prefix = "ordy_page_";

    internal static async Task<CreateSchemaRequest> CompileAsync(
        ContentDbContext database,
        PageDefinition page,
        PageDefinition? basis,
        ContentOptions options,
        CancellationToken token)
    {
        SchemaDefinitionDraft.ValidateCode(page.Code, "Page code");
        var modelCode = Prefix + page.Code;
        SchemaDefinitionDraft.ValidateCode(modelCode, "Model code");
        FormCompiler.Label(page.Name);
        if (basis is not null && basis.Code != page.Code)
        {
            throw Invalid("Нельзя менять код существующей страницы.");
        }
        if (page.Slots is not { Count: >= 1 and <= 64 })
        {
            throw Invalid("Разместите на странице от 1 до 64 виджетов.");
        }
        SchemaSource.ValidatePlacements(page.Slots);
        if (page.Slots.Any(slot => slot.Width is < 1 or > 12))
        {
            throw Invalid("Укажите ширину виджета от 1 до 12 колонок.");
        }

        var maxWidgets = options.MaxSchemaTypes - 1;
        var builder = await DocumentSchemaBuilder.LoadAsync(database, page.Code, page.Slots, maxWidgets, token)
            .ConfigureAwait(false);
        const string message = "Выберите опубликованные версии добавляемых или изменённых виджетов.";
        var previous = basis?.Slots;
        await SchemaSource.RequirePublicationsAsync(database, page.Slots, previous, message, token).ConfigureAwait(false);
        var definition = builder.AddPage(page);
        return builder.Build(modelCode, page: definition);
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
