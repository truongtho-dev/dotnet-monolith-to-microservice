# Microservice To-Be — Architecture Spec

The source-of-truth for **how the extracted services are structured**. Read this first, then
[eventing.md](eventing.md) (the integration contract), [services.md](services.md) (per-service
features + API), and [edge-cases.md](edge-cases.md).

This is the **To-Be** half of the before/after map; the As-Is is in [../legacy/](../legacy/) and the
problems it solves are the monolith pain points **M1–M6** in
[../../domain/monolith-pain-points.md](../../domain/monolith-pain-points.md). Domain
background: [../../domain/booking-domain.md](../../domain/booking-domain.md).

Covers the **microservice structure** and **observability**, plus the legacy-DB integration constraint.

## Intent

Extract **Booking only** from the monolith into a standalone .NET 8 service — incrementally, one
bounded context at a time (true Strangler Fig). **Payment stays in the monolith** (`PDX.Api`); it is
not rebuilt as a new service. Instead the monolith gains a thin **eventing adapter** so Payment can
take part over **Azure Service Bus**. The single ACID transaction that spanned three modules (M3)
becomes an **orchestration saga** with **eventual consistency**; in-process calls (M1) become
**events**.

**DB phasing (deliberate, real-migration order).** We do **not** split the database yet. **Phase 1
(this build): Booking keeps the SHARED legacy DB** (`PdxDb`) — it gets its own `BookingDbContext`
(logical boundary) but points at the legacy DB via an ACL, so we can run the extracted service and
observe how it behaves and stores data first. **Phase 2 (later): split** Booking into its own
per-service DB and sync the legacy DB via events/CDC. M2 (shared DB) is therefore only partially
addressed in Phase 1 — that is the point of going step by step.

> **Why not extract Payment too?** In reality you extract one service at a time. Keeping Payment in the
> monolith makes this an authentic transition slice — a new service talking to the legacy monolith over
> events — rather than two greenfield services. It also makes the "integrate with legacy DB" constraint
> central: Booking owns its DB, Payment data remains in the legacy DB, and the two stay consistent via
> events.

**Scope (pragmatic, buildable):** the saga is **Booking ↔ Payment (in monolith)** only.
Inventory/Supplier, Notification, and Loyalty are **abstract participants** in diagrams, not
implemented. The booking lifecycle is the minimal set that demonstrates async + saga + compensation:

```
Pending ──PaymentCaptured──▶ Confirmed
   │
   └──PaymentFailed / timeout──▶ Failed        (compensation: release any hold)
Confirmed ──cancel──▶ Cancelled ──refund settled──▶ Refunded
```

(The full state machine — Held/Authorized/Ticketing/NoShow/Completed — lives in the
domain analysis as the **future** model; it is intentionally out of scope here.)

## Participants & ownership

| Participant | Kind | Owns (logically) | Does NOT own |
| ----------- | ---- | ---- | ------------ |
| **PDX.Booking** | new microservice | the reservation/commitment record (Booking aggregate, items, status, idempotency keys, saga state) | money, inventory truth, pricing |
| **Payment (in `PDX.Api`)** | legacy monolith + eventing adapter | payment transactions (charge/refund, status), plus its own event consume/publish via the adapter | the booking itself |

In **Phase 1** both run on the **shared legacy DB** (`PdxDb`); ownership above is *logical* (each side
owns its tables behind its own `DbContext`). In **Phase 2** Booking moves to its own physical DB.
Either way, cross-boundary links are **IDs carried in events**, never foreign keys reached across a
boundary, and Booking stores **references + snapshots** of foreign data, never live foreign truth.

## Solution layering

All new code lives under **`src/microservice/`**, with two groups: **`Core/`** (shared) and
**`Booking/`** (the new service). Folder paths differ from assembly names — projects stay `PDX.*`.

