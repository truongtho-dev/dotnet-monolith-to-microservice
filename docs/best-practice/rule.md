# PDX — Best Practices & Rules (for AI and contributors)

Conventions an AI assistant (or any contributor) **must follow** when generating or extending code in
this repo. They are derived from the existing code — when in doubt, copy the nearest existing example
rather than inventing a new shape. Paths point at the canonical reference for each rule.

> Golden rule: **match the surrounding code.** New code should be indistinguishable in style, naming,
> and structure from what is already here. Build must stay green and the 18 legacy tests must keep
> passing.

---

## 1. Solution layering & where code goes

- Per service: **`*.Api` → `*.AppService` → `*.Domain` → `*.Infras`**, plus the shared **`PDX.Core`**.
  Dependencies point inward (Api → AppService → Domain; Infras implements outward ports).
- New microservice code lives under **`src/microservice/`** (`Core/`, `Booking/`). The legacy monolith
  stays at **`src/PDX.Api/`**.
- **`PDX.Core`** holds building blocks only: error handling, DDD base types, messaging abstractions,
  the shared Service Bus transport (`PDX.Core/ServiceBus`), and the wire contracts
  (`PDX.Core.Contracts`). Do **not** put service-specific logic in Core.
- **DON'T** add a new project without need; reuse `PDX.Core`.

## 2. Entities & aggregates

Reference: [`Booking.cs`](../../src/microservice/Booking/PDX.Booking.Domain/Entities/Booking.cs),
base types in `PDX.Core/Ddd/Entity/`.

- An aggregate root derives from **`AggregateRoot`** (`: EntityEventsBase : EntityBase`). `Id` is a
  `Guid` with a `protected set`.
- **Encapsulate state**: properties have **`private set`**; mutate only through intention-revealing
  methods. No public setters, no anemic models.
- **Construct via a static factory** (`public static Booking Create(...)`) with a `private` ctor; a
  separate parameterless `private` ctor exists only for EF.
- **State transitions are guarded** — a method is a **no-op** if the aggregate isn't in an allowed
  source state (makes inbound event handling idempotent). Example:
  ```csharp
  public void MarkConfirmed(string paymentRef)
  {
      if (Status != BookingStatus.Pending) return; // stale/duplicate -> ignore
      Status = BookingStatus.Confirmed;
      PaymentRef = paymentRef;
  }
  ```
- Raise a domain event from inside the behavior method with **`AddEvent(...)`** when a fact other parts
  of the system care about has happened.
- **DON'T** throw for ordinary control flow inside the aggregate unless it is a true invariant violation
  the caller already prevents (e.g. `Cancel()` throws only because the app service checked `CanCancel`
  first).

## 3. Domain events (in-process)

Reference: [`BookingDomainEvents.cs`](../../src/microservice/Booking/PDX.Booking.Domain/Events/BookingDomainEvents.cs).

- Implement **`IDomainEvent`**; use a `sealed record`; **suffix `Event`** (`BookingCreatedEvent`).
- Live in the service's `Domain/Events/` folder, not in Core.
- They are internal details — free to change. They never cross the service boundary (that's what
  integration events are for).

## 4. Domain event handlers

Reference: [`BookingCreatedEventHandler.cs`](../../src/microservice/Booking/PDX.Booking.AppService/EventHandlers/Domain/BookingCreatedEventHandler.cs).

- Implement **`IDomainEventHandler<TEvent>`**; return **`Result`** (success `Result.Success()`, failure
  `Result.Failure(new Error(...))`). **There is no `Notification` type** — the same `Result` railway is
  used everywhere.
- Live in `AppService/EventHandlers/Domain/`. Name = **`<EventTypeName>Handler`**.
- The runner (`DomainEventRunner`) dispatches them **before `SaveChanges`, in the same transaction**
  (cascades capped at 5×). A handler returning `IsFailure` aborts the save; the `DbContext` rethrows it
  as an `AppException` so it surfaces as a coded `ProblemDetail`.
- A handler that produces a cross-service event **translates** the domain event into an integration
  event and **adds it to `IIntegrationEventStore`** — it does **not** publish directly.

## 5. Integration events (cross-service wire contracts)

Reference: [`Events.cs`](../../src/microservice/Core/PDX.Core/Contracts/Events.cs),
base in [`IntegrationEvent.cs`](../../src/microservice/Core/PDX.Core/Contracts/IntegrationEvent.cs).

- Live in **`PDX.Core.Contracts`** (shared, versioned). `sealed record` deriving from
  **`IntegrationEvent`**; **suffix `IntegrationEvent`** (`PaymentCapturedIntegrationEvent`).
- Payload properties are **`required`**. The base supplies the envelope: `EventId`, `CorrelationId`,
  `OccurredAt`, `Version`. **No `CausationId`.**
