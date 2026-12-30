using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrdyCMS.Api.Content;
using OrdyCMS.Api.Media;
using OrdyCMS.Content;
using OrdyCMS.Data;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Media;
using OrdyCMS.Media;

var connection = Environment.GetEnvironmentVariable("ORDYCMS_TEST_CONNECTION")
    ?? throw new InvalidOperationException("Set ORDYCMS_TEST_CONNECTION to a disposable database.");
await StorageChecks.RunAsync().ConfigureAwait(false);
await VariantStorageChecks.RunAsync().ConfigureAwait(false);
Console.WriteLine("PASS storage, cache, limits, cancellation and adapter substitution");
var duration = TimeSpan.FromSeconds(150);
using var timeout = new CancellationTokenSource(duration);
var token = timeout.Token;
var root = Directory.CreateTempSubdirectory("ordycms-library-");
try
{
    var options = new WebApplicationOptions { EnvironmentName = "Testing" };
    var builder = WebApplication.CreateBuilder(options);
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.SetMinimumLevel(LogLevel.Error);
    builder.Configuration["ConnectionStrings:Content"] = connection;
    builder.Configuration["Media:RootPath"] = root.FullName;
    builder.Services.AddProblemDetails();
    builder.Services.AddContentPersistence(connection);
    builder.Services.AddContentModule();
    builder.Services.AddContentApi();
    builder.Services.AddMediaModule(builder.Configuration);
    await using var app = builder.Build();
    app.UseExceptionHandler();
    app.UseContentApiLimits();
    app.MapContentApi();
    app.MapMediaApi();
    await using (var scope = app.Services.CreateAsyncScope())
    {
        var content = scope.ServiceProvider.GetRequiredService<ContentDbContext>();
        var media = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        await content.Database.MigrateAsync(token).ConfigureAwait(false);
        await media.Database.MigrateAsync(token).ConfigureAwait(false);
    }
    await app.StartAsync(token).ConfigureAwait(false);
    try
    {
        var server = app.Services.GetRequiredService<IServer>();
        var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        var checks = new MediaChecks(client, token);
        await checks.RunAsync().ConfigureAwait(false);
    }
    finally
    {
        await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
    }
}
finally
{
    root.Delete(true);
}
