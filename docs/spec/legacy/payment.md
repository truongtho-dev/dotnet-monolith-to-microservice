# Legacy — Payment Module

Records payments for bookings. Called **in-process** by the Booking module inside the **same
transaction** — so a payment row and the booking commit/roll back atomically. (In the legacy
world there is no real PSP; a charge is just a row write that "succeeds" or throws.)

> Tables: `Payments` (e.g. `Id`, `BookingId`, `CustomerId`, `Amount`, `Status`).

---

## F-P1 · ChargePayment

**Status:** ✅ Done

**Description:** Charge a customer for a booking.

**Flow (runs inside the Booking transaction):**
1. Validate amount > 0 and customer.
2. Simulate authorization (e.g. decline if amount over a limit → throw `PaymentDeclinedException`,
   which rolls back the whole booking).
3. Insert `Payment` (status = `Captured`). Committed by the Booking transaction.

**Data:** writes `Payments`.

**Coupling to break later:** the charge shares the booking's transaction, so "paid but not
booked" can never happen here. After extraction this guarantee is gone — that exact gap is
what the saga + idempotency must handle (e.g. payment captured but confirmation lost).

---

## F-P2 · RefundPayment

**Status:** ✅ Done

**Description:** Refund a captured payment (on cancel).

**Flow (inside the Cancel transaction):** load `Payment`, set status = `Refunded`.

**Data:** writes `Payments`.
