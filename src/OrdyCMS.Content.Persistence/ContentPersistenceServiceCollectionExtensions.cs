using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdyCMS.Content.Persistence.Generated.Context;
using OrdyCMS.Content.Persistence.Migrations;

namespace OrdyCMS.Content.Persistence;

public static class ContentPersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddContentPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<ContentDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContextFactory<ContentMigrationDbContext>(options =>
            ContentMigrationDbContext.Configure(options, connectionString));

        return services;
    }
}
