using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrdyCMS.Content.Persistence.Migrations;

public sealed class ContentMigrationDbContextFactory : IDesignTimeDbContextFactory<ContentMigrationDbContext>
{
    public ContentMigrationDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Content")
            ?? "Host=localhost;Port=5432;Database=ordycms;Username=ordycms";
        var options = new DbContextOptionsBuilder<ContentMigrationDbContext>();
        ContentMigrationDbContext.Configure(options, connectionString);

        return new ContentMigrationDbContext(options.Options);
    }
}