- The wire/event name **is the type name** (`typeof(T).Name`) — it is used by the publisher's `eventName`
  property, the consumer's handler match, and the subscription SQL filter. Renaming the type changes the
  contract; treat it as a breaking change (bump `Version`).
- **DON'T** put EF entities or domain types on the wire — only these POCOs.

## 6. Integration event handlers

Reference: [`PaymentCapturedIntegrationEventHandler.cs`](../../src/microservice/Booking/PDX.Booking.AppService/EventHandlers/Integration/PaymentCapturedIntegrationEventHandler.cs)
and the monolith adapter `PDX.Api/Modules/Payment/MessagingAdapter/`.

- Derive from **`IntegrationEventHandler<T>`** (base deserializes JSON; `EventName => typeof(T).Name`).
- Live in `AppService/EventHandlers/Integration/` (in the monolith: `Modules/<Module>/MessagingAdapter/`).
  Name = **`<EventTypeName>Handler`**.
- Load the tracked aggregate and call a **guarded transition** — the handler must be **idempotent** under
  at-least-once redelivery. Do not assume exactly-once.
- **Catch only deterministic business failures** (e.g. `PaymentDeclinedException`, `NotFoundException`,
  bad input) and turn them into an outcome event + ack. **Let transient/infrastructure exceptions bubble**
  so the message is not acked and Service Bus redelivers.
- Handlers **mutate state and/or emit events**; the consumer commits + publishes (see §7). Do not call
  `SaveChanges` or publish yourself inside the handler.

## 7. Eventing reliability — the backbone

- **Publish-after-commit**, **not** Outbox/Inbox. Domain handlers collect integration events into the
  scoped in-memory `IIntegrationEventStore`; the events are published **after** the DB commit
  ([`IntegrationEventPublishing.PublishCollectedAsync`](../../src/microservice/Core/PDX.Core/Messaging/IntegrationEventPublishing.cs)).
- **Ack-after-commit**: the consumer completes the message only after its `SaveChangesAsync` succeeds.
- **Recovery** for a lost post-commit publish = a **replay** endpoint (`POST /{id}/replay`), not a DB
  outbox. Idempotency at consumers = **guarded transitions** (+ optional Service Bus native dedup on
  `MessageId = EventId`). Outbox/Inbox are the **documented Phase-2 hardening** — don't add them now.
- The consume-side commit seam is **`IPublishingSaveChanges`** (`PDX.Core/ServiceBus`): a service's own
  `DbContext` implements it (Booking), or a thin adapter wraps the legacy `DbContext`
  (`PaymentEventPublishingSaveChanges`). The generic `ServiceBusConsumer` resolves this seam — keep it
  DbContext-agnostic.

## 8. Service Bus transport & topology

- The transport is **shared in `PDX.Core/ServiceBus`** and wired with **`AddServiceBusTransport(config, assemblies)`**.
  Reuse it for any new participant; don't re-implement publisher/consumer.
- **Topology = topic-per-producer**: each service owns a `PublishTopic` and consumes the other's via
  `SubscribeTopic` + `SubscriptionName` + `SubscribedEvents` (filter). Topics/subscriptions/rules are
  auto-created idempotently by `ServiceBusInitializer`.
- A consumer **only receives what its subscription filter allows** (server-side); the in-process
  `eventName` match only routes to the right handler. Keep `SubscribedEvents` as the explicit allow-list.

## 9. Error handling

Reference: `PDX.Core/Results/`, `PDX.Core/Errors/`.

- App services return **`Result<T>`**; failures are an **`Error(Code, Message, HttpStatusCode StatusCode = BadRequest)`**.
  The **app service** decides the status (e.g. `NotFound` → 404, `NotCancellable` → 409). Don't map status
  in controllers.
- **Error codes** are `public const string` in a Domain **`static class XxxErrorCodes`** (e.g.
  `BookingErrorCodes`). Reuse a constant; never hard-code a magic string at the call site.
- **Deliberate business errors thrown as exceptions** use **`AppException(title, statusCode, errorCode?, errors?)`**.
  Everything else is mapped by **`ProblemDetailBuilder`** (validation → 400 per-field; argument → 400;
  unknown → 500) via the **`IExceptionHandler` `GlobalExceptionHandler`**.
- The HTTP failure shape is the custom **`ProblemDetail`** (`title/statusCode/traceId/errorCode` +
  optional per-field `errors`, camelCase, nulls omitted). Don't introduce a different error body.
- **DON'T** use exceptions for ordinary control flow in app services — use the `Result` railway.

## 10. Controllers

