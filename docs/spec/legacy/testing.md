# Legacy — Testing Spec

How the `PDX.Api` monolith is tested. Two projects under `src/tests/`, framework **xUnit**:

- **PDX.Api.UnitTests** — pure domain/logic in isolation (entities + service rules); no HTTP, no DB.
- **PDX.Api.IntegrationTests** — full stack through HTTP against a real database (SQL Server LocalDB).

## Project layout

```
src/tests/
├── PDX.Api.UnitTests/
└── PDX.Api.IntegrationTests/
    ├── PdxTestFactory.cs          # WebApplicationFactory + collection fixture
    ├── IntegrationCollection.cs   # [CollectionDefinition]
    ├── appsettings.Test.json      # test connection string + flags
    └── Scenarios/<Feature>/<Feature>Test.cs
```

## Packages & conventions

- Packages: `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`. Unit adds **NSubstitute**
  (mocking) + **EF InMemory** (for services that need a context). Integration adds
  **Microsoft.AspNetCore.Mvc.Testing**. xUnit native asserts (no FluentAssertions).
- Naming: class `{Subject}Tests` (unit) / `{Feature}Test` (integration scenarios); method
  `{Method}_{Scenario}_{Outcome}`.
- Integration scenarios live under `Scenarios/<Feature>/`, namespace
  `PDX.Api.IntegrationTests.Scenarios.<Feature>`.

## Integration test design

- **Host:** `PdxTestFactory : WebApplicationFactory<Program>, IAsyncLifetime` boots the real app and
  re-points the `DbContext` at a dedicated **LocalDB** test database. Requires
  `public partial class Program { }` in `PDX.Api`.
- **Config:** the test connection string (`PdxDbTest` → `PdxDb_Test`) and `SelfMigrated=false`
  live in `appsettings.Test.json` (copied to output); the factory loads it via
  `ConfigureAppConfiguration` — no hard-coded connection string in code.
- **Sharing & isolation:** all scenario classes share one factory/DB via
  `[Collection(nameof(IntegrationCollection))]` (run sequentially — they hit the same DB). Lifecycle:
  - `InitializeAsync` (once) — drop + migrate the test DB for a clean start.
  - `ResetAsync` (before each test) — wipe transactional data back to the seeded baseline.
  - `DisposeAsync` (once) — drop the test DB so nothing lingers.

## Coverage (high level)

- **Unit:** domain invariants & service rules — inventory reserve/release, booking total & state
  transitions, payment decline rule.
- **Integration:** the booking flow end-to-end — create (happy path), get, cancel, and the failure
  paths that prove the legacy **single ACID transaction** (payment declined / insufficient inventory
  roll everything back).
