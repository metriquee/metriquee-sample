using Metriquee.NetCore.Checks;

namespace Metriquee.Sample.Api;

// Healthy while the in-memory store has orders, Degraded when it is empty.
public sealed class OrderStoreHealthCheck(OrderStore store) : IMetriqueeChecker
{
    public Task<MetriqueeCheckResult> CheckHealthAsync(CancellationToken ct = default) =>
        Task.FromResult(store.Count > 0
            ? MetriqueeCheckResult.Healthy($"{store.Count} orders in store",
                new Dictionary<string, object?> { ["orders"] = store.Count })
            : MetriqueeCheckResult.Degraded("Order store is empty"));
}

// Simulates an unreliable downstream: mostly healthy, sometimes degraded, occasionally throws.
public sealed class FlakyDependencyHealthCheck : IMetriqueeChecker
{
    public Task<MetriqueeCheckResult> CheckHealthAsync(CancellationToken ct = default) =>
        Random.Shared.Next(10) switch
        {
            0 => throw new HttpRequestException("flaky-dependency: connection refused"),
            1 or 2 => Task.FromResult(MetriqueeCheckResult.Degraded("flaky-dependency: slow responses")),
            _ => Task.FromResult(MetriqueeCheckResult.Healthy("flaky-dependency: ok"))
        };
}
