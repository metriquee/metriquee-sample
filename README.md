# Metriquee sample API

A small ASP.NET Core (.NET 10) Web API instrumented with **Metriquee.NetCore**, used to exercise the
whole platform end to end: agent → ingest API → RabbitMQ → worker → Mongo/Elasticsearch →
query API → dashboard.

The SDK is **not** taken from nuget.org. `nuget.config` maps `Metriquee.NetCore` to the package packed
out of the sibling `../metriquee-netcore` checkout, so the sample always runs your current SDK code.

```
Metriquee/                  (main folder)
├── metriquee-netcore/      SDK source  → packed to Metriquee.NetCore/bin/Release/*.nupkg
├── metriquee-self-hosted/  platform (docker compose stack + dashboard)
└── metriquee-sample/       this repo
```

## What it does

| Endpoint | Purpose |
|---|---|
| `GET/POST/DELETE /api/orders[/{id}]` | Normal CRUD traffic, 201/204/400/404 |
| `POST /api/auth/login` | Body masking: `password` and `cardNumber` must show as `***` |
| `GET /api/demo/slow?ms=` | Latency (p95/p99) |
| `GET /api/demo/error`, `/nested-error` | Unhandled exceptions (with inner exception) |
| `GET /api/demo/random` | Mixed 200/400/503/exception |
| `GET /api/demo/big` | 20 KB response, body truncation |
| `POST /api/demo/checkout` | `IMetriquee`: user and `tenant` tag on the request; an amount over 1000 sends a handled exception (`CaptureException`) and answers 422. Also an own OpenTelemetry span, `charge card` (ActivitySource `Sample.Checkout`) |
| `GET /api/demo/chain` | Distributed tracing: two `HttpClient` calls back into the API; the trace page shows the request, both client spans and the server spans they caused as one waterfall |

Two custom health checks (`order-store`, `flaky-dependency`) report Healthy/Degraded/Unhealthy.

## Run in Docker (no local .NET SDK needed)

1. Start the platform: `cd ../metriquee-self-hosted/infrastructure; ./dev-env.ps1; docker compose -f docker-compose.yml -f docker-compose.build.yml up -d --build`
   (`dev-env.ps1` writes a `.env` with random passwords once; the stack has no default passwords).
2. Open http://localhost:8380, create the operator account, **Register app**, copy the API key.
3. Start the sample on the stack network:

   ```powershell
   Set-Content .env "METRIQUEE_API_KEY=<key from the dashboard>"   # .env is git-ignored
   docker compose up -d --build
   ```

   A new key works at once. While the platform is unreachable the SDK keeps events in memory and
   retries; a rejected key (401) is logged once and not retried.

4. Generate traffic: `./traffic.ps1` (default `http://localhost:5080`), then watch the dashboard.
5. Alerts: add a webhook channel with URL `http://metriquee-sample-api:8080/webhooks/alerts`;
   received payloads are listed at http://localhost:5080/webhooks/alerts.

The platform's end-to-end test (`metriquee-self-hosted/tests/e2e/run.mjs`) runs this sample against a
throwaway stack; it sets `METRIQUEE_NETWORK` to that stack's network (default
`metriquee-platform_metriquee-net`).

## Run locally (needs the .NET 10 SDK)

```powershell
./pack-local.ps1            # pack the SDK from ../metriquee-netcore and refresh the cache
dotnet run --project Metriquee.Sample.Api
```

Set the connection string in `Metriquee.Sample.Api/appsettings.json` (`http://<apiKey>@localhost:8380/ingest`)
or via `Metriquee__Sender__ConnectionString`.
