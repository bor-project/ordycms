using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OrdyCMS.Data.Media;

namespace OrdyCMS.Data.Design;

public sealed class MediaDbContextFactory : IDesignTimeDbContextFactory<MediaDbContext>
{
    public MediaDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Content")
            ?? "Host=localhost;Database=ordycms;Username=ordycms";
        var options = new DbContextOptionsBuilder<MediaDbContext>();
        MediaDbContext.Configure(options, connectionString);
        return new MediaDbContext(options.Options);
    }
}
