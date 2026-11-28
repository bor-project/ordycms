using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrdyCMS.Content.Persistence;
using OrdyCMS.Content.Persistence.Migrations;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory
    });
    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());
    builder.Services.AddContentPersistence(builder.Configuration.GetConnectionString("Content")
        ?? throw new InvalidOperationException("ConnectionStrings:Content is required."));

    using (var host = builder.Build())
    {
        var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OrdyCMS.Content.Migrator");
        var contextFactory = host.Services.GetRequiredService<IDbContextFactory<ContentMigrationDbContext>>();

        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

        try
        {
            await host.StartAsync().ConfigureAwait(false);
            var cancellationToken = lifetime.ApplicationStopping;

            await using (var database = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false))
            {
                logger.LogInformation("Applying content database migrations");
                await database.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Content database migrations applied");
            }
        }
        catch (OperationCanceledException exception) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Content database migration canceled");
            Environment.ExitCode = 130;
        }
        finally
        {
            await host.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
}
catch (Exception exception)
{
    Log.Fatal(exception, "Content database migration failed");
    Environment.ExitCode = 1;
}
finally
{
    await Log.CloseAndFlushAsync().ConfigureAwait(false);
}
