# Microservice To-Be — Edge Cases

Three failure scenarios the distributed design must survive, and exactly how the mechanisms in
[eventing.md](eventing.md) handle each. These are
the failures the monolith never faced because it had one ACID transaction (**M3**); they are the price
of eventual consistency, and the reason for the publish-after-commit + replay + guarded-transition
reliability model (with Outbox/Inbox documented as the Phase-2 hardening).

Drawn from the domain analysis ([../../domain/booking-domain.md](../../domain/booking-domain.md) §5).

---

## EC1 · Payment captured, but Booking can't record it

**Scenario.** Payment charges the PSP successfully (money moved), emits `PaymentCaptured`, then either
the bus redelivers the message or Booking's handler crashes **before** committing `Confirmed`.

**What goes wrong naively.** Money is taken but the booking is stuck `Pending`, or — worse — a retry
double-applies the confirmation.

**How the design handles it.**
- Delivery is **at-least-once** with **ack-after-commit**: `ServiceBusConsumer` calls
  `CompleteMessageAsync` only **after** the handler's `SaveChangesAsync` commits, so a crash before
  commit → the message is not acked → redelivery, never a lost outcome.
- The transition is **guarded and idempotent**: `MarkConfirmed` applies only while the booking is
  `Pending` and is a no-op otherwise, so a redelivery applies `Confirmed` **exactly once**. (`MessageId
  = EventId` additionally lets the Service Bus namespace drop exact duplicates natively if dedup is
  enabled.)
- Payment's own handler **guards re-charge** (`FindByBookingAsync` before charging), so even a
  redelivered `BookingCreated` records the payment once.

**Net:** the system converges to `Confirmed` with a single charge — no lost capture, no double apply.
---

## EC2 · Duplicate submit (double-click / client retry on timeout)

**Scenario.** The client times out and retries `POST /api/v1/bookings`, or the user double-clicks —
two requests for the same intended booking.

**What goes wrong naively.** Two bookings, two `BookingCreated` events, two charges.

**How the design handles it.**
- The client sends an **`Idempotency-Key`** header with the submit (F-B1). The first request creates
  the booking and stores the key; a second request with the same key — via `GetByIdempotencyKeyAsync` —
  **returns the existing booking** instead of creating a new one.
- Because only one booking is created, only one `BookingCreated` is published, so Payment charges once.

> The "same key with a *different* payload → `IDEMPOTENCY_KEY_CONFLICT` (409)" refinement is a defined
> error code but **not yet enforced** in this build (see [eventing.md](eventing.md#idempotency-strategy)).

**Net:** retries are safe and idempotent at the API edge, before any event or charge is produced.
---

## EC3 · Out-of-order or duplicate event delivery

**Scenario.** Azure Service Bus is at-least-once and not globally ordered. Booking might receive a late
`PaymentCaptured` **after** it has already moved to `Failed` (e.g. an earlier timeout drove
`PaymentFailed` first), or receive the same event twice.

**What goes wrong naively.** A stale event flips a terminal state — a `Failed` booking silently becomes
`Confirmed`, contradicting the failure/refund path already taken.

**How the design handles it.**
- **State guards are the primary defense**: each transition is valid only from its allowed source state
  (`MarkConfirmed` only from `Pending`, `MarkFailed` only from `Pending`, `MarkRefunded` only from
  `Cancelled`). A late `PaymentCaptured` arriving in `Failed`/`Cancelled` is **ignored** (no-op),
  never applied. The booking's own state machine is the single source of truth.
- **Exact duplicates** are dropped by the same guards (the second delivery finds the transition already
  done) and, as a backstop, by Service Bus native dedup on `MessageId = EventId`.
- `Version` / `CorrelationId` on the envelope let handlers trace stale or mismatched messages.

**Net:** terminal states are never corrupted by late or duplicate deliveries. (See observability in
[architecture.md](architecture.md).)

---

## Summary

| Edge case | Primary defense | Backstop |
| --- | --- | --- |
| EC1 capture not recorded | ack-after-commit (redeliver on crash) + guarded `MarkConfirmed` | Payment charge guard (`FindByBookingAsync`) |
| EC2 duplicate submit | submit `Idempotency-Key` → returns existing | single `BookingCreated` downstream |
| EC3 out-of-order / duplicate events | guarded state transitions | Service Bus native dedup by `MessageId` (`EventId`) |

> **Phase-2 note.** A durable consumer-side **Inbox(EventId)** table would make dedup explicit and
> survive process restarts; in Phase 1 the guarded transitions provide the same *effect* (idempotent
> outcome) without the extra table. See [eventing.md](eventing.md#phase-2-hardening-documented-not-built).
