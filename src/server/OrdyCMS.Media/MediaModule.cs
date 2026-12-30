using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrdyCMS.Content;
using OrdyCMS.Data.Media;

namespace OrdyCMS.Media;

public static class MediaModule
{
    public static IServiceCollection AddMediaModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("Content")
            ?? throw new InvalidOperationException("ConnectionStrings:Content is required.");
        services.AddDbContextFactory<MediaDbContext>(options => MediaDbContext.Configure(options, connection));
        services.AddMediaFiles(configuration);
        services.AddScoped<IMediaReader, MediaReader>();
        services.AddScoped<IMediaWriter, MediaWriter>();
        services.AddScoped<IMediaFolders, MediaFolders>();
        services.AddScoped<IMediaBindings, MediaBindings>();
        return services;
    }
}
