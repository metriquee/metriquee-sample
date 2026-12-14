using System.Collections.Concurrent;
using Metriquee.NetCore.Abstractions;
using Metriquee.NetCore.Extensions;
using Metriquee.Sample.Api;

var builder = WebApplication.CreateBuilder(args);

// Everything (connection string, body capture, intervals) comes from the "Metriquee" section,
// so the same image runs against any stack: set Metriquee__Sender__ConnectionString.
builder.Services.AddMetriquee(opts =>
{
    builder.Configuration.GetSection("Metriquee").Bind(opts);
    opts.Health.AddChecker<OrderStoreHealthCheck>("order-store", 15);
    opts.Health.AddChecker<FlakyDependencyHealthCheck>("flaky-dependency", 20);
});

builder.Services.AddSingleton<OrderStore>();

var app = builder.Build();

app.UseMetriquee();

app.MapGet("/", () => Results.Ok(new { name = "Metriquee sample API", endpoints = new[] { "/api/orders", "/api/auth/login", "/api/demo/slow", "/api/demo/error", "/api/demo/nested-error", "/api/demo/random", "/api/demo/big", "/api/demo/checkout" } }));

var orders = app.MapGroup("/api/orders");
orders.MapGet("/", (OrderStore store) => store.All());
orders.MapGet("/{id:int}", (int id, OrderStore store) =>
    store.Get(id) is { } o ? Results.Ok(o) : Results.NotFound(new { error = $"Order {id} not found" }));
orders.MapPost("/", (CreateOrder req, OrderStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.Customer) || req.Amount <= 0)
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["order"] = ["Customer is required and Amount must be positive."]
        });
    var order = store.Add(req.Customer, req.Amount);
    return Results.Created($"/api/orders/{order.Id}", order);
});
orders.MapDelete("/{id:int}", (int id, OrderStore store) =>
    store.Remove(id) ? Results.NoContent() : Results.NotFound());

// Body masking check: "password" and "cardNumber" must arrive at the platform as ***.
app.MapPost("/api/auth/login", (LoginRequest req) =>
    req.Password == "letmein"
        ? Results.Ok(new { token = "sample-token", user = req.Email })
        : Results.Unauthorized());

// Failure scenarios for the exception, latency and status-code views.
var demo = app.MapGroup("/api/demo");
demo.MapGet("/slow", async (int? ms) =>
{
    var delay = Math.Clamp(ms ?? Random.Shared.Next(300, 1500), 0, 10_000);
    await Task.Delay(delay);
    return Results.Ok(new { delayedMs = delay });
});
demo.MapGet("/error", () => { throw new InvalidOperationException("Sample failure: payment gateway timeout"); });
demo.MapGet("/nested-error", () =>
{
    try { _ = int.Parse("not-a-number"); }
    catch (FormatException ex) { throw new ApplicationException("Order import failed", ex); }
    return Results.Ok();
});
demo.MapGet("/random", () => Random.Shared.Next(10) switch
{
    0 => throw new TimeoutException("Random downstream timeout"),
    1 or 2 => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
    3 => Results.BadRequest(new { error = "Random bad request" }),
    _ => Results.Ok(new { ok = true })
});
demo.MapGet("/big", () => Results.Ok(new { payload = new string('x', 20_000) }));

// IMetriquee: the request's user and a tag, and a handled exception sent with CaptureException
// (shown as "handled" on the Exceptions page; the request is a 422, not a 5xx).
demo.MapPost("/checkout", (CheckoutRequest req, IMetriquee metriquee) =>
{
    metriquee.SetUser(new MetriqueeUser(req.UserId, req.Email));
    metriquee.SetTag("tenant", req.Tenant);
    try
    {
        if (req.Amount > 1000) throw new PaymentDeclinedException($"Card declined for {req.Amount:0.00}");
        return Results.Ok(new { paid = req.Amount });
    }
    catch (PaymentDeclinedException ex)
    {
        metriquee.CaptureException(ex, new Dictionary<string, string> { ["provider"] = "sample-pay" });
        return Results.UnprocessableEntity(new { error = ex.Message });
    }
});

// Alert webhook receiver: point a Metriquee webhook channel at http://metriquee-sample-api:8080/webhooks/alerts
// to see alert delivery end to end. The last payloads are readable at GET /webhooks/alerts.
var received = new ConcurrentQueue<string>();
app.MapPost("/webhooks/alerts", async (HttpRequest req, ILogger<Program> log) =>
{
    using var reader = new StreamReader(req.Body);
    var body = await reader.ReadToEndAsync();
    received.Enqueue(body);
    while (received.Count > 50) received.TryDequeue(out _);
    log.LogInformation("Alert webhook received: {Body}", body);
    return Results.Ok();
});
app.MapGet("/webhooks/alerts", () => received.ToArray());

app.Run();

namespace Metriquee.Sample.Api
{
    public sealed record Order(int Id, string Customer, decimal Amount, DateTimeOffset CreatedAt);
    public sealed record CreateOrder(string Customer, decimal Amount, string? CardNumber);
    public sealed record LoginRequest(string Email, string Password);
    public sealed record CheckoutRequest(string UserId, string Email, string Tenant, decimal Amount);
    public sealed class PaymentDeclinedException(string message) : Exception(message);

    public sealed class OrderStore
    {
        private readonly ConcurrentDictionary<int, Order> _orders = new();
        private int _nextId;

        public OrderStore()
        {
            Add("Acme Ltd", 120.50m);
            Add("Globex", 42m);
        }

        public IEnumerable<Order> All() => _orders.Values.OrderBy(o => o.Id);
        public Order? Get(int id) => _orders.GetValueOrDefault(id);
        public bool Remove(int id) => _orders.TryRemove(id, out _);
        public int Count => _orders.Count;

        public Order Add(string customer, decimal amount)
        {
            var order = new Order(Interlocked.Increment(ref _nextId), customer, amount, DateTimeOffset.UtcNow);
            _orders[order.Id] = order;
            return order;
        }
    }
}