```
src/microservice/
├─ Core/                         # project PDX.Core — shared building blocks (+ wire contracts)
└─ Booking/                      # the new Booking service, layered:
   ├─ PDX.Booking.Api            # controllers, DI, pipeline, Swagger; maps Result<T> -> HTTP
   ├─ PDX.Booking.AppService     # use-cases/orchestration; returns Result<T>; integration-event handlers
   ├─ PDX.Booking.Domain         # aggregates, entities, value objects, domain events, XxxErrorCodes
   └─ PDX.Booking.Infras        # EF Core (BookingDbContext, implements IPublishingSaveChanges), repositories, type configs
```

**`PDX.Core`** (one shared project) reuses the team's established in-house building blocks and also
holds the wire contracts:

- error handling — `Result<T>`, `Error`, `ProblemDetail`, `ProblemDetailBuilder`,
  `GlobalExceptionHandler`, `ModelValidation` filter;
- domain-event model — `IDomainEvent`, `EntityEventsBase`, `AggregateRoot`, `DomainEventRunner`;
- messaging abstractions — `IServiceBusPublisher`, `IIntegrationEventHandler`, `IIntegrationEventStore`
  (the publish-after-commit collector; see [eventing.md](eventing.md));
- **shared Service Bus transport** (`PDX.Core/ServiceBus`) — `AzureServiceBusPublisher`, a generic
  DbContext-agnostic `ServiceBusConsumer`, `ServiceBusInitializer`, `ServiceBusOptions`, the
  `IPublishingSaveChanges` consume-commit seam, and `AddServiceBusTransport(config, assemblies)`. Reused
  by both the Booking service and the monolith adapter (topic-per-producer);
- **`PDX.Core.Contracts`** namespace — the integration-event POCOs + `IIntegrationEventModel` (the
  versioned wire contract). See [eventing.md](eventing.md).

The legacy **`PDX.Api`** is **not** restructured into this layering. It only gains a thin **eventing
adapter** (`Modules/Payment/MessagingAdapter`, reusing the shared transport in `PDX.Core` via
`IPublishingSaveChanges`), so its existing Payment logic can consume `BookingCreated` and emit
`PaymentCaptured`/`PaymentFailed`/`RefundCompleted` — no rewrite of Payment. All projects live in the existing **`src/PDX.sln`** (one solution for demo/validation; in
production each service would be its own repo + pipeline).

### Error handling (contrast with legacy)

Legacy = exceptions + ACID rollback. To-Be = the **`Result<T>` + `Error`** railway: AppServices
return `Result<T>`; controllers (plain `ControllerBase`) map via the `Result.Send()`/`Created()`
extension methods, with HTTP status taken from each `Error`'s `StatusCode` — no base controller. The
shared response shape is the custom **`ProblemDetail`** (`title/statusCode/traceId/errorCode` + optional
per-field `errors` map, camelCase, nulls omitted) produced by an `IExceptionHandler`
`GlobalExceptionHandler` + `ProblemDetailBuilder`; deliberate business errors throw `AppException`.
Validation via FluentValidation + the `ModelValidation` action filter. Error codes live in Domain as
`static class XxxErrorCodes { public const string ... }`.

### Eventing model (two layers)

1. **Domain events** (in-process, within one service): `AggregateRoot.AddEvent` → `DomainEventRunner`
   dispatches `IDomainEventHandler<T>` **before `SaveChanges`, in the same transaction** (cascading
   ≤ 5×). Reuses the team's established domain-event model.
2. **Integration events** (cross-service): domain event → integration event → in-memory
   `IIntegrationEventStore` → committed state → **publish-after-commit** to **Azure Service Bus** →
   consumer applies a **guarded idempotent transition** (`SaveChanges` then ack). A lost publish is
   recovered via `POST /{id}/replay`. This is the event-driven + eventual-consistency backbone;
   transactional **Outbox/Inbox** is the documented Phase-2 hardening. Detailed in
   [eventing.md](eventing.md).

## Topology

