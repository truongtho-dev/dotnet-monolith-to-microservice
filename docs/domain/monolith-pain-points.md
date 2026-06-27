# Monolith Pain Points — Why Extract Booking

> **Purpose.** The motivation half of the extraction story. [booking-domain.md](booking-domain.md)
> describes the *ideal distributed Booking domain* (a long-running saga); this file documents *why
> the As-Is monolith cannot serve that domain*. Every pain point is grounded in the real legacy code
> under `src/PDX.Api/`, so each is demonstrable in the code rather than theoretical.

The monolith trades **future flexibility** for **present simplicity**. It has three defining traits
— **shared DB**, **in-process calls**, **one ACID transaction** (see
[../spec/legacy/architecture.md](../spec/legacy/architecture.md)) — and every pain point below
traces back to one of them.

## Summary

| #  | Pain point                          | Root trait           | Resolved in To-Be by                          |
| -- | ----------------------------------- | -------------------- | --------------------------------------------- |
| M1 | Synchronous, in-process coupling    | In-process calls     | Events over Azure Service Bus                 |
| M2 | Shared database, no data ownership  | Shared DB            | Per-service DB; references/snapshots in events|
| M3 | One ACID transaction across modules | One ACID transaction | Orchestration saga + compensations            |
| M4 | Cannot scale modules independently  | One deployable       | Independently deployable services             |
| M5 | Weak fault isolation                | One process          | Service boundaries + async messaging          |
| M6 | Async payment reality hidden        | Synchronous stub     | Pending→…→Confirmed state machine             |

---

## M1 · Synchronous, in-process coupling

`BookingService` depends directly on `IInventoryService` and `IPaymentService` and invokes them as
plain, sequential method calls inside `CreateAsync`
(`Modules/Booking/Service/BookingService.cs`):

```
await _inventory.ReserveAsync(...);
var unitPrice = await _inventory.GetUnitPriceAsync(...);
...
await _payment.ChargeAsync(...);
```

**Why it hurts:** the three modules are compile-time bound. They cannot be deployed, versioned, or
scaled separately, and a change to Payment's signature or behavior can break Booking. There is no
seam to swap implementations, throttle, or route around a slow dependency.

**To-Be:** Booking publishes an event and continues; Inventory/Payment react asynchronously. The
direct interface dependency becomes a message contract.

## M2 · Shared database, no data ownership

A single `PdxDbContext` holds **every** table — `Bookings`, `BookingItems`, `InventoryItems`,
`Payments` — in one schema, with cross-module foreign keys such as `Payment.BookingId -> Booking.Id`
(`Data/PdxDbContext.cs`, `Modules/*/TypeConfiguration/*`).

**Why it hurts:** no module truly owns its data. Any module can read or join another's tables, so the
schema becomes a shared, implicit contract. A schema change for one module risks breaking others, and
no module can be extracted without first untangling these cross-module foreign keys. This is the
single biggest obstacle to splitting the system.

**To-Be:** each service owns a private database; cross-service references become IDs carried in
events, not foreign keys.

## M3 · One ACID transaction spanning three modules

All writes from Booking, Inventory, and Payment are committed by a **single** `SaveChangesAsync`
call — Inventory/Payment services mutate tracked entities but never call `SaveChanges` themselves
(`Modules/Booking/Service/BookingService.cs`, `Modules/Inventory/Service/InventoryService.cs`,
`Modules/Payment/Service/PaymentService.cs`).

**Why it hurts:** consistency is "free" because one local ACID transaction covers everything — if any
step throws, the whole thing rolls back. But that single transaction holds database locks for the
entire flow (reserve + charge + insert). Under load this causes lock contention and throughput
collapse. More fundamentally, **this guarantee cannot survive extraction**: once Inventory and
Payment live in separate databases there is no distributed ACID transaction to fall back on.

**To-Be:** the cross-module transaction becomes a **saga** with explicit compensating actions
(release inventory, refund payment) and **eventual consistency** instead of immediate consistency.

## M4 · Cannot scale modules independently

The whole system is one deployable unit — one ASP.NET Core project, one process, one database.

**Why it hurts:** if Payment becomes a hotspot during peak hours, the only way to add capacity is to
replicate the entire monolith — Booking and Inventory included — wasting resources. Scaling cannot
follow demand at the module level.

**To-Be:** Booking and Payment are separate services, each scaled to its own load profile.

## M5 · Weak fault isolation

Everything runs in one process, on one request thread (synchronous calls). A bug, memory leak, or
hang in Payment takes down Booking with it.

**Why it hurts:** there is no blast-radius boundary. A failure in a non-critical path can make the
core booking flow unavailable.

**To-Be:** service boundaries contain failures; asynchronous messaging lets Booking accept requests
even while Payment is temporarily degraded.

## M6 · Asynchronous payment reality hidden behind a stub

The monolith models payment as instantaneous: `PaymentService.ChargeAsync` creates a `Payment`
already in status `Captured` and adds it to the same transaction — no real PSP, no redirect, no
webhook (`Modules/Payment/Service/PaymentService.cs`, `Modules/Payment/Entity/Payment.cs`). A booking
is therefore born `Confirmed`.

**Why it hurts:** real payment is asynchronous and external — the user is redirected to a PSP and the
result arrives later via callback. The monolith sidesteps this entirely, so it has no place for an
in-flight state. The moment payment becomes real, this gap must be filled.

**To-Be:** a booking starts `Pending`, an asynchronous payment outcome (success/failure) drives it to
`Confirmed` or `Failed`, coordinated via events over the message bus (publish-after-commit + guarded
idempotent transitions).

---

## How to read this against the To-Be

Each pain point maps almost one-to-one to a design decision on the microservice side. The extraction
is not "rewrite for its own sake" — it is the removal of these specific, demonstrable couplings. The
`docs/spec/microservice/` specs should reference these M-numbers so the *problem → solution* link is
explicit.
