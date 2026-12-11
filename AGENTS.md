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

## 5. Anti-Bloat & Readability Rules (Mandatory)

AI-generated code tends to over-encapsulate linear flows and add defensive fallbacks that obscure business intent. Follow these rules strictly so every file reads cleanly top-to-bottom:

- **Read Top-to-Bottom (No Single-Use Micro-Helpers)**:
  - Keep a MediatR handler's primary flow inline so a human can read the full use case in one pass without jumping across methods or files.
  - Do NOT extract a private method just to "organize" a linear flow (e.g., `ValidateRequest`, `BuildEntity`, `MapToDto`) or create 1-method static helper classes (e.g., `PaginationHelper`-style one-line wrappers) unless reused in 3+ places or isolating genuinely non-trivial logic (e.g., tree cycle detection).
  - Keep vertical slice granularity uniform: **1 use case per file** (`Command`/`Query` + `Validator` + `Handler`), avoiding 400+ line multi-use-case grab-bag files.
- **No Speculative Abstraction or Dead-Code Reservation (Rule of Three & YAGNI)**:
  - Inside a module, do NOT introduce `I*Service`, `I*Repository`, `I*Invalidator`, or wrapper classes with only one implementation that merely forward calls to `DbContext`, `ICacheService`, or `IDbConnectionFactory`. Call EF Core / Dapper directly inside the Handler; reserve interfaces for cross-module boundaries (`*.Contracts`) and `BuildingBlocks` abstractions.
  - Do NOT write speculative helper methods, unused controller base methods, unused JWT claims, or "just in case" utilities with zero callers.
- **Trust Upstream Contracts — Fail Fast, Never Fabricate Fallbacks**:
  - Do NOT re-validate or re-clamp inputs already enforced by `FluentValidation` (`ValidationBehavior`), C# non-nullable types, or startup `ValidateOnStart()` options (e.g., do not repeat `Math.Max`/`Math.Clamp` on `PageIndex`/`PageSize` inside a handler after `Validator` already bounded them).
  - Do NOT add defensive fallback branches for impossible states or guaranteed DI services (e.g., `?? TimeProvider.System`, duplicate connection-string fallback branches, or repeating startup composition checks inside downstream runtime classes).
  - Never write `try/catch` blocks that swallow unexpected exceptions or return fake defaults (`?? string.Empty`, `?? []`, `return false`). Let unexpected errors bubble to `GlobalExceptionHandler`, and return `Result` only for expected business failures.
  - Never fork production business logic (e.g., `if (dbContext.Database.IsRelational()) ... else ...`) just to appease EF InMemory unit tests; use real PostgreSQL integration tests for relational behavior.
- **Single Source of Truth (No Scattered Cross-Cutting Boilerplate)**:
  - Consolidate repeated cross-cutting mechanics (e.g., constructing `ApiResult` error responses from `HttpContext`, cache-key constants, privilege-escalation guards) into one clear place instead of copy-pasting across endpoints/handlers.
  - Avoid implicit cross-layer signaling via magic `HttpContext.Items` keys when explicit pipeline ordering or a single owner can handle it cleanly.
- **Flat Control Flow & Style Anchors**:
  - Prefer early returns (guard clauses) over nested `if/else`; keep nesting depth `<= 2`.
  - Match the direct, inline code density and abstraction level of [DeleteSystemConfig.cs](chakra_api/src/Modules/System/Chakra.Modules.System/Application/Configs/DeleteSystemConfig.cs) (EF Core command) and [GetAuditLogById.cs](chakra_api/src/Modules/Logging/Chakra.Modules.Logging/Application/AuditLogs/GetAuditLogById.cs) (Dapper query).
- **Mandatory Subtraction Pass Before Finishing**:
  - Before finalizing any change, review your diff strictly for subtraction: inline single-use micro-helpers/classes, remove redundant validation/fallbacks already guaranteed by `ValidationBehavior`/`GlobalExceptionHandler`/DI, and delete pass-through interfaces or unused code.
