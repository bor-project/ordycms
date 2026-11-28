using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using OrdyCMS.Data.PostgreSql;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Data;

internal static class ContentDbContextOptions
{
    internal static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        options.ReplaceService<IMigrationsSqlGenerator, ContentMigrationsSqlGenerator>();
        options.UseNpgsql(connectionString, postgres => postgres
            .MigrationsAssembly(typeof(ContentDbContext).Assembly.GetName().Name)
            .MigrationsHistoryTable("__EFMigrationsHistory", "content_migrations"));
    }
}
