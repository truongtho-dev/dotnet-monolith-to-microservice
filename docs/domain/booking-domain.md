# Booking Bounded Context — Domain Analysis

> **Purpose.** The *ideal* distributed Booking domain that the extraction targets — workflows,
> lifecycle, what Booking owns vs. references, events, edge cases, and consistency. It frames the
> design; the actually-built slice is a pragmatic subset (see [`docs/spec/microservice/`](../spec/microservice/)).

## 1. Scope & assumptions

- Reference product: a travel/booking marketplace selling stays, flights, cars, packages, activities.
- Booking is the **orchestrator of a purchase**: it does not own inventory, money, or pricing — it
  **coordinates** them and records the resulting commitment (the reservation).
- Suppliers/PSPs are external, slow, occasionally unavailable → the workflow is a **long-running saga**,
  not a single ACID transaction.
- Booking holds only **references + snapshots** (tokens/IDs) to external authorities, never their truth.

## 2. Lifecycle / state machine

The core is a state machine. The **commit triad** — inventory hold + payment authorized + supplier
committed — is the only point needing "atomicity", achieved by **compensation, not 2PC**.

```
Draft → Pending → Held → Authorizing → Authorized → Confirmed → Completed
                   │          │            │             │
                   └─ Failed ─┴── Failed ──┘             ├→ Cancelled → Refunding → Refunded
              (compensate: release hold / void auth)     └→ NoShow
```

| State | Meaning |
| --- | --- |
| Draft / Pending | cart assembled / submitted, saga in flight |
| Held | inventory hold acquired (TTL) |
| Authorizing / Authorized | payment auth in progress / placed (not captured) |
| Confirmed | supplier committed + confirmation number → the reservation is real |
| Failed | saga aborted (hold expired, auth declined, supplier rejected); compensations done |
| Cancelled → Refunding → Refunded | post-confirm cancellation + refund (async settlement) |
| Completed / NoShow | service consumed / traveller didn't arrive |

Key compensations on failure: **release inventory hold, void authorization, cancel supplier booking,
refund payment**. (Flights add a Ticketing sub-state; packages are a multi-leg saga with partial-failure
compensation. Both are out of the built scope.)

## 3. Ownership & integration seams

Booking owns the **commitment record**; everything else is referenced, never owned.

| Owned by Booking (aggregate root `Booking`) | Referenced from other contexts (held as snapshot/token) |
| --- | --- |
| Booking, BookingItem, status, idempotency key, saga state | **Payment** → `PaymentReference` + amount snapshot |
| `InventoryHold` (token + TTL), `SupplierConfirmation` | **Inventory/Supplier** → real availability, supplier commit |
| `RatePlanSnapshot`, `PriceSnapshot` (frozen at commit) | **Pricing** → quote engine, taxes, discounts |
| `CancellationPolicySnapshot` | **Loyalty / Notification / Identity** → accrual request, emits events, `CustomerId` |

> **Design rule:** the Booking DB stores **snapshots and references**, not live foreign truth — this is
> what makes eventual consistency safe and keeps the service decoupled.

**Sync vs async seams:** sync for UX-critical steps (price re-check, payment auth, supplier hold/commit);
async (Service Bus events) for Loyalty, Notification, legacy-DB sync, and capture/refund settlement.

## 4. Domain events

Past-tense facts; each carries `bookingId`, `eventId` (dedup), `occurredAt`, `correlationId`, `version`.

- **Emits:** `BookingCreated`, `InventoryHoldRequested`, `PaymentAuthorizationRequested`,
  `BookingConfirmed`, `BookingCancelled`, `BookingFailed`, `RefundRequested`.
- **Consumes:** `InventoryHeld`/`InventoryHoldRejected`, `PaymentAuthorized`/`PaymentDeclined`,
  `PaymentCaptured`, `SupplierBookingConfirmed`/`SupplierBookingFailed`, `RefundSettled`, `HoldExpired`.

Each consumed event drives a guarded state transition (e.g. a late `PaymentAuthorized` after `Failed`
is ignored).

## 5. Edge cases & failure modes

| Edge case | What goes wrong | Defense |
| --- | --- | --- |
| **Payment ok, confirmation fails** | money taken, no reservation | durable saga + retriable compensation (void/refund); idempotent auth/capture |
| **Duplicate submit / client retry** | two bookings, two charges | idempotency key on submit + every external call; dedup consumers |
| **Out-of-order / duplicate events** | at-least-once, unordered delivery | idempotent + order-tolerant handlers; **state guards** drop stale events |
| **Hold expiry race** | TTL expires during auth | re-validate hold at commit; if lost → fail + refund |
| **Supplier timeout, ambiguous result** | commit may or may not have happened | reconcile via supplier conf #; idempotent commit; in-doubt state |
| **Cancellation past deadline / no-show** | partial or zero refund | use the `CancellationPolicySnapshot` frozen at booking, not current policy |

## 6. Consistency & idempotency

- **Pattern:** orchestration **saga** (Booking is the orchestrator) over **Azure Service Bus**, with
  reliable messaging (the build uses **publish-after-commit + replay + guarded idempotent handlers**;
  Outbox/Inbox is the documented hardening option).
- **Exactly-once / dedup is non-negotiable** for: booking submit (idempotency key), payment
  auth/capture/refund (per-call key), inventory hold (keyed by booking+unit+dates), event consumption
  (guarded transitions / dedup by `eventId`).
- **Eventual consistency is fine** for: loyalty accrual, notifications, legacy-DB sync / read models,
  search availability cache.
- **Strong consistency is required** only within the service: the **Booking aggregate's own state
  transitions** (single source of truth, guarded) and the **commit triad** (via saga + compensation,
  not distributed transactions).

## 7. Takeaway

The Booking microservice is an **orchestrator of a long-running purchase saga**, not an owner of
inventory or money. Its core is the state machine Draft→Pending→Held→Authorized→Confirmed(→Completed)
with Failed/Cancelled/Refunded branches, where the commit triad is the only point needing "atomicity",
achieved via **compensation, not 2PC**. It integrates synchronously for UX-critical steps and
asynchronously (events) with Loyalty, Notification, the legacy DB, and settlement. **Idempotency keys +
guarded, idempotent handlers** make at-least-once messaging and client retries safe; eventual
consistency is acceptable everywhere except the booking's own state and the saga's compensations.
