using Microsoft.EntityFrameworkCore;

namespace OrdyCMS.Content.Persistence.Migrations;

public sealed class ContentMigrationDbContext : DbContext
{
    /// <summary>
    /// ctor
    /// </summary>
    public ContentMigrationDbContext(DbContextOptions<ContentMigrationDbContext> options)
        : base(options)
    {
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        options.UseNpgsql(connectionString, postgres => postgres
            .MigrationsAssembly(typeof(ContentMigrationDbContext).Assembly.GetName().Name)
            .MigrationsHistoryTable("__EFMigrationsHistory", "content_migrations"));
    }
}
