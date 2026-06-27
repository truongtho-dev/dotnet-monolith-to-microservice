# PDX — Project Progress & Context

Single entry point for understanding this repo. Read together with `CLAUDE.md` (always-loaded
project guidance) and the `docs/spec/` folder (source-of-truth specs).

## What this is

A reference project: **extract the Booking module from a monolith into a .NET 8 microservice**
(event-driven via Azure Service Bus, legacy DB integration, eventual consistency).

- **Build scope:** extract **Booking only** into a new service (incremental Strangler — one service at
  a time). **Payment stays in the monolith** (`PDX.Api`) and joins the saga via an added **eventing
  adapter** (Service Bus consumer/publisher; publish-after-commit, no Outbox/Inbox), not rebuilt.
  Booking ↔ Payment talk over Azure Service Bus. Other contexts (Inventory/Supplier, Notification,
  Loyalty) are abstract participants in diagrams.
- **Framing:** the project tells **As-Is → Transition (Strangler Fig) → To-Be**, not a greenfield
  service. The As-Is monolith is an assumption-based representative model.

## Current state

| Area | Status | Notes |
|------|--------|-------|
| As-Is legacy monolith (`src/PDX.Api`) | ✅ Done | 3 modules (Booking/Inventory/Payment), one shared `PdxDbContext`, SQL Server **LocalDB** (`PdxDb`), EF migration + idempotent runtime `DataSeeder`, AutoMapper, exception-based errors, startup migration gated by `SelfMigrated`. |
| Tests | ✅ Done | `src/tests/PDX.Api.UnitTests` + `PDX.Api.IntegrationTests` (xUnit; WebApplicationFactory + LocalDB; collection fixture). **18 passing.** |
| Legacy specs (`docs/spec/legacy/`) | ✅ Done | `architecture.md`, `booking.md`, `inventory.md`, `payment.md`, `testing.md`. |
| Domain analysis | ✅ Done | `docs/domain/booking-domain.md`; monolith pain points (M1–M6) in `docs/domain/monolith-pain-points.md`. |
| draw.io diagrams | ✅ Done | As-Is, To-Be (Booking↔Payment), order/eventing flow, Strangler-Fig migration phases (feed the PDF). |
| Microservice specs (`docs/spec/microservice/`) | ✅ Synced to code | Lean set: `architecture.md` (#1, #6, legacy-DB migration), `eventing.md` (#3, #4), `services.md` (#2 + F-Bx/F-Px), `edge-cases.md` (#5). **Re-synced to the as-built design:** publish-after-commit + `POST /{id}/replay` + guarded idempotent transitions (Outbox/Inbox reframed as documented Phase-2 hardening); envelope = EventId/CorrelationId/OccurredAt/Version (no CausationId); success = 200 OK; F-B7 replay added; F-B1–B7 ✅, F-P1/P2 ✅ (adapter built & verified); `IDEMPOTENCY_KEY_CONFLICT` noted as defined-but-not-enforced; observability split into target vs wired-today; transport-in-Core + topic-per-producer + `IPublishingSaveChanges` documented. |
| Microservice code — Booking service | ✅ Done | Built (0 errors) + verified end-to-end. `PDX.Core` (Result/Error with HTTP `StatusCode`, ProblemDetail CBM-style + AppException + IExceptionHandler, DDD: single-event-list runner + `IRepository<AggregateRoot>`/`GenericRepository` + `IIntegrationEventStore`, messaging abstractions, 5 `*IntegrationEvent` contracts, convention-DI extensions, **shared Service Bus transport in `PDX.Core/ServiceBus`**) + `PDX.Booking.{Domain,AppService,Infras,Api}`, flat namespace `PDX.Booking`. Controllers = plain `ControllerBase` + `Result.Send()`/`Created()` extensions (no base controller). Eventing = domain event (before save) → `IIntegrationEventStore` → **publish-after-commit**; **no Outbox/Inbox; no IUnitOfWork (repo-as-UoW)**; recover via `POST /{id}/replay`; guarded idempotent transitions; `IDomainEventHandler<T>` returns `Result` (Notification removed). **Reuses `dbo.Bookings`** (ExcludeFromMigrations) + additive columns via monolith migration `AddBookingExtractionColumns`. FluentValidation + AutoMapper (`BookingProfile`; AutoMapper 13.0.1 NU1903 — decision pending). API: POST/GET/cancel/replay. |
| Microservice code — monolith adapter | ✅ Done | Eventing adapter in `PDX.Api` (`Modules/Payment/MessagingAdapter`, tagged `// [MS-EXTRACTION]`): consume `BookingCreated`→`PaymentService.ChargeAsync`→emit `PaymentCaptured`/`PaymentFailed`; consume `BookingCancelled`→refund→emit `RefundCompleted`. Reuses the shared transport from `PDX.Core` via the **`IPublishingSaveChanges`** seam (`PaymentEventPublishingSaveChanges` over `PdxDbContext`). Idempotent via additive `IPaymentService.FindByBookingAsync`; catches only deterministic exceptions (decline/not-found). Transport opt-in (wired only when a real connection string is set, so the 18 legacy tests stay green). |
| End-to-end saga test | ✅ Done | **Verified on a real Azure Service Bus** (namespace `pdx-eventbus`, topic-per-producer: `pdx-topic-booking`/`pdx-topic-payment`): ran `PDX.Api` + `PDX.Booking.Api`, created a booking → `Pending → Confirmed` confirmed in the DB. |

## Repo layout

```
docs/spec/legacy/          As-Is monolith specs (read architecture.md first)
docs/spec/microservice/    To-Be specs (synced to code)
src/PDX.sln           the solution (legacy monolith + extracted Booking service)
src/PDX.Api/          the As-Is monolith (+ additive expand columns; + Payment eventing adapter
                      in Modules/Payment/MessagingAdapter, references PDX.Core)
src/microservice/     extracted code (flat namespace PDX.Booking; folders organize only):
  Core/PDX.Core         Results/ Errors/ Validation/ Application/ Contracts/ Messaging/
                        ServiceBus/(shared SB transport + AddServiceBusTransport + IPublishingSaveChanges)
                        Ddd/{Entity,Event,BaseRepository}/ Extensions/(convention-DI scans + Result.Send)
  Booking/PDX.Booking.Domain        Entities/ Events/ Repositories/ BizErrorCodes/
  Booking/PDX.Booking.AppService    Services/ Models/ Views/ Mapping/ EventHandlers/{Domain,Integration}/
  Booking/PDX.Booking.Infras        BookingDbContext (impl IPublishingSaveChanges), Repositories/ TypeConfigurations/ DI
  Booking/PDX.Booking.Api           Controllers/ Program.cs appsettings.json
  postman/              Postman collection + environment for the Booking API
src/tests/            unit + integration test projects (legacy)
req/                  original requirements/notes (local-only, gitignored)
docs/domain/          booking domain analysis + monolith pain points
docs/PROGRESS.md      this file
```

## Conventions (for the microservice phase)

Reused from the team's established in-house .NET backends (see `CLAUDE.md` → Conventions for detail):

- Layering per service: `*.Api` → `*.AppService` → `*.Domain` → `*.Infras` + shared **`Core`**
  (error handling; also holds integration-event contracts in the `PDX.Core.Contracts` namespace).
  New code lives under `src/microservice/{Core,Booking}/`.
- **Error handling:** `Result<T>` + `Error` (carries `Code`, `Message`, `StatusCode`) railway; custom
  `ProblemDetail` (`title/statusCode/traceId/errorCode/errors{}`) via an `IExceptionHandler`
  `GlobalExceptionHandler`; deliberate business errors throw `AppException`. Controllers are plain
  `ControllerBase` and map a `Result` via the `Send()`/`Created()` **extension methods** (in `PDX.Core`),
  status from `Error.StatusCode` — no base controller, no per-controller `MapErrorToStatus`.
- **DDD eventing (as built):** one domain-event list per entity; `DomainEventRunner` dispatches
  handlers **before `SaveChanges`** (same tx), returning `Result` (no `Notification` type). Handlers
  translate domain → integration events into an in-memory **`IIntegrationEventStore`**, which is
  **published to Azure Service Bus AFTER commit** (publish-after-commit). Domain events `*Event`;
  integration events `*IntegrationEvent`; handlers `<Event>Handler` in
  `AppService/EventHandlers/{Domain,Integration}/`.
- **Shared Service Bus transport (`PDX.Core/ServiceBus`):** one set of transport classes reused by the
  Booking service AND the monolith adapter — `AzureServiceBusPublisher`, generic DbContext-agnostic
  `ServiceBusConsumer`, `ServiceBusInitializer`, `ServiceBusOptions`, and `AddServiceBusTransport(config, assemblies)`.
  The consumer commits + publishes-after-commit via the **`IPublishingSaveChanges`** seam: Booking's
  `BookingDbContext` implements it directly; the monolith provides `PaymentEventPublishingSaveChanges`
  over `PdxDbContext`. **Topology = topic-per-producer** (`PublishTopic`/`SubscribeTopic`): Booking owns
  `pdx-topic-booking`, Payment owns `pdx-topic-payment`; each subscribes to the other's topic with a
  SQL filter (from `SubscribedEvents`).
- **Reliability (no Outbox/Inbox):** publish-after-commit + a `POST /{id}/replay` endpoint + guarded
  idempotent transitions (+ a charge guard `FindByBookingAsync` on the Payment side). This is the
  event-driven + eventual-consistency backbone between Booking ↔ Payment.
- **Persistence:** `IRepository<T> where T : AggregateRoot` + `GenericRepository<T>`; **repository-as-
  unit-of-work** (`SaveChangesAsync` on the repo; no `IUnitOfWork`). Booking reuses the legacy
  `dbo.Bookings`/`dbo.BookingItems` (ExcludeFromMigrations) + additive columns.
- **DI = convention scans** (no per-type wiring): `AddRepositories`, `AddAppServices` (marker
  `IAppService`), `AddDomainEventHandlers`, `AddIntegrationEventHandlers`, `AddAutoMapper`, validators.
- **DTOs:** `AppService/Views/` (`*View`) + `AppService/Models/` (`CreateBookingRequest` + validator +
  `*Model`). Entity→view via **AutoMapper** (`BookingProfile`).

Contrast with legacy (intentional): legacy = exceptions + one ACID transaction; microservice =
`Result<T>` + saga + events.

## Reference patterns

The error-handling, domain-event, and integration-event transport patterns follow established in-house
.NET backend conventions (specific source repos are internal and not named here). Reliable messaging is
done via **publish-after-commit + replay + guarded idempotent handlers** (Outbox/Inbox were considered
but dropped for simplicity).

## Next steps

1. ~~Write `docs/spec/microservice/` To-Be specs~~ ✅ done (lean set, 4 files).
2. ~~Build `PDX.Core` + `PDX.Booking.{Domain,AppService,Infras,Api}`~~ ✅ done & compiling
   (publish-after-commit + replay; reuse `dbo.Bookings` + expand columns; Azure Service Bus; FluentValidation).
3. ~~**Build the monolith eventing adapter** in `PDX.Api`~~ ✅ done (`Modules/Payment/MessagingAdapter`;
   consume `BookingCreated`→charge→`PaymentCaptured`/`PaymentFailed`; `BookingCancelled`→refund→`RefundCompleted`;
   shared transport via `IPublishingSaveChanges`).
4. ~~Run the **2-process local test** over a real Azure Service Bus~~ ✅ done — verified on namespace
   `pdx-eventbus` (topic-per-producer): created a booking → `Pending → Confirmed`, confirmed in the DB.
5. ~~**Re-sync `docs/spec/microservice/`** with the built design~~ ✅ done (publish-after-commit + replay +
   guarded transitions; Outbox/Inbox reframed as Phase-2; envelope/status/error-code notes; F-B7 replay).
6. (Optional) **Assemble a short design summary** from the diagrams + specs.

The core migration (As-Is → Booking microservice + Payment adapter → verified saga) is **built and
verified end-to-end**; what remains is documentation polish.
