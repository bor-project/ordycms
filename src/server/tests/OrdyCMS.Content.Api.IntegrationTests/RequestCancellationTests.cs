using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrdyCMS.Api.Http;

internal static class RequestCancellationTests
{
    public static async Task RunAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = deadline.Token;
        using var logs = new CancellationLogProvider();
        var started = Channel.CreateUnbounded<string>();
        var completed = Channel.CreateUnbounded<(string Path, int Status, bool Started)>();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders().SetMinimumLevel(LogLevel.Debug).AddProvider(logs);
        builder.Services.AddProblemDetails();
        await using var app = builder.Build();
        app.Use(async (context, next) =>
        {
            await next(context).ConfigureAwait(false);
            if (context.Request.Path.Value!.StartsWith("/cancel", StringComparison.Ordinal))
            {
                completed.Writer.TryWrite((context.Request.Path.Value, context.Response.StatusCode, context.Response.HasStarted));
            }
        });
        app.UseExceptionHandler();
        app.UseMiddleware<RequestCancellationMiddleware>();
        app.MapGet("/health", () => "ok");
        app.MapGet("/cancel", WaitForAbortAsync);
        app.MapGet("/cancel-started", WaitForAbortAsync);
        app.MapGet("/timeout", (HttpContext _) => Task.FromException(new OperationCanceledException("Independent cancellation.")));
        await app.StartAsync(token).ConfigureAwait(false);
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            foreach (var path in new[] { "/cancel", "/cancel-started" })
            {
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
                var pending = client.GetAsync(path, cancellation.Token);
                Ensure(await started.Reader.ReadAsync(token).ConfigureAwait(false) == path, "The cancellation endpoint was not reached.");
                await cancellation.CancelAsync().ConfigureAwait(false);
                var canceled = await pending.ContinueWith(result => result.IsCanceled, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).ConfigureAwait(false);
                Ensure(canceled, "The client request was not canceled.");
                var result = await completed.Reader.ReadAsync(token).ConfigureAwait(false);
                Ensure(result.Path == path, "The canceled pipeline did not complete.");
                Ensure(result.Status == (path == "/cancel" ? 499 : 200), "Cancellation changed the response status incorrectly.");
                Ensure(result.Started == (path == "/cancel-started"), "Cancellation changed the response headers incorrectly.");
                Ensure(await client.GetStringAsync("/health", token).ConfigureAwait(false) == "ok", "Cancellation blocked subsequent requests.");
            }
            Ensure(logs.Entries.Count(entry => entry.Category == typeof(RequestCancellationMiddleware).FullName
                && entry.Level == LogLevel.Debug && entry.Exception is OperationCanceledException) == 2,
                "Canceled requests were not logged with their exception objects.");
            Ensure(!logs.Entries.Any(entry => entry.Level >= LogLevel.Warning), "Client cancellation produced a server error.");
            using var timeout = await client.GetAsync("/timeout", token).ConfigureAwait(false);
            Ensure(timeout.StatusCode == HttpStatusCode.InternalServerError, "An unrelated cancellation was swallowed.");
            Ensure(await client.GetStringAsync("/health", token).ConfigureAwait(false) == "ok", "An independent failure blocked the server.");
            Console.WriteLine("PASS: canceled HTTP requests complete before and after headers, preserve server availability, and retain unrelated failures.");
        }
        finally
        {
            await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        async Task WaitForAbortAsync(HttpContext context)
        {
            if (context.Request.Path == "/cancel-started")
            {
                await context.Response.WriteAsync("started", token).ConfigureAwait(false);
                await context.Response.Body.FlushAsync(token).ConfigureAwait(false);
            }
            started.Writer.TryWrite(context.Request.Path.Value!);
            await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class CancellationLogProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, LogLevel Level, Exception? Exception)> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CancellationLogger(categoryName, Entries);
        public void Dispose() { }
    }

    private sealed class CancellationLogger : ILogger
    {
        private readonly string _category;
        private readonly ConcurrentQueue<(string Category, LogLevel Level, Exception? Exception)> _entries;

        /// <summary>
        /// ctor
        /// </summary>
        public CancellationLogger(string category, ConcurrentQueue<(string Category, LogLevel Level, Exception? Exception)> entries)
        {
            _category = category;
            _entries = entries;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            _entries.Enqueue((_category, logLevel, exception));
        }
    }
}
