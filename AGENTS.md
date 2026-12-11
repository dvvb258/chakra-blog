# AGENTS.md — ChakraCore Repository Guidelines

This file defines mandatory engineering, architecture, and code-style rules for AI coding assistants and contributors working in this repository.

## 1. Language & Documentation Rules

- **All code comments and XML documentation comments MUST be written in English.**
  - This includes `/// <summary>`, `<param>`, `<returns>`, `<exception>`, inline `//` comments, test comments, and configuration/migration comments.
  - Keep comments concise and explain *why* (invariants, ordering constraints, edge cases), not *what* obvious code does.
- User-facing conversation replies may be in the user's preferred language (e.g., Chinese), while repository source files stay strictly English-commented.

## 2. Architecture & Dependency Baseline

Follow the authoritative blueprint in `docs/chakracore.md`:

- **Three-tier Modular Monolith**:
  - `BuildingBlocks.Core`: Pure C# (`MediatR 12.5.0`, `FluentValidation`, `Yitter.IdGenerator`). **Zero** references to `Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, or `Modules.*`.
  - `BuildingBlocks.Data`: EF Core + Npgsql + Dapper abstractions, `ModuleDbContext`, `AddModuleDbContext`, interceptors, `PgDistributedLock`, and `ModuleMigrator`.
  - `BuildingBlocks.Web`: `IWebChakraModule`, `BaseApiController`, `CurrentUser`, middlewares, `GlobalExceptionHandler` (`IExceptionHandler`), permission policy handlers, JSON converters, and OpenAPI schema transformers.
  - `Modules/*`: Independent modules isolated by PostgreSQL schema (`system`, `logging`, `<biz>`, etc.). Direct cross-module implementation references are forbidden. Business modules default to 1 implementation project (`Chakra.Modules.<Biz>`) with vertical feature slices; `*.Contracts` and Outbox are opt-in (use synchronous contracts for in-process collaboration, reserve Outbox for async/external side effects).
  - **Single-DB Pragmatism & Future-Split Guardrails**: Cross-schema physical foreign keys and cross-module direct writes (`INSERT`/`UPDATE`/`DELETE`) are forbidden; cross-schema Dapper `JOIN`s are permitted in read-only query paths only.
  - **Stateless & Pluggable Discipline**: Inside modules, never read `IConfiguration.GetConnectionString` or instantiate `NpgsqlConnection` directly (always use `ModuleDbContext` or `IDbConnectionFactory`); never bypass `ICacheService` / `IStorageService`; never store business state in static in-memory caches.
  - `Chakra.ApiHost`: The sole composition root.
- **License Purity**:
  - Pin **`MediatR 12.5.0`** (Apache-2.0). Never upgrade to `MediatR >= 13.0`.
  - Pin **`FluentAssertions 7.x`** (Apache-2.0) or use **`Shouldly`** (MIT). Never upgrade to `FluentAssertions >= 8.0`.

## 3. Domain, Data & Error-Handling Contracts

- **Time & IDs**:
  - Always use `DateTimeOffset` (UTC) with .NET `TimeProvider` (`TimeProvider.GetUtcNow()`). Never call `DateTime.Now` or `DateTime.UtcNow` in domain/application/data logic.
  - Never initialize `Entity.Id` via `SnowflakeIdGenerator.NextId()` in a property initializer. Keep `Id = 0` for ORM materialization; assign IDs in factory methods or via `AuditableEntityInterceptor` (`Added && Id == 0`).
- **SaveChanges Pipeline (`Scoped` interceptors, no `AddDbContextPool`)**:
  1. `DomainEventInterceptor` (`while` loop with `maxDepth = 10`; clear before publish; never call `SaveChangesAsync()` inside an `IDomainEvent` handler).
  2. `AuditableEntityInterceptor` (fills IDs, UTC timestamps via `TimeProvider`, user IDs, `DeletedAt`/`DeletedBy` on `IsDeleted` transition, and `Version`).
  3. `OutboxSaveChangesInterceptor` (collects `IIntegrationEvent` instances into `OutboxMessage`, signals `Channel<bool>` after commit when `CurrentTransaction is null`, resets state on `SaveChangesFailedAsync`).
- **Dual-Track Errors**:
  - Expected business failures (not found, conflict, invalid state, business forbidden) return `Result` / `Result<T>` from MediatR handlers and are converted via `BaseApiController.FromResult(...)`.
  - `IExceptionHandler` handles cross-cutting/hard errors (`ValidationException` → 422, `ConcurrencyException` → 409, `DomainException` → 400, unhandled → 500).
- **PostgreSQL Rules**:
  - All Dapper queries must include explicit schema prefixes (e.g., `FROM system.users`) and `WHERE is_del = false`.
  - All unique indexes on soft-deleted tables must be partial unique indexes (`WHERE is_del = false`).
  - All `IIntegrationEvent` types persisted to Outbox must carry `[EventName("...")]` (never store CLR `AssemblyQualifiedName`).

## 4. Build & Verification Rules

- `Directory.Build.props` enforces `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, and `StyleCop.Analyzers`.
- Before finishing any code change, run `dotnet build` and `dotnet test` across the solution (`chakra_api/ChakraCore.slnx`) and verify zero warnings and all tests passing.