```
        HTTP                     Azure Service Bus (topics)
Client ─────▶ PDX.Booking ──BookingCreated/Cancelled──▶ [bus] ──▶ PDX.Api (monolith)
                  │  ▲                                                 │  Payment logic (existing)
                  │  └──── PaymentCaptured/Failed/RefundCompleted ◀────┘  + eventing adapter
              own DB (Booking)                                    legacy DB (Payment + rest)
```

- Booking is the **saga orchestrator**: it emits events and reacts to Payment's results to drive its
  own state machine.
- Each end **publishes after committing** its local DB write and **consumes idempotently** (guarded
  state transitions + ack-after-commit), because Service Bus is **at-least-once**. A lost publish is
  recovered via the replay endpoint. Transactional Outbox/Inbox is the documented Phase-2 upgrade
  (see [eventing.md](eventing.md#phase-2-hardening-documented-not-built)).

## Legacy DB integration (the constraint)

The monolith keeps running during the transition (Strangler Fig). Approach, increasing maturity:

1. **Shared-DB behind an Anti-Corruption Layer (ACL)** — **Phase 1, as built**: the Booking service has
   its own `BookingDbContext` but points at the **shared legacy `PdxDb`**, reusing `dbo.Bookings` /
   `dbo.BookingItems` (mapped `ExcludeFromMigrations`; extra columns added additively via a monolith
   migration). Fast, highest coupling.
2. **Event-driven sync / CDC bridge** — Phase 2: Booking owns its **own** store; changes propagate to
   the legacy DB via events (and/or Change Data Capture) so the monolith stays eventually consistent.
   This is also where a transactional Outbox would be introduced.
3. **Strangler-fig cutover** — route booking traffic to the new service incrementally; legacy becomes
   a downstream **consumer of Booking events**.

**Decision for this design:** Phase 1 runs Booking on the shared legacy DB behind its own `DbContext`
(ACL boundary), publishing to Service Bus **after commit**. Phase 2 splits the Booking DB and adds the
CDC/event sync (and Outbox) to keep the legacy DB eventually consistent. **No distributed
transactions** across the legacy DB at any phase.

## Observability

Baseline for a distributed, async system — the thing the monolith never needed because everything was
one in-process call. This is the **target design**; what the current build already wires is called out
below.

- **Structured logging** with a **`correlationId`** stamped at the API edge and propagated through
  every domain event, integration event, and saga step, so one booking's journey is traceable across
  both services and the bus.
- **Distributed tracing** via OpenTelemetry (W3C `traceparent`), exported to an OTLP collector
  (Application Insights / Jaeger). Spans cover HTTP, DB, publish, and bus consume.
- **Metrics** (OpenTelemetry / Prometheus): booking state-transition counts, saga
  success/failure/compensation rates, publish failures / replay invocations, guard-skipped (stale)
  events, PSP latency, DLQ depth.
- **Health checks** (`/health/live`, `/health/ready`) covering DB and Service Bus connectivity.
- **Dead-letter monitoring**: alert on Service Bus DLQ growth (poison messages, failed compensations).

> **Wired in this build:** the `traceId` surfaced in every `ProblemDetail` ties API error responses
> back to logs; each **published** event is logged with its `eventName`, `eventId`, `correlationId`
> and payload, and a **publish failure** is logged as the recover-via-replay signal. The remaining
> items above (Serilog sink, OpenTelemetry tracing, Prometheus metrics, health endpoints, DLQ alerts)
> are the **target** observability stack, not yet implemented.

## Conventions

- All code/comments/identifiers in **English**.
- Per service, namespaces follow the project layering (`PDX.<Service>.Domain`, `.AppService`, etc.).
- One `IEntityTypeConfiguration<T>` per entity; `OnModelCreating` only calls
  `ApplyConfigurationsFromAssembly`.
- Each implemented feature flips its `Status:` in [services.md](services.md) to `✅ Done`.
- **NEVER store time/date information in spec files** — status markers only.
- Each To-Be design decision should name the pain point it resolves (**M1–M6**).
