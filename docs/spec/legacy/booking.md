# Legacy — Booking Module

The core module. Orchestrates the whole booking flow **in-process**, inside a **single ACID
transaction** over the shared legacy DB. This is the coupling we will later break with a saga.

> **Shared legacy DB (assumed):** one schema, one `DbContext`. Tables touched across modules:
> `Bookings`, `BookingItems`, `InventoryItems`, `Payments` — with cross-module foreign keys.

---

## F-B1 · CreateBooking

**Status:** ✅ Done

**Description:** Create a booking for a customer and confirm it atomically.

**Actor:** Customer (via UI/API) → `BookingService.Create(...)`.

**Flow (all in ONE transaction):**
1. Validate request (customer, item, dates, quantity, amount).
2. `InventoryService.Reserve(itemId, qty)` — direct in-process call (see [inventory](inventory.md#f-i2--reserveinventory)).
3. `PaymentService.Charge(customerId, amount)` — direct in-process call (see [payment](payment.md#f-p1--chargepayment)).
4. Insert `Booking` (status = `Confirmed`) + `BookingItems`.
5. `SaveChanges()` once → commit.

**Failure behavior (the legacy hallmark):** if step 2 or 3 throws, the whole transaction
**rolls back** — no booking, no reservation, no charge. Consistency is "free" because it is one
local ACID transaction.

**Data:** writes `Bookings`, `BookingItems`; indirectly `InventoryItems`, `Payments`.

**Coupling to break later:** synchronous in-process calls + a single transaction spanning
Booking + Inventory + Payment. In the microservice world this becomes Create → events → saga.

---

## F-B2 · GetBooking

**Status:** ✅ Done

**Description:** Return a booking with its items and current status.

**Flow:** read `Bookings` + `BookingItems` (joins to `Payments` for paid amount). Read-only.

**Data:** reads `Bookings`, `BookingItems`, `Payments`.

---

## F-B3 · CancelBooking

**Status:** ✅ Done

**Description:** Cancel a confirmed booking and undo its side effects atomically.

**Flow (ONE transaction):**
1. Load booking; ensure it is `Confirmed` and cancellable.
2. `InventoryService.Release(itemId, qty)` — in-process (see [inventory](inventory.md#f-i3--releaseinventory)).
3. `PaymentService.Refund(paymentId)` — in-process (see [payment](payment.md#f-p2--refundpayment)).
4. Set booking status = `Cancelled`; `SaveChanges()` → commit.

**Failure behavior:** any step throws → full rollback; booking stays `Confirmed`.

**Data:** writes `Bookings`; indirectly `InventoryItems`, `Payments`.
