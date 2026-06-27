# PDX — Booking Microservice Extraction

> Project guidance for Claude Code. Update incrementally as the project evolves.

## Overview

A reference project that extracts the **Booking** module from a monolith into standalone
**.NET 8 microservices**, demonstrating an incremental migration (Strangler Fig) toward an
**event-driven, eventually-consistent** architecture.

## Constraints

- Integrate with the existing **legacy database** during the transition.
- **Event-driven communication** (Azure Service Bus).
- Support **eventual consistency** (distributed-system model: saga + publish-after-commit + replay; Outbox/Inbox = documented Phase-2 hardening).

## Tech Stack

- **Backend:** .NET 8 (monolith now; microservices next)
- **Messaging:** Azure Service Bus (event-driven)
- **Frontend:** React 18 (out of scope here)
- **Database:** Per-service DB + legacy DB integration

## Rules

- **Follow the conventions.** Before generating or extending code, READ
  [docs/PROGRESS.md](docs/PROGRESS.md) (current state) and
  **[docs/best-practice/rule.md](docs/best-practice/rule.md)** (the prescriptive rules), then follow
  rule.md **strictly** — match the existing code; do not invent new shapes.
- **Keep it green.** The solution must build with 0 errors and the **18 legacy tests must keep passing**
  after any change.
- **Keep docs in sync.** When code changes, update `docs/spec/` + `docs/PROGRESS.md` to match — the
  **code is the source of truth**; fix the spec to the code unless the change was a mistake.
- **Language:** All documentation, code comments, commit messages, identifiers, and any
  in-repo written content **MUST be in English**. (Conversation with the user may be in
  Vietnamese, but anything committed to the project is English-only.)

## Project Structure

The single solution is **`src/PDX.sln`** — it holds both the legacy monolith and (later) the
microservices.

The repo is organized around `docs/spec/` (the source-of-truth that grounds code generation) and the
code it drives:

- `docs/spec/legacy/` — As-Is **monolith** specs. **Read [docs/spec/legacy/architecture.md](docs/spec/legacy/architecture.md)
  before generating or extending the legacy app** — it defines the exact structure, tech choices
  (.NET 8 Web API, EF Core + SQL Server LocalDB, exception-style), and the 3 legacy traits to demonstrate.
  Per-module feature specs: `booking.md`, `inventory.md`, `payment.md`.
- `docs/spec/microservice/` — To-Be specs (Booking + Payment), one file per topic
  (`architecture.md`, `eventing.md`, `services.md`, `edge-cases.md`); synced to the as-built code.
- `src/PDX.Api/` — the As-Is monolith code (one Web API project named **PDX.Api**, 3 module
  folders, one shared `PdxDbContext`). Lives directly under `src/` (not a `legacy/` subfolder)
  so the extracted microservices can join the same `PDX.sln` later.
- `docs/` _(committed)_ — working notes: `PROGRESS.md` (current state & next steps,
  read first), `domain/booking-domain.md` (domain analysis), `domain/monolith-pain-points.md`
  (M1–M6 pain points).
- `req/` _(local-only, gitignored)_ — original requirements/notes (not published).

**Grounding rule:** when asked to generate the legacy app, base it on `CLAUDE.md` +
`docs/spec/legacy/architecture.md` + the per-module feature specs — do not invent a different structure.

## Conventions

**Full prescriptive rules: [docs/best-practice/rule.md](docs/best-practice/rule.md)** (read before writing
code; enforced under Rules). Key decisions — detail in rule.md — reused from the team's established
in-house .NET backends:

- **Layering** per service: `*.Api` → `*.AppService` → `*.Domain` → `*.Infras` + shared **`PDX.Core`** (error handling, DDD base types, messaging abstractions, `PDX.Core.Contracts`, shared Service Bus transport).
- **Errors** = `Result<T>` + `Error(Code, Message, StatusCode)` railway → custom `ProblemDetail` via `GlobalExceptionHandler`; controllers are plain `ControllerBase` + `Result.Send()`/`Created()` (no base controller); `AppException` for deliberate business errors; codes in `XxxErrorCodes`; validation via FluentValidation + `ModelValidation`.
- **Eventing** = domain events (`*Event`; `IDomainEventHandler<T> → Result`, no `Notification`; dispatched before `SaveChanges`) → integration events (`*IntegrationEvent` in `PDX.Core.Contracts`) → **publish-after-commit, no Outbox/Inbox** → guarded idempotent consumers (ack-after-commit; recover via `/replay`). Transport shared in `PDX.Core/ServiceBus` (topic-per-producer) via the `IPublishingSaveChanges` seam.
- **`// [MS-EXTRACTION]`** tags new extraction code interleaved in the monolith (`src/PDX.Api`) only — never under `src/microservice/**`.

## Extraction scope (decided)

- Extract **Booking only** (incremental Strangler). **Payment stays in the monolith** (`PDX.Api`) and
  joins the saga via a thin eventing adapter (`Modules/Payment/MessagingAdapter`) — bridge, not rewrite.
- New code under **`src/microservice/`**: `Core/` (`PDX.Core`) + `Booking/`
  (`PDX.Booking.{Api,AppService,Domain,Infras}`), all in `src/PDX.sln`. Booking reuses the legacy DB in
  Phase 1; Payment data stays in the legacy DB.

## Specs

Feature specs in `docs/spec/` (legacy = per module: Booking/Inventory/Payment; microservice = per topic).
Each feature has an id (`F-B1`) + a `Status:` marker (`⬜ → 🔄 → ✅`); mark ✅ when its code is done.
**No time/date info in spec files.**

## Commands

- Build: `dotnet build src/PDX.sln` · Test: `dotnet test src/PDX.sln` (18 legacy tests).
- Run end-to-end + Database options: see [README.md](README.md) (front door).
