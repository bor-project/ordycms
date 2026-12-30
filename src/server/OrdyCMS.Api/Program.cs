using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OrdyCMS.Api.Health;
using OrdyCMS.Api.Http;
using OrdyCMS.Api.Content;
using OrdyCMS.Api.Media;
using OrdyCMS.Media;
using OrdyCMS.Content;
using OrdyCMS.Data;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    var debugSettings = builder.Configuration["ORDYCMS_DEBUG_SETTINGS"];
    if (builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(debugSettings))
    {
        builder.Configuration.AddJsonFile(debugSettings, optional: true);
    }

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());
    builder.Services.AddProblemDetails();
    builder.Services.AddContentPersistence(builder.Configuration.GetConnectionString("Content")
        ?? throw new InvalidOperationException("ConnectionStrings:Content is required."));
    builder.Services.AddContentModule(options => builder.Configuration.GetSection("Content").Bind(options));
    builder.Services.AddContentApi();
    builder.Services.AddMediaModule(builder.Configuration);
    builder.Services.AddHealthChecks()
        .AddCheck<ContentDatabaseHealthCheck>("content", tags: ["ready"]);

    var app = builder.Build();
    app.UseSerilogRequestLogging();
    app.UseExceptionHandler();
    app.UseMiddleware<RequestCancellationMiddleware>();
    app.UseContentApiLimits();
    app.MapContentApi();
    app.MapMediaApi();
    app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/api/health", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready")
    });

    await app.RunAsync().ConfigureAwait(false);
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "Application terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    await Log.CloseAndFlushAsync().ConfigureAwait(false);
}
