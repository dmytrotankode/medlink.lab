using MedLink.LIS.Api.Tenancy;
using Microsoft.Extensions.Logging;

namespace MedLink.LIS.Tests.Tenancy;

public class TenantPassTests
{
    private sealed class ListLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Error)> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));
    }

    private static Task<int> Run(string tenantId) => tenantId == "b" ? throw new InvalidOperationException("зламані дані b") : Task.FromResult(tenantId == "a" ? 1 : 2);

    [Fact]
    public async Task Failure_of_one_tenant_is_logged_and_the_others_are_still_processed()
    {
        var log = new ListLogger();
        var visited = new List<string>();
        var done = await TenantPass.SumAsync(new[] { "a", "b", "c" }, log, "тест", t => { visited.Add(t); return Run(t); }, isolateFailures: true, CancellationToken.None);

        Assert.Equal(new[] { "a", "b", "c" }, visited);
        Assert.Equal(3, done);
        var error = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Contains("b", error.Message);
        Assert.IsType<InvalidOperationException>(error.Error);
    }

    [Fact]
    public async Task Single_tenant_pass_on_demand_still_throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TenantPass.SumAsync(new[] { "b" }, new ListLogger(), "тест", Run, isolateFailures: false, CancellationToken.None));
    }

    [Fact]
    public async Task Cancellation_stops_the_pass()
    {
        using var cts = new CancellationTokenSource();
        var visited = new List<string>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TenantPass.SumAsync(new[] { "a", "c" }, new ListLogger(), "тест", t =>
        {
            visited.Add(t);
            cts.Cancel();
            return Task.FromResult(1);
        }, isolateFailures: true, cts.Token));
        Assert.Equal(new[] { "a" }, visited);
    }
}
