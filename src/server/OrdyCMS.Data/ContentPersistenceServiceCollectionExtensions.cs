using Microsoft.Extensions.DependencyInjection;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Data;

public static class ContentPersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddContentPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContextFactory<ContentDbContext>(options =>
            ContentDbContextOptions.Configure(options, connectionString));

        return services;
    }
}
