using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

public interface IContentRemovalWriter
{
    Task RemoveAsync(Guid publicId, RemoveContentRequest request, CancellationToken token);
}

internal sealed class ContentRemovalWriter : IContentRemovalWriter
{
    private readonly IDbContextFactory<ContentDbContext> _factory;

    /// <summary>
    /// ctor
    /// </summary>
    public ContentRemovalWriter(IDbContextFactory<ContentDbContext> factory)
    {
        _factory = factory;
    }

    public async Task RemoveAsync(Guid publicId, RemoveContentRequest request, CancellationToken token)
    {
        var version = ContentIdentifiers.Positive(request.ExpectedLatestVersion, nameof(request.ExpectedLatestVersion));
        var sequence = ContentIdentifiers.NonNegative(request.ExpectedSequence, nameof(request.ExpectedSequence));
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var itemId = await database.ContentItems.Where(item => item.PublicId == publicId)
            .Select(item => (long?)item.Id).SingleOrDefaultAsync(token).ConfigureAwait(false) ?? throw Missing();
        await LockExistingAsync(database, itemId, token).ConfigureAwait(false);
        var state = await database.ContentItems.AsNoTracking().Where(item => item.Id == itemId)
            .Select(item => new
            {
                Version = item.ContentRevisions.Max(revision => revision.Version),
                Sequence = item.ContentActivations.Max(entry => (long?)entry.Sequence) ?? 0L,
                Active = item.ContentActivations.OrderByDescending(row => row.Sequence)
                    .Select(row => row.ContentRevisionId).FirstOrDefault()
            }).SingleAsync(token).ConfigureAwait(false);
        if (state.Version != version || state.Sequence != sequence)
        {
            throw new ContentRequestException(ContentError.Conflict, "Экземпляр изменился. Обновите страницу и проверьте версию.");
        }
        var owners = await InstancePublication.UsagesAsync(database, itemId, true, token).ConfigureAwait(false);
        if (await owners.AnyAsync(token).ConfigureAwait(false))
        {
            throw new ContentRequestException(ContentError.Conflict,
                "Экземпляр используется. Откройте «Где используется» и отвяжите его во всех объектах.");
        }
        if (state.Active.HasValue)
        {
            var withdrawal = new ContentActivation { ContentItemId = itemId };
            database.ContentActivations.Add(withdrawal);
            await database.SaveChangesAsync(token).ConfigureAwait(false);
        }
        var removal = new ContentRemoval { ContentItemId = itemId };
        database.ContentRemovals.Add(removal);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
    }

    internal static async Task LockExistingAsync(ContentDbContext database, long itemId, CancellationToken token)
    {
        var command = (FormattableString)$"SELECT pg_advisory_xact_lock(-{itemId})";
        await database.Database.ExecuteSqlAsync(command, token).ConfigureAwait(false);
        if (await database.ContentRemovals.AnyAsync(row => row.ContentItemId == itemId, token).ConfigureAwait(false))
        {
            throw Missing();
        }
    }

    private static ContentRequestException Missing() => new(ContentError.NotFound, "Экземпляр не найден.");
}
