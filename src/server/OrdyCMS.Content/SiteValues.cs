using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class SiteValues
{
    internal static async Task ValidateAsync(
        ContentDbContext database,
        long revisionId,
        CancellationToken token)
    {
        var fields = await database.ContentRoots.AsNoTracking()
            .Where(root => root.ContentRevisionId == revisionId)
            .SelectMany(root => root.RootValue.ObjectMemberObjectValues)
            .Where(member => member.PropertyDefinition.Code == "site_name" || member.PropertyDefinition.Code == "domain")
            .Select(member => new { member.PropertyDefinition.Code, member.MemberValue.LiteralValue!.LiteralText!.Value })
            .ToDictionaryAsync(field => field.Code, field => field.Value, token).ConfigureAwait(false);
        if (!fields.TryGetValue("site_name", out var name) || string.IsNullOrWhiteSpace(name)
            || name.Length > 160 || name.Trim() != name)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Укажите название сайта до 160 символов без пробелов по краям.");
        }
        if (!fields.TryGetValue("domain", out var domain) || !IsDomain(domain))
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Укажите домен строчными латинскими буквами без протокола, порта и пути. Например, example.org.");
        }
    }

    private static bool IsDomain(string domain)
    {
        if (domain.Length > 253 || !domain.Contains('.'))
        {
            return false;
        }
        foreach (var label in domain.Split('.'))
        {
            if (label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-'
                || label.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            {
                return false;
            }
        }
        return true;
    }

    internal static async Task RequireAvailableAsync(
        ContentDbContext database,
        long itemId,
        long revisionId,
        CancellationToken token)
    {
        var domains = SiteReader.Domains(database);
        var domain = await domains.Where(row => row.ContentRevisionId == revisionId)
            .Select(row => row.Domain).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (domain is null)
        {
            return;
        }

        var command = (FormattableString)$"SELECT pg_advisory_xact_lock(hashtext('ordycms.site.domain'), hashtext({domain}))";
        await database.Database.ExecuteSqlAsync(command, token).ConfigureAwait(false);
        var taken = await domains.Where(row => row.Domain == domain && row.ContentItemId != itemId)
            .AnyAsync(row => row.ContentRevisionId == row.ActiveId, token).ConfigureAwait(false);
        if (taken)
        {
            throw new ContentRequestException(ContentError.Conflict,
                "На этом домене уже опубликован другой сайт. Укажите другой домен или снимите тот сайт с публикации.");
        }
    }
}