Reference: [`BookingController.cs`](../../src/microservice/Booking/PDX.Booking.Api/Controllers/BookingController.cs),
[`ResultExtensions.cs`](../../src/microservice/Core/PDX.Core/Extensions/ResultExtensions.cs).

- Controllers derive from the **plain `ControllerBase`** with `[ApiController]`. **No base controller.**
- Map a result with the **`result.Send()`** / **`result.Created()`** extension methods (in
  `PDX.Core`, namespace `Microsoft.AspNetCore.Mvc` so no extra `using`). Success → 200/201/204; failure →
  `ProblemDetail` with status from `Error.StatusCode`.
- Controllers are **thin**: no business logic, no try/catch, no status mapping. Resolve the app service,
  call it, `return result.Send();`.

## 11. Validation

- Request validation uses **FluentValidation** (`AbstractValidator<T>`, placed next to its request model)
  + the **`ModelValidation`** action filter (registered globally). A failed validation throws
  `ValidationException` → handled into a per-field `ProblemDetail`. Don't validate by hand in the
  controller/app service.

## 12. Repositories & persistence

Reference: [`IRepository.cs`](../../src/microservice/Core/PDX.Core/Ddd/BaseRepository/IRepository.cs),
[`BookingRepository.cs`](../../src/microservice/Booking/PDX.Booking.Infras/Repositories/BookingRepository.cs).

- **`IRepository<T> where T : AggregateRoot`** + abstract **`GenericRepository<T>`**. Only **aggregate
  roots** get repositories; reach child entities through their root.
- **Repository-as-unit-of-work**: commit via `repository.SaveChangesAsync()`. **No `IUnitOfWork`.**
- A specific repo = `class XxxRepository : GenericRepository<Xxx>, IXxxRepository`; `IXxxRepository`
  adds custom queries; override `GetByIdAsync` to `Include(...)` related data.
- One **`IEntityTypeConfiguration<T>`** per entity in `Infras/TypeConfigurations/`; `OnModelCreating`
  only calls `ApplyConfigurationsFromAssembly`.

## 13. App services

Reference: [`BookingAppService.cs`](../../src/microservice/Booking/PDX.Booking.AppService/Services/BookingAppService.cs).

- Implement the marker **`IAppService`** (via `IXxxAppService : IAppService`). Hold the use-case logic;
  return `Result<T>`. Commit through the repository.
- Validate preconditions and return coded failures (`Result<T>.Failure(new Error(...))`) instead of
  throwing.

## 14. DTOs & mapping

- Output DTOs in `AppService/Views/` with **suffix `View`** (`BookingView`). Input DTOs in
  `AppService/Models/` with **suffix `Model`** (`CreateBookingRequest`, `BookingLineModel`) — **not**
  `Dto`. Keep the validator next to its request model.
- Entity → view mapping via **AutoMapper** `Profile` (`BookingProfile`). Don't hand-map in app services.

## 15. Dependency injection — convention scans

- Register by **assembly scan**, never per-type: `AddRepositories`, `AddAppServices` (marker
  `IAppService`), `AddDomainEventHandlers`, `AddIntegrationEventHandlers`, `AddAutoMapper`, validators,
  and `AddServiceBusTransport`. Adding a repo/service/handler should require **no DI edit** — just
  implement the right interface in a scanned assembly.

## 16. Naming

- Domain events `*Event`; integration events `*IntegrationEvent`; handlers `<EventTypeName>Handler`;
  app services `IXxxAppService`/`XxxAppService`; repos `IXxxRepository`/`XxxRepository`; error-code
  classes `XxxErrorCodes`; views `*View`; request models `*Model`.

## 17. Extraction annotations

- New extraction code **interleaved with legacy code inside `src/PDX.Api`** must carry a
  **`// [MS-EXTRACTION]`** tag + a one-line *why* (e.g. the Payment eventing adapter, additive expand
  columns). **DON'T** tag code under `src/microservice/**` — that whole folder is new, so the tag is
  noise there.

## 18. Idempotency

- API submits carry an **`Idempotency-Key`** header; a repeat key returns the existing resource (never a
  duplicate). Inbound event handling is idempotent via **guarded transitions**; cross-service commands
  guard against duplicates (e.g. Payment's `FindByBookingAsync` before charging).

## 19. Language, specs & status

- **All in-repo content is in English** (code, comments, commit messages, docs).
- Specs in [`docs/spec/`](../spec/) are the source of truth (legacy = one file per module; microservice =
  one file per topic). When a feature's code is finished, flip its `Status:` marker to `✅ Done`. **Never
  put time/date information in spec files** — status markers only.
- Keep specs and `docs/PROGRESS.md` in sync with the as-built code; if code and spec disagree, fix the
  spec to match the code (the code is the truth) unless the change was a mistake.
