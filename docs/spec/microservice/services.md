# Microservice To-Be — Services & API Contract

Feature specs and the **API contract** for the new `PDX.Booking` service, plus the Payment
event-handlers that stay in the monolith `PDX.Api`. Read after
[architecture.md](architecture.md) and [eventing.md](eventing.md). Covers the **API contract**
(sample endpoints).

Each feature has an id (`F-Bx` / `F-Px`) and a `Status:` marker
(`⬜ Not started` → `🔄 In progress` → `✅ Done`). No time/date info in this file.

**Error-handling pattern (reuse the team's established in-house style):** controllers derive from the
plain `ControllerBase` and map a `Result<T>` to HTTP via the **`Send()` / `Created()` extension methods**
in `PDX.Core` — no base controller. Success → 200 OK + value; failure → a typed `ProblemDetail`
whose status is the failing **`Error`'s own `StatusCode`** (the app service sets it; no per-controller
status mapping). AppServices return `Result<T>`; error codes are `static class XxxErrorCodes` constants
in Domain. Contrast with legacy (exceptions) — this is the To-Be answer to **M1/M3**.

---

## Shared response shapes

```
BookingView {
  id: guid, customerId: guid, status: string,   // Pending | Confirmed | Failed | Cancelled | Refunded
  totalAmount: decimal, currency: string,
  items: [ { inventoryItemId: guid, quantity: int, unitPrice: decimal } ]
}

ProblemDetail {                                  // failure shape (camelCase, nulls omitted)
  title, statusCode, traceId, errorCode,
  errors?: { <field>: { errorCode, errorMessage } }   // per-field, for validation failures
}
```

---

## PDX.Booking (orchestrator)

### State machine (pragmatic scope)

```
[POST] ─▶ Pending ──PaymentCaptured──▶ Confirmed ──cancel──▶ Cancelled ──RefundCompleted──▶ Refunded
              └─────PaymentFailed─────▶ Failed
```

`Pending`/`Confirmed`/`Failed`/`Cancelled`/`Refunded` only. The full state set (Held/Authorized/…)
is the documented future model, out of scope.

### HTTP endpoints

Base route `api/v1/bookings` (`BookingController : ControllerBase`, `[ApiController]`; maps via `Result.Send()`).

| Feature | Method · Route | Request | Success | Notes |
| --- | --- | --- | --- | --- |
| **F-B1 CreateBooking** | `POST /api/v1/bookings` | header `Idempotency-Key` (optional — server generates one if absent); body `{ customerId, currency, items:[{inventoryItemId, quantity, unitPrice}] }` | `200 OK` + `BookingView` (status `Pending`) | persists `Pending`, then **publishes `BookingCreated` after commit**; returns immediately (async payment). Repeat `Idempotency-Key` returns the existing booking. |
| **F-B2 GetBooking** | `GET /api/v1/bookings/{id}` | — | `200 OK` + `BookingView` | read-only |
| **F-B3 CancelBooking** | `POST /api/v1/bookings/{id}/cancel` | — | `200 OK` + `BookingView` (`Cancelled`) | only from `Confirmed`; persists `Cancelled`, then **publishes `BookingCancelled` after commit** |
| **F-B7 ReplayBooking** | `POST /api/v1/bookings/{id}/replay` | — | `200 OK` + `BookingView` | recovery backstop: re-publishes `BookingCreated` from the persisted booking (for a lost post-commit publish) |

### Event handlers (the real coordination surface)

All inbound handlers load the tracked aggregate and call a **guarded** transition (no-op if not in the
allowed source state), making them idempotent under at-least-once redelivery.

| Feature | Consumes | Action |
| --- | --- | --- |
| **F-B4 OnPaymentCaptured** | `PaymentCaptured` | `MarkConfirmed`: `Pending → Confirmed` (guarded/idempotent) |
| **F-B5 OnPaymentFailed** | `PaymentFailed` | `MarkFailed`: `Pending → Failed` (guarded; Inventory hold release is the compensation point but Inventory is abstract → **no command implemented**) |
| **F-B6 OnRefundCompleted** | `RefundCompleted` | `MarkRefunded`: `Cancelled → Refunded` (guarded/idempotent) |

### Error codes & status mapping (`BookingErrorCodes`)

| Code | HTTP (set on the `Error.StatusCode`) |
| --- | --- |
| `BOOKING_NOT_FOUND` | 404 |
| `BOOKING_EMPTY_ITEMS` | 400 (default) |
| `BOOKING_NOT_CANCELLABLE` (not `Confirmed`) | 409 |
| `IDEMPOTENCY_KEY_CONFLICT` (same key, different payload) | 409 — **defined but not yet enforced** (current `CreateAsync` returns the existing booking on a repeat key without payload comparison) |

**Statuses:** F-B1 ✅ · F-B2 ✅ · F-B3 ✅ · F-B4 ✅ · F-B5 ✅ · F-B6 ✅ · F-B7 ✅

---

## Payment (stays in the monolith `PDX.Api` + eventing adapter)

Payment is **not** extracted. The monolith's existing Payment logic stays; an added **eventing adapter**
(`PDX.Api/Modules/Payment/MessagingAdapter`, reusing the shared Service Bus transport in `PDX.Core` via
the `IPublishingSaveChanges` seam) lets it take part in the saga. Payment data remains in the **legacy
DB**. The change to legacy is a bridge, not a rewrite (M1/M3 are resolved *for Booking*; Payment
participates via events). **Status: built & verified end-to-end** on a real Azure Service Bus.

### Event handlers (primary surface, in `PDX.Api`)

| Feature | Consumes | Action | Emits |
| --- | --- | --- | --- |
| **F-P1 ChargeOnBookingCreated** | `BookingCreated` | charge via the monolith's `PaymentService` (stub); records a `Payment` row; guarded by `FindByBookingAsync` so a redelivery never double-charges | `PaymentCaptured` or `PaymentFailed` |
| **F-P2 RefundOnBookingCancelled** | `BookingCancelled` | refund the captured payment (`RefundAsync`); a missing/already-refunded payment is treated as already-compensated | `RefundCompleted` |

The PSP is a **stub** (deterministic: a charge over 10,000 declines), so the outcome is emitted
synchronously from the handler — no PSP webhook needed. **Idempotency is by guards, not an Inbox table:**
`FindByBookingAsync` prevents a second charge, refund acts only on a captured payment, and the
Booking-side transitions are guarded; `MessageId = EventId` additionally enables Service Bus native
dedup. Only deterministic business failures (decline / bad amount / payment-not-found) are caught and
turned into an event + ack; transient faults bubble so the message is redelivered.

**Statuses:** F-P1 ✅ · F-P2 ✅

---

## How a booking flows through the contract

1. `POST /api/v1/bookings` → `Pending`, publishes `BookingCreated` after commit (F-B1).
2. Payment consumes `BookingCreated`, charges PSP, emits `PaymentCaptured`/`PaymentFailed` (F-P1).
3. Booking consumes the result → `Confirmed` (F-B4) or `Failed` (F-B5, guarded).
4. Cancellation: `POST /{id}/cancel` → `Cancelled`, publishes `BookingCancelled` (F-B3) → Payment refunds
   (F-P2) → `RefundCompleted` → Booking `Refunded` (F-B6).

If a post-commit publish is lost, `POST /{id}/replay` (F-B7) re-emits `BookingCreated` to resume the saga.

The client sees `Pending` immediately and polls `GET /{id}` (or is notified) for the eventual state —
this is the visible face of **eventual consistency**.
