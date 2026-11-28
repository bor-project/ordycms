using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Data.Design;

public sealed class ContentDbContextFactory : IDesignTimeDbContextFactory<ContentDbContext>
{
    public ContentDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Content")
            ?? "Host=localhost;Port=5432;Database=ordycms;Username=ordycms";
        var options = new DbContextOptionsBuilder<ContentDbContext>();
        ContentDbContextOptions.Configure(options, connectionString);

        return new ContentDbContext(options.Options);
    }
}
