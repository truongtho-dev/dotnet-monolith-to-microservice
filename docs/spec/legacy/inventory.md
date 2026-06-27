# Legacy — Inventory Module

Manages availability and reservations. Called **in-process** by the Booking module, inside
the **same transaction** as the booking — so reservations commit/roll back together with the
booking.

> Tables: `InventoryItems` (e.g. `Id`, `Name`, `TotalQuantity`, `ReservedQuantity`).

---

## F-I1 · CheckAvailability

**Status:** ✅ Done

**Description:** Check whether an item has enough free quantity for the requested dates/qty.

**Flow:** read `InventoryItems`; available = `TotalQuantity - ReservedQuantity`. Returns
true/false (read-only).

**Data:** reads `InventoryItems`.

---

## F-I2 · ReserveInventory

**Status:** ✅ Done

**Description:** Reserve (decrement available) quantity for a booking.

**Flow (runs inside the Booking transaction):**
1. Load `InventoryItem` (with row lock / `RowVersion` for concurrency).
2. If `available < qty` → throw `InsufficientInventoryException` (causes booking rollback).
3. `ReservedQuantity += qty`. No separate `SaveChanges` — the Booking transaction commits it.

**Data:** writes `InventoryItems`.

**Coupling to break later:** no isolation — relies on the caller's transaction. In the
microservice world this becomes a hold with a TTL behind a sync call / event.

---

## F-I3 · ReleaseInventory

**Status:** ✅ Done

**Description:** Give reserved quantity back (on cancel).

**Flow (inside the Cancel transaction):** load item, `ReservedQuantity -= qty` (floor at 0).

**Data:** writes `InventoryItems`.
