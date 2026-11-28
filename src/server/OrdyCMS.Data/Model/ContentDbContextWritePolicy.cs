using Microsoft.EntityFrameworkCore;

namespace OrdyCMS.Data.Context;

public partial class ContentDbContext
{
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAppendOnly();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    private void EnsureAppendOnly()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Content model tables accept INSERT only. Create a new version or activation.");
        }
    }
}
