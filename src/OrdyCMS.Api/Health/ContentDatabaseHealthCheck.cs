using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrdyCMS.Content.Persistence.Migrations;

namespace OrdyCMS.Api.Health;

public sealed class ContentDatabaseHealthCheck : IHealthCheck
{
    private readonly IDbContextFactory<ContentMigrationDbContext> _contextFactory;
    private readonly ILogger<ContentDatabaseHealthCheck> _logger;

    /// <summary>
    /// ctor
    /// </summary>
    public ContentDatabaseHealthCheck(
        IDbContextFactory<ContentMigrationDbContext> contextFactory,
        ILogger<ContentDatabaseHealthCheck> logger)
    {
        _contextFactory = contextFactory;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using (var database = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false))
            {
                var connected = await database.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false);

                if (!connected)
                {
                    return HealthCheckResult.Unhealthy("Content database is unavailable.");
                }

                var pendingMigrations = await database.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false);

                if (pendingMigrations.Any())
                {
                    return HealthCheckResult.Unhealthy("Content database migrations are pending.");
                }

                var schemaExists = await database.Database
                    .SqlQueryRaw<bool>("SELECT to_regclass('content.type_definition') IS NOT NULL AS \"Value\"")
                    .SingleAsync(cancellationToken)
                    .ConfigureAwait(false);

                return schemaExists
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy("Content schema is missing.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Content database health check failed");

            return HealthCheckResult.Unhealthy("Content database is unavailable.", exception);
        }
    }
}
