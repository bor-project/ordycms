using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal static class StaticFieldItems
{
    private static IQueryable<ContentRevision> ActiveItems(ContentDbContext database) =>
        database.ContentRevisions.AsNoTracking()
            .Where(item => item.ContentItem.ContentRemoval == null && item.Id == item.ContentItem.ContentActivations.OrderByDescending(entry => entry.Sequence)
                .Select(entry => entry.ContentRevisionId).FirstOrDefault())
            .Where(item => item.StaticInstance != null || item.RevisionLayout!.SharedType != null || item.ContentRoot!.RootValue.ObjectMemberObjectValues
                .Any(member => member.PropertyDefinition.Code == "is_static"
                    && member.MemberValue.LiteralValue!.LiteralBoolean!.Value));

    internal static async Task<StaticFieldItem[]> ListAsync(
        ContentDbContext database,
        string target,
        CancellationToken token)
    {
        var separators = new[] { '@', ':' };
        var parts = target.Split(separators);
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "D", out var model))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите тип виджета или страницы.");
        }
        var version = ContentIdentifiers.Positive(parts[1], "version");
        var code = parts[2];
        var rows = await ActiveItems(database)
            .Where(item => item.ModelVersion.ModelDefinition.PublicId == model && item.ModelVersion.Version == version
                && (item.RevisionLayout!.SharedType ?? item.TypeDefinition.Code) == code)
            .OrderBy(item => item.ContentItemId)
            .Select(item => new
            {
                item.ContentItem.PublicId,
                Name = item.RevisionLayout!.Name ?? item.ContentRoot!.RootValue.ObjectMemberObjectValues
                    .Where(member => (member.PropertyDefinition.Code == "title" || member.PropertyDefinition.Code == "name")
                        && member.MemberValue.LiteralValue!.LiteralText != null
                        && member.MemberValue.LiteralValue.LiteralText.Value.Trim() != "")
                    .OrderByDescending(member => member.PropertyDefinition.Code == "title")
                    .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value.Trim().Substring(0, 160))
                    .FirstOrDefault()
            }).ToArrayAsync(token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var name = row.Name ?? row.PublicId.ToString("D");
            return new StaticFieldItem(row.PublicId, name);
        }).ToArray();
    }

    internal static async Task ValidateAsync(
        ContentDbContext database,
        long ownerId,
        Dictionary<Guid, string> expected,
        CancellationToken token)
    {
        if (expected.Count == 0)
        {
            return;
        }
        var ids = expected.Keys.ToArray();
        var rows = await ActiveItems(database)
            .Where(item => item.ContentItemId != ownerId && ids.Contains(item.ContentItem.PublicId))
            .Select(item => new
            {
                item.ContentItem.PublicId,
                Model = item.ModelVersion.ModelDefinition.PublicId,
                item.ModelVersion.Version,
                Code = item.RevisionLayout!.SharedType ?? item.TypeDefinition.Code
            }).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length != expected.Count || rows.Any(row => expected[row.PublicId] != $"{row.Model:D}@{row.Version}:{row.Code}"))
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Выберите другой опубликованный статический экземпляр указанного типа.");
        }
    }
}
