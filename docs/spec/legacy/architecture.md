# Legacy Monolith — Architecture Spec

The source-of-truth for **how the legacy app is structured**. Any AI/dev session generating or
extending the legacy monolith MUST follow this, together with the per-module feature specs
([booking](booking.md), [inventory](inventory.md), [payment](payment.md)) and the root `CLAUDE.md`.

## Intent

A deliberately **monolithic** app that represents the As-Is system we will later extract Booking
from. It must authentically exhibit the coupling that makes extraction hard — while still being
clean, runnable .NET 8.

## Tech stack

- **.NET 8**, ASP.NET Core **Web API**.
- **EF Core** with **SQL Server LocalDB** — a real relational engine with full transaction
  support, so the ACID rollback behavior is demonstrable (the EF Core InMemory provider does NOT).
  Connection: `(localdb)\MSSQLLocalDB`, database `PdxDb`.
- **Startup migration** is opt-in via the `SelfMigrated` config flag: `app.ApplyMigrations()`
  (in `Extensions/MigrationExtensions.cs`) runs `Database.Migrate()` only when `SelfMigrated=true`.
  Set it `false` where the schema is managed externally (CI/CD, DBA).
- **Swagger** for trying endpoints.
- **AutoMapper** for entity → view-model mapping (profiles live in `Mapping/`, e.g.
  `BookingProfile`; registered via `AddAutoMapper`). Services map with `IMapper`, not hand-written
  projections.
- **Exception-based error handling** (throw → transaction rollback). Deliberately NO `Result<T>`,
  NO `Core` building blocks, NO DDD domain events here — those belong to the microservice side and
  the contrast is intentional (legacy = exceptions + ACID; microservice = Result + saga + events).

## Folder structure

```
src/
└── PDX.Api/                  # ONE ASP.NET Core Web API project (.NET 8) — the As-Is monolith
    ├── Controllers/          # REST controllers (namespace PDX.Api.Controllers)
    ├── Modules/<Module>/     # one folder per module, each split into:
    │     Entity/  Service/  ViewModel/  TypeConfiguration/
    ├── Common/               # domain exceptions + exception-handling middleware
    ├── Mapping/              # AutoMapper profiles (entity -> view-model)
    ├── Extensions/           # MigrationExtensions.ApplyMigrations (gated by SelfMigrated)
    ├── Data/                 # PdxDbContext — ONE DbContext holding all DbSets (shared DB)
    ├── Migrations/           # EF Core migrations
    ├── Program.cs            # DI + pipeline + Swagger
    └── appsettings.json      # LocalDB connection string
```

One project (`PDX.Api`), one deployable, one database, living directly under `src/` (not in a
`legacy/` subfolder) so the extracted microservices can join the same solution later. The modules
are **folders/namespaces**, not separate projects. A module's `ViewModel/` exists only if it has an
API surface (Payment has none — it is in-process only).

## Modules

Exactly **three**: **Booking** (core orchestrator), **Inventory**, **Payment**. No others.

## Layering & flow

```
HTTP -> BookingController -> BookingService
                               | (in-process, services injected directly)
                               +--> IInventoryService.Reserve()
                               +--> IPaymentService.Charge()
                               |
                               +--> PdxDbContext.SaveChanges()   # single transaction
```

- Controllers are thin; they call a module service.
- `BookingService` injects `IInventoryService` and `IPaymentService` and calls them as plain
  method calls (no network, no messaging).
- All writes from Booking + Inventory + Payment are committed by **one `SaveChanges()`** (one
  transaction). Inventory/Payment services do NOT call `SaveChanges` themselves.

## The three legacy traits (MUST be demonstrated in code)

1. **Shared DB** — `PdxDbContext` exposes `DbSet<Booking>`, `DbSet<BookingItem>`,
   `DbSet<InventoryItem>`, `DbSet<Payment>` in one schema, with cross-module foreign keys
   (e.g. `Payment.BookingId -> Booking.Id`).
2. **In-process calls** — Booking depends on Inventory/Payment via injected interfaces, invoked
   as direct method calls.
3. **One ACID transaction** — a single `SaveChanges()` (or one explicit transaction) spans all
   three modules; if any step throws, everything rolls back atomically.

## Data model (shared schema, assumed)

- `Bookings` (Id, CustomerId, Status, TotalAmount)
- `BookingItems` (Id, BookingId -> Bookings, InventoryItemId -> InventoryItems, Quantity)
- `InventoryItems` (Id, Name, TotalQuantity, ReservedQuantity, UnitPrice)
- `Payments` (Id, BookingId -> Bookings, CustomerId, Amount, Status)

`Booking.Status`: `Confirmed` | `Cancelled`. `Payment.Status`: `Captured` | `Refunded`.

## Conventions

- All code/comments/identifiers in **English**.
- Namespaces stay **flat per module** — `PDX.Api.Modules.<Module>` for everything under that
  module (the `Entity/Service/ViewModel` folders are organizational only, NOT namespace segments).
  This deliberately avoids the `Booking` type-vs-namespace collision. Other namespaces:
  `PDX.Api.Controllers`, `PDX.Api.Data`, `PDX.Api.Common`.
- **EF Core mapping:** one `IEntityTypeConfiguration<T>` per entity under `Module/TypeConfiguration/`.
  `PdxDbContext.OnModelCreating` only calls `ApplyConfigurationsFromAssembly(...)`; no inline entity
  config in the context.
- **Seeding:** reference data (the inventory catalog) is seeded at **runtime** by `Data/DataSeeder`
  (`db.SeedAsync()`), invoked from `ApplyMigrations` after `Migrate()` — **idempotent** (inserts only
  missing ids, safe to call repeatedly). Not baked into migrations via `HasData`.
- Each implemented feature flips its `Status:` in the module spec to `✅ Done`.
