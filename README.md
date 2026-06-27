# PDX — Booking Microservice Extraction

Reference project that extracts the **Booking** module from a monolith into a standalone **.NET 8
microservice**, demonstrating an incremental **Strangler Fig** migration toward an **event-driven,
eventually-consistent** architecture (Azure Service Bus).

> This file is the front door. Deeper detail lives in [`docs/PROGRESS.md`](docs/PROGRESS.md)
> (current state, repo layout, next steps) and [`CLAUDE.md`](CLAUDE.md) (conventions & guidance).

## As-Is → Transition → To-Be

- **As-Is:** a single .NET 8 monolith (`PDX.Api`) — Booking + Inventory + Payment in one process, one
  shared `PdxDbContext`, one ACID transaction, exception-based errors.
- **Transition (built):** **Booking** is extracted into its own service; **Payment stays in the
  monolith** and joins via a thin **eventing adapter**. The two talk over **Azure Service Bus**; the
  cross-module ACID transaction becomes an **orchestration saga** with eventual consistency. Booking
  keeps the shared legacy DB in Phase 1 (own `DbContext`, ACL boundary).
- **To-Be:** further bounded contexts extracted; Booking gets its own DB synced via events/CDC.

```
Client ─HTTP▶ PDX.Booking ──BookingCreated/Cancelled──▶ [Azure Service Bus] ──▶ PDX.Api (Payment adapter)
                  ▲                                                                     │
                  └──────── PaymentCaptured/Failed/RefundCompleted ◀────────────────────┘
```

## Repository layout

```
src/PDX.sln           solution: legacy monolith + extracted Booking service
src/PDX.Api/          As-Is monolith (+ additive expand columns; + Payment eventing adapter)
src/microservice/     extracted code: Core/ (PDX.Core) + Booking/ (PDX.Booking.*) + postman/
src/tests/            legacy unit + integration tests (18 passing)
docs/                 PROGRESS.md (state) + spec/ (As-Is vs To-Be) + domain/ (analysis, pain points)
docker-compose.yml    local SQL Server (Database Option 2)
```

## Spec folder (source-of-truth)

These specs ground code generation and tell the extraction story as a **before/after** map.

```
docs/spec/
├── legacy/                # As-Is — how the monolith works today (one file per module)
│   ├── architecture.md    #   structure, tech, conventions (read first)
│   ├── booking.md / inventory.md / payment.md
│   └── testing.md
└── microservice/          # To-Be — organized by topic
    ├── architecture.md    #   structure/layering/topology, observability, legacy-DB (read first)
    ├── eventing.md        #   integration events, idempotency; publish-after-commit + replay, saga
    ├── services.md        #   API contract; Booking/Payment features (F-Bx / F-Px)
    └── edge-cases.md      #   three distributed-system edge cases
```

## Build & test

```bash
dotnet build src/PDX.sln
dotnet test  src/PDX.sln      # 18 legacy tests
```

## Run the saga end-to-end (Booking ↔ Payment)

1. Provision an **Azure Service Bus (Standard)** namespace and set its connection string for **both**
   apps (env var override, no file edit):
   ```powershell
   $env:ServiceBus__ConnectionString = "Endpoint=sb://<ns>.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=..."
   ```
   Topics/subscriptions are auto-created (topic-per-producer: `pdx-topic-booking`, `pdx-topic-payment`).
2. Run the monolith first (it migrates the DB), then the Booking service:
   ```powershell
   dotnet run --project src/PDX.Api
   dotnet run --project src/microservice/Booking/PDX.Booking.Api
   ```
3. `POST /api/v1/bookings`, then `GET /api/v1/bookings/{id}` → watch `Pending → Confirmed`.
   A ready-made Postman collection + environment is in [`src/microservice/postman/`](src/microservice/postman/).

## Database

Both the monolith and the Booking service share one database named **`PdxDb`** in Phase 1.
`PDX.Api` creates/migrates it on startup (`SelfMigrated=true`). Two ways to provide the server:

- **Option 1 — SQL Server LocalDB (Windows, default).** Requires LocalDB (ships with Visual Studio /
  SQL Server Express). The default connection string in `appsettings.Development.json` already points at
  `(localdb)\MSSQLLocalDB`. Nothing else to install.
- **Option 2 — SQL Server via Docker (cross-platform).** Start the container, then point both apps at it:
  ```powershell
  docker compose up -d        # SQL Server 2022 on localhost:1433 (sa / pdx@1234)
  $env:ConnectionStrings__PdxDb = "Server=localhost,1433;Database=PdxDb;User Id=sa;Password=pdx@1234;TrustServerCertificate=True;MultipleActiveResultSets=true"
  ```
  Use this if you don't have LocalDB (e.g. macOS/Linux, or a clean machine).

## Conventions

- Legacy specs are grouped **one file per module**; To-Be specs **one file per topic**. Read each
  side's `architecture.md` first.
- Each feature carries a `Status:` marker (`⬜ Not started` → `🔄 In progress` → `✅ Done`).
- All in-repo content is in **English**.
