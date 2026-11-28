using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace OrdyCMS.Content.Persistence.Migrations;

[DbContext(typeof(ContentMigrationDbContext))]
public sealed class ContentMigrationDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        ContentMigrationModel.Configure(modelBuilder);
    }
}
