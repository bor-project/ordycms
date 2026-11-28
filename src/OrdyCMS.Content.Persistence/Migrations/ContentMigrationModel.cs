using Microsoft.EntityFrameworkCore;

namespace OrdyCMS.Content.Persistence.Migrations;

internal static class ContentMigrationModel
{
    internal static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "11.0.0")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);
        modelBuilder.UseIdentityByDefaultColumns();
    }
}
