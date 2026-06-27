# Microservice To-Be — Eventing & Idempotency Spec

How the services communicate and stay consistent without a shared transaction. Read after
[architecture.md](architecture.md). Covers the **integration-event definitions** and the
**idempotency strategy**. The saga here is the To-Be answer to pain point **M3**
(see [../../domain/monolith-pain-points.md](../../domain/monolith-pain-points.md)).

**Reuse vs new.** The in-process domain-event model and the integration-event transport (handler
abstraction, topic publisher, filtered subscription consumer) follow the team's established in-house
.NET patterns and are reused. The cross-service **reliability mechanism is deliberately lean** —
**publish-after-commit + a replay endpoint + guarded idempotent transitions** — chosen over a full
transactional Outbox/Inbox for this transition slice. The Outbox/Inbox upgrade is documented as the
**Phase-2 hardening** (see [§Reliability — chosen mechanism & upgrade path](#reliability--chosen-mechanism--upgrade-path)).

---

## Two layers (recap)

| | Domain event | Integration event |
| --- | --- | --- |
| Scope | inside ONE service (in-process) | across services (Service Bus) |
| Transport | `DomainEventRunner`, in-memory | `IIntegrationEventStore` → Azure Service Bus → handler |
| Transaction | dispatched **before `SaveChanges`, same tx** | published **after commit**; consumed eventually |
| Stability | internal detail, may change freely | **versioned wire contract** (`PDX.Core.Contracts`) |

A domain event never leaves the service; it is the **source** that gets translated into an
integration event, collected in the store, and published to the bus after the transaction commits.

## Layer 1 — Domain events (in-process)

Reused from the team's established domain-event model (`PDX.Core.Ddd`):

- Aggregates derive from `AggregateRoot : EntityEventsBase` and raise events with `AddEvent(...)`
  (e.g. `Booking.Create` raises `BookingCreatedEvent`; `Booking.Cancel` raises `BookingCancelledEvent`).
- `DomainEventRunner.RunDomainEventHandlers(dbContext)` scans `ChangeTracker.Entries<EntityEventsBase>()`,
  pulls the pending events, and invokes every `IDomainEventHandler<T>` **before `SaveChanges`, in the
  same transaction**. Handlers return a `Notification`; a handler that sets `HasError` aborts the save.
- The loop re-runs while handlers raise new events, capped at **5×** (beyond that throws — treated as a
  cascade runaway / code smell).

**Translation to integration events.** A domain-event handler is where a fact becomes a wire message:
it constructs the integration event and **adds it to the scoped `IIntegrationEventStore`** — still
inside the unit of work, before commit. Example: `BookingCreatedEventHandler` maps `BookingCreatedEvent`
→ `BookingCreatedIntegrationEvent` and calls `store.AddEvent(...)`. The store does **not** publish; it
only collects.

## Layer 2 — Integration events (cross-service)

### Contract & envelope

Integration events live in the **`PDX.Core.Contracts`** namespace as POCOs (`sealed record`s deriving
from the abstract `IntegrationEvent`), following the team's established integration-event style. They
implement `IIntegrationEventModel` and carry this envelope:

| Field | Purpose |
| --- | --- |
| `EventId` (Guid) | unique message id; stamped onto the Azure `MessageId` (enables Service Bus native dedup) and logged for tracing |
| `CorrelationId` (string?) | one booking's journey across services + the bus (observability) |
| `OccurredAt` (DateTimeOffset) | when the fact happened (event schema field, not a spec timestamp) |
| `Version` (int) | schema version, so consumers tolerate evolution |
| payload | `BookingId` + event-specific fields |

> **As-built note.** `EventId`, `OccurredAt`, `Version` default automatically in the `IntegrationEvent`
> base. `CorrelationId` is on the envelope but is **not yet stamped/propagated end-to-end** in this
> build (it defaults to null). Wiring a correlation id at the API edge is part of the observability
> work in [architecture.md](architecture.md#observability). There is intentionally **no
> `CausationId`** field in this scope.

### Event catalog

Five events, all on the **Booking ↔ Payment** seam (Booking is the new service; Payment is the
existing logic in the monolith `PDX.Api` reached via its eventing adapter). Inventory appears only as
an abstract participant and is out of scope. Payloads below match the records in
[`Core/PDX.Core/Contracts/Events.cs`](../../../src/microservice/Core/PDX.Core/Contracts/Events.cs):

| Event | Direction | Trigger (producer state) | Effect (consumer) | Key payload |
| --- | --- | --- | --- | --- |
| **BookingCreatedIntegrationEvent** | Booking → Payment | booking submitted → `Pending` | start charge | bookingId, customerId, amount, currency, idempotencyKey |
| **PaymentCapturedIntegrationEvent** | Payment → Booking | PSP charge succeeded | `Pending → Confirmed` | bookingId, paymentRef, amount |
| **PaymentFailedIntegrationEvent** | Payment → Booking | PSP declined / timeout | `Pending → Failed` | bookingId, reason |
| **BookingCancelledIntegrationEvent** | Booking → Payment | confirmed booking cancelled | start refund | bookingId, paymentRef?, refundAmount |
| **RefundCompletedIntegrationEvent** | Payment → Booking | PSP refund settled | `Cancelled → Refunded` | bookingId, refundRef |

(Optional abstract events `InventoryHoldRequested` / `InventoryReleased` are mentioned in diagrams for
completeness but have **no implementation** in this scope.)

### Transport mechanics

PDX uses the current **`Azure.Messaging.ServiceBus`** SDK (`ServiceBusClient` / `ServiceBusSender` /
`ServiceBusProcessor`). The transport classes are **shared in `PDX.Core/ServiceBus`** and reused by both
the Booking service and the monolith adapter (one `AddServiceBusTransport(config, assemblies)` call).
Only this transport layer touches the SDK — the domain-event runner (Layer 1) does not.

**Topology = topic-per-producer.** Each service owns one topic and publishes its events there; it
consumes the other service's topic via its own subscription. Booking owns `pdx-topic-booking`, Payment
owns `pdx-topic-payment`; config keys are `PublishTopic` / `SubscribeTopic` / `SubscriptionName` /
`SubscribedEvents`. (A single shared topic + per-consumer filters is the alternative; topic-per-producer
was chosen for clear per-service ownership.)

- **Publish** — `AzureServiceBusPublisher.PublishAsync(evt)`: serializes the event (camelCase JSON),
  builds a `ServiceBusMessage` with `MessageId = EventId`, `Subject = <event type name>`,
  `CorrelationId`, and an `eventName` application property, and sends it to the service's **`PublishTopic`**.
- **Subscribe** — each service's subscription (on its `SubscribeTopic`) gets a **SQL rule filter on the
  `eventName` property** (`eventName = 'PaymentCapturedIntegrationEvent' OR …`), built by
  `ServiceBusInitializer` from `SubscribedEvents`, so it only receives the event types it subscribes to.
- **Consume** — `ServiceBusConsumer` (a generic, DbContext-agnostic `BackgroundService`) runs the
  processor with `AutoCompleteMessages = false`. On each message it resolves `IIntegrationEventHandler`s
  by `EventName == eventName`, runs them, then commits + publishes-after-commit via the
  **`IPublishingSaveChanges`** seam (Booking's `BookingDbContext`, or the monolith's
  `PaymentEventPublishingSaveChanges`).
- **Ack last (ack-after-commit)** — only after the seam's `SaveChangesAsync` succeeds does it call
  `CompleteMessageAsync`. If a handler throws or the process crashes first, the message is **not**
  completed and Service Bus **redelivers** it. This is the at-least-once guarantee that the guarded
  transitions below make safe.

## Reliability — chosen mechanism & upgrade path

The established transport publishes **directly** to the bus. Two classic gaps follow: a **lost event**
(state committed, publish failed) and a **phantom event** (publish succeeded, state rolled back). PDX
addresses them with the **leanest mechanism that stays correct for this slice**, and documents the
heavier Outbox/Inbox as the next step.

### As built (Phase 1)

1. **Publish-after-commit.** `BookingDbContext.SaveChangesAsync` (a) runs the domain-event handlers
   in-transaction (they fill `IIntegrationEventStore`), (b) calls `base.SaveChangesAsync()` to **commit
   the state**, then (c) **publishes the collected events to the bus**. Because publish happens only
   after a successful commit, a rolled-back transaction never emits a **phantom** event.
2. **Replay for the lost-event window.** A publish failure after commit is **logged, not rethrown** —
   the state is durable, and the (rare) un-published event is recovered by re-emitting it via
   **`POST /api/v1/bookings/{id}/replay`**, which re-publishes `BookingCreatedIntegrationEvent` from
   the persisted booking.
3. **Guarded idempotent transitions** instead of an Inbox table. Each inbound transition is valid only
   from its allowed source state and early-returns otherwise:
   - `MarkConfirmed` applies only when `Pending`;
   - `MarkFailed` applies only when `Pending`;
   - `MarkRefunded` applies only when `Cancelled`.
   A redelivered or stale event therefore has **no second effect** — the handler runs, the guard makes
   it a no-op, and the message is acked. `MessageId = EventId` additionally lets the Service Bus
   namespace drop exact duplicates natively if dedup is enabled.

**Honest tradeoff.** Publish-after-commit leaves a **small window** (commit succeeded, process dies
before publish) that a transactional Outbox would close completely. We accept it here because the
window is narrow, the replay endpoint recovers it operationally, and guarded transitions keep every
consumer idempotent regardless. This keeps the transition slice simple and observable.

### Phase-2 hardening (documented, not built)

When stronger guarantees are needed, the design upgrades **without touching handlers**:

- **Outbox**: swap `InMemoryIntegrationEventStore` for a DB-backed store that writes each event into an
  `Outbox` table **inside the same `SaveChanges`**; a background relay publishes unpublished rows and
  marks them sent. This makes "state changed" and "event will be published" atomic — no lost or phantom
  events, replay endpoint becomes redundant.
- **Inbox**: add a consumer-side `Inbox(EventId)` table so dedup is explicit and durable across
  process restarts, complementing the guarded transitions rather than replacing them.

The seam is already in place: `IIntegrationEventStore` is the single extension point, and `EventId` is
already on every envelope.

## Saga orchestration & compensation

Booking is the **orchestrator**; it owns the saga state and drives its own state machine off the events
above.

```
Create booking ─tx─▶ commit Pending ─(after commit)▶ publish BookingCreated
                          │ (bus)
                          ▼
                     Payment charges PSP
              success ┌───┴───┐ failure/timeout
                      ▼       ▼
         publish PaymentCaptured   publish PaymentFailed
                      │ (bus)        │ (bus)
                      ▼              ▼
   Booking: MarkConfirmed (Pending→Confirmed)   Booking: MarkFailed (Pending→Failed)

Cancel: Confirmed →tx Cancelled ─(after commit)▶ publish BookingCancelled ─▶ Payment refunds ─▶
        publish RefundCompleted ─▶ Booking: MarkRefunded (Cancelled→Refunded)
```

**Compensation is a forward step, not a rollback.** When Booking consumes `PaymentFailed`, its handler
runs `MarkFailed` in a normal local transaction. In a fuller scope this is also where a compensating
command to the abstract **Inventory** participant (release the hold) would be emitted; **Inventory is
out of scope here, so no compensating command is implemented** — the handler simply drives the booking
to `Failed`. If the local `SaveChanges` fails, the message is not acked → redelivered → retried; the
guarded transition keeps the retry idempotent.

## Idempotency strategy

Four concerns, each with the mechanism **as built**:

| Concern | Mechanism (as built) | Source |
| --- | --- | --- |
| **Duplicate booking submit** (double-click / client retry) | `Idempotency-Key` header on `POST`; `GetByIdempotencyKeyAsync` returns the **existing booking** for a repeat key (never a second booking, never a second `BookingCreated`) | Booking.AppService |
| **Duplicate / stale event delivery** (at-least-once) | **guarded state transitions** (effect applied at most once) + **ack-after-commit**; optional Service Bus native dedup via `MessageId = EventId` | Booking (no Inbox table in Phase 1) |
| **Lost / phantom event publish** | **publish-after-commit** (no phantom) + **`POST /{id}/replay`** (recovers a lost publish) | Booking |
| **Duplicate PSP charge/refund** | idempotency-style guard (`FindByBookingAsync` before charge; refund only a captured payment) so a redelivered command does not charge/refund twice | monolith Payment adapter |

> **Defined-but-not-enforced.** The error code `IDEMPOTENCY_KEY_CONFLICT` exists in
> `BookingErrorCodes` for the "same key arrives with a *different* payload → 409" case. The current
> `CreateAsync` only does the happy-path "same key → return existing"; payload-mismatch detection is
> **not yet enforced**. Flagged so the spec matches the code.

Together these make the pipeline safe under retries: publish is post-commit (no phantom) with replay as
the recovery path, delivery is at-least-once but idempotent at the consumer (guarded transitions), the
API edge dedups submits, and external money movement is idempotent (PSP key). The transactional Outbox
+ Inbox tables are the documented Phase-2 upgrade for closing the residual publish window.
