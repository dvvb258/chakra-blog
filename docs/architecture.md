# ChakraCore Architecture & v1.0 Design Blueprint

> Status: **Draft for Review**  
> Target Stack: `.NET 10` · `PostgreSQL` · `Redis (Optional)` · `EF Core + Dapper` · `MediatR` · `FluentValidation`

---

## 1. Vision & Scope

**ChakraCore** is an open-source, extensible backend platform and administration foundation built on **.NET 10**.  
Instead of shipping a single-purpose application (such as a blog) coupled to core infrastructure, ChakraCore provides a clean, production-grade **system core**—covering authentication, RBAC, account lifecycle, system configuration, dictionaries, file storage, audit/exception logging, and reliable async messaging—onto which developers (or AI coding agents) can plug independent business modules with their own tables, permissions, and endpoints.

### Repository Layout (Target)

```text
ChakraCore/
├── .gitignore                   # Unified ignore rules (.NET, Node, .env, logs, IDE, agent scratch)
├── AGENTS.md                    # Cross-agent engineering rules & workflow (authored at v1.0 completion)
├── docs/
│   ├── architecture.md          # This architectural blueprint
│   └── specs/                   # Per-feature design & review records (Design -> Build -> Review -> Test)
├── chakra_api/                  # .NET 10 Modular Monolith backend
│   ├── ChakraCore.slnx
│   ├── src/
│   │   ├── ApiHost/             # Thin ASP.NET Core host (HTTP pipeline, auth, Swagger, module composition)
│   │   ├── SharedKernel/        # Pure technical primitives & module contracts (zero business constants)
│   │   └── Modules/
│   │       ├── Identity/        # Users, sessions, roles, menus, RBAC, OAuth
│   │       ├── Platform/        # System settings, KV configs, dicts, file storage, Outbox, dashboard
│   │       ├── Logging/         # Async audit logs, exception logs, retention cleanup
│   │       └── <YourModule>/    # Pluggable business extensions (e.g., Blog, Orders, CRM)
│   └── tests/
│       ├── ChakraCore.Tests.Unit/
│       └── ChakraCore.Tests.Integration/
└── chakra_admin/                # Future React 19 + Vite SPA admin client (Phase 3)
```

---

## 2. Architectural Pattern & Module Boundaries

### 2.1 Macro Architecture: Modular Monolith
- Single deployable process (`ApiHost`) hosting physically isolated module assemblies (`Identity`, `Platform`, `Logging`, plus future business modules).
- **Strict isolation rule**: Business and core modules **must not** add `ProjectReference` links to each other or query another module's database tables directly. Cross-module interaction occurs only through:
  1. Thin contracts/events placed in `SharedKernel` (or explicit integration contracts), and
  2. Asynchronous `IDomainEvent` / Outbox messages.

### 2.2 Micro Architecture (Inside Each Module): Vertical Slice + CQRS
Each module follows a lightweight structure: `Controllers/` → `Application/` → `Domain/` → `Infrastructure/`.

- **Write Path (`ICommand` / `ICommand<T>`)**:
  - Organized by vertical feature slice (`Command` + `Handler` + `Validator` + `DTO`).
  - Uses **EF Core** (`ModuleDbContext` with `UseSnakeCaseNamingConvention()`), domain entities inheriting `Entity` (`Id`, `CreatedAt`, `UpdatedAt`, `Version`, `IsDeleted`, `DeletedAt`), 64-bit `SnowflakeIdGenerator`, global soft-delete filters, and optimistic concurrency (`Version`).
- **Read Path (`IQuery<T>`)**:
  - Bypasses EF Core change tracking completely.
  - Uses **Dapper** + raw SQL via module-scoped `IDbConnectionFactory` (`IIdentityDbConnectionFactory`, `IPlatformDbConnectionFactory`, `ILoggingDbConnectionFactory`), projecting directly into DTOs and using `QueryMultipleAsync` for paged queries.
  - **SQL Soft-Delete Rule**: Because Dapper queries bypass EF Core global query filters, every query must explicitly include `is_del = false` unless querying historical/deleted records intentionally.
- **Cross-Cutting Pipelines**:
  - `ValidationBehavior`: Runs FluentValidation rules before handlers execute.
  - `AuditLogBehavior`: Automatically intercepts `ICommand` and `[AuditLog]` requests and pushes audit entries to the non-blocking `IAuditLogQueue` (`System.Threading.Channels`).
  - `TraceContextMiddleware` + `GlobalExceptionMiddleware`: Assigns `X-Trace-Id`, monitors slow requests, and converts domain/validation/unhandled exceptions into unified `ApiResult<T>` responses.

### 2.3 Hard Boundary Enforcement (Architecture Tests)
Rather than relying solely on markdown docs, `ChakraCore.Tests.Unit` will include automated reflection/architecture tests enforcing:
1. `SharedKernel` has zero references to any module (`Identity`, `Platform`, `Logging`, etc.).
2. `Modules/*` do not reference one another directly.
3. Every `Controller` action in `Modules/*` explicitly declares `[RequirePermission(...)]` or `[AllowAnonymous]`.
4. All `long` / `long?` identifiers in DTOs are covered by the global `LongToStringJsonConverter`.

---

## 3. Language, Naming & API Contract Standards (All-English)

Starting from the v1.0 baseline, **all repository artifacts are standardized in English**:
- **Code & Comments**: All namespaces, symbols, XML `<summary>` docs, inline comments, SQL comments, and seed data (`Super Administrator`, `Member`, `Dashboard`) are written in clear, idiomatic English.
- **API Responses & Localization Readiness**:
  - `ApiResult<T>` carries `Code` (HTTP/business status), `ErrorCode` (optional machine-readable key, e.g. `IDENTITY.USER_DISABLED`, `SYSTEM.CONCURRENCY_CONFLICT`), `Message` (human-readable English message, default `"Success"`), `Data`, `TraceId`, and `Timestamp`.
  - `BusinessException(string message, int code = 400, string? errorCode = null)` enables future frontends to render localized UI copy by `ErrorCode` while keeping the backend API clean and English-first.
- **Routing Conventions**:
  - Lowercase kebab-case URLs (`/api/auth/my-menus`, `/api/admin/sys-configs`).
  - Plural resource nouns (`/api/admin/users`, `/api/admin/roles`, `/api/admin/dicts`).
  - Scoped prefixes: `/api/auth/...` (authentication & self-profile), `/api/admin/...` (RBAC-protected admin APIs), `/api/system/...` & `/api/settings/...` (public system metadata/config).
- **Snowflake ID Safety**: All 64-bit `long` IDs serialize to JSON strings via `LongToStringJsonConverter` / `NullableLongToStringJsonConverter`.

---

## 4. Module Extensibility & Database Evolution Design

To make adding a new module (such as a future `Blog`, `Orders`, or `CRM` module) fast and non-invasive, ChakraCore standardizes four extension hooks:

### 4.1 `IChakraModule` Self-Registration
Each module exposes a descriptor implementing `IChakraModule`:
- `Name` (e.g. `"Identity"`, `"Platform"`, `"Logging"`)
- `Schema` (PostgreSQL schema owned by the module, e.g. `"identity"`, `"platform"`, `"logging"`)
- `ControllerAssembly` & `ApplicationAssembly`
- `ConfigureServices(IServiceCollection, IConfiguration)`

### 4.2 Code-First Permissions & Idempotent Menu Seeding
- **Permissions**: Each module registers an `IPermissionDefinitionProvider` declaring its `PermissionMetadata` (`Code`, `Name`, `Module`, `Description`). `GET /api/admin/menus/permissions-metadata` aggregates all registered modules automatically.
- **Menu Seeds**: Each module optionally registers an `IMenuSeedProvider` declaring default directories/pages/buttons using stable `PermissionCode` / `Path` keys instead of hardcoded numeric database IDs. At startup, the platform idempotently upserts missing seed items and grants them to the `Admin` role without overwriting user-customized menu names/sorts.

### 4.3 PostgreSQL Schema Isolation & Per-Module Embedded Migrations
Instead of maintaining a single monolithic `scripts/sql/init.sql` in `public`:
- **Schema Isolation**: Each module owns a dedicated PostgreSQL schema (`identity.*`, `platform.*`, `logging.*`, `<module>.*`), configured in both EF Core (`modelBuilder.HasDefaultSchema(...)`) and Dapper queries.
- **Per-Module Migrations**:
  - Each module embeds versioned SQL scripts under `Infrastructure/Migrations/*.sql` (e.g. `001_init.sql`).
  - `DatabaseMigrator` tracks applied migrations in `platform.__schema_migrations (module VARCHAR(64), version VARCHAR(50), description VARCHAR(200), applied_at TIMESTAMPTZ, PRIMARY KEY (module, version))` under a PostgreSQL advisory lock (`pg_advisory_lock`).
  - Modules run migrations in topological/registration order (`Platform` / `Identity` / `Logging` / extensions), executing each script inside an atomic transaction.

---

## 5. Core Database Schema Blueprint

All tables inherit standard audit/concurrency columns from `Entity`:  
`id BIGINT PRIMARY KEY`, `created_at TIMESTAMPTZ`, `updated_at TIMESTAMPTZ NULL`, `version INT DEFAULT 0`, `is_del BOOLEAN DEFAULT FALSE`, `deleted_at TIMESTAMPTZ NULL`.

### 5.1 `identity` Schema (`Modules/Identity`)
| Table | Purpose | Key Columns / Notes |
| :--- | :--- | :--- |
| `identity.users` | System accounts | `username`, `email`, `password_hash`, `nickname`, `avatar_url`, `role`, `is_active`, `github_id`, `last_login_at`, `token_valid_after` (optional session cutoff) |
| `identity.refresh_tokens` | Session & refresh rotation | `user_id`, `token` (SHA-256 hash), `expires_at`, `is_revoked`, `revoked_at`, `replaced_by_token`, `created_by_ip`, `user_agent` |
| `identity.roles` | RBAC roles | `code` (`Admin`, `Member`, custom), `name`, `description`, `is_system` |
| `identity.menus` | 3-level resource tree | `parent_id`, `name`, `path`, `permission_code`, `icon`, `sort`, `is_hidden`, `type` (`1=Directory, 2=Menu, 3=Button`) |
| `identity.role_menus` | Role-to-resource mapping | `role_id`, `menu_id` |

> **Cleanup note**: `RoleNames.Editor` in `SharedKernel` will be replaced by `RoleNames.Member` to align with the non-blog core model.

### 5.2 `platform` Schema (`Modules/Platform`)
| Table | Purpose | Key Columns / Notes |
| :--- | :--- | :--- |
| `platform.__schema_migrations` | Module migration history | `(module, version)`, `description`, `applied_at` |
| `platform.system_settings` | Flexible UI/branding JSONB overrides | `id = 1`, `config JSONB` (for frontend/site appearance settings) |
| `platform.sys_configs` | Structured key-value system parameters | `config_key` (unique), `config_value`, `value_type` (`string/int/bool/json`), `group_name`, `is_public`, `is_built_in`, `description` |
| `platform.sys_dicts` | Dictionary types | `code` (unique, e.g. `user_status`), `name`, `description`, `is_system` |
| `platform.sys_dict_items` | Dictionary entries | `dict_id`, `label`, `value`, `sort`, `tag_color`, `is_default`, `is_enabled` |
| `platform.sys_files` | Stored file metadata | `file_name`, `original_name`, `extension`, `content_type`, `size_bytes`, `sha256`, `storage_provider` (`Local`/`S3`), `object_key`, `url`, `uploaded_by` |
| `platform.outbox_messages` | Transactional Outbox events | `event_type`, `payload JSONB`, `occurred_at`, `processed_at`, `retry_count`, `next_retry_at`, `last_error`, `status` (`Pending/Processed/Failed`) |

### 5.3 `logging` Schema (`Modules/Logging`)
| Table | Purpose | Key Columns / Notes |
| :--- | :--- | :--- |
| `logging.audit_logs` | Command & auth audit trail | `user_id`, `username`, `module`, `action`, `method`, `path`, `parameters`, `client_ip`, `duration_ms`, `is_success`, `error_message`, `trace_id` |
| `logging.exception_logs` | Unhandled server exceptions | `exception_type`, `message`, `stack_trace`, `path`, `method`, `query_string`, `request_body`, `client_ip`, `user_id`, `username`, `trace_id` |

---

## 6. v1.0 Core Capability Plan (Implementation Roadmap)

### Phase A: Foundation Hygiene, English Standardization & Modular Migrations
1. Standardize `SharedKernel`, `ApiHost`, `Identity`, `Platform`, `Logging`, and test projects (`ChakraCore.Tests.*`) to 100% English comments, messages, seed data, and `ErrorCode` support.
2. Refactor `DatabaseMigrator` and `DbContext` configurations for PostgreSQL schema isolation (`identity`, `platform`, `logging`) + per-module embedded migrations + `IMenuSeedProvider`.
3. Clean up `RoleNames` (`Admin`, `Member`).

### Phase B: Complete `Identity` & `Platform` Core Features
1. **Identity Account Lifecycle**:
   - `POST /api/admin/users` (create user with initial password/role)
   - `PUT /api/admin/users/{id}` (edit user profile/email/role)
   - `PATCH /api/admin/users/{id}/status` (enable/disable account + immediate session invalidation)
   - `POST /api/admin/users/{id}/reset-password` (admin password reset + session invalidation)
   - `DELETE /api/admin/users/{id}` (soft delete with self-delete/last-admin guards)
   - `GET /api/admin/users/{id}/sessions` & `DELETE /api/admin/sessions/{tokenId}` (active refresh-token management & force logout)
2. **Platform Core**:
   - **KV Configs** (`/api/admin/configs`, `/api/configs/public`): cached typed parameters (e.g., password policy, registration toggle, pagination limits).
   - **Data Dictionaries** (`/api/admin/dicts`): CRUD for dictionary types and items, cached for fast lookup.
   - **File Management** (`/api/admin/files`): integrate `sys_files` persistence with `IStorageService` (`Local`/`S3`), SHA-256 tracking, pagination, and safe delete.
   - **Admin Dashboard** (`/api/admin/dashboard/summary`): system health & statistics (users, active sessions, audit/exception 7-day trend, storage & Redis runtime status).

### Phase C: Engineering Depth Upgrades
1. **Transactional Outbox (`ModuleDbContext` Refactor)**:
   - Replace in-transaction synchronous `publisher.Publish` with Outbox persistence inside `SaveChangesAsync`, paired with a `Channel<long>` wakeup signal and background `OutboxProcessor` supporting exponential-backoff retries and dead-letter inspection.
2. **Two-Level Cache + Redis Pub/Sub Invalidation**:
   - Upgrade `PermissionChecker`, `UserAccessValidator`, `sys_configs`, and `sys_dicts` from single-node `IMemoryCache` to L1 (`IMemoryCache`) + L2 (`Redis`, optional) + Redis Pub/Sub invalidation broadcasts (gracefully falling back to L1 when Redis is disabled).
3. **Architecture Boundary Tests & Observability**:
   - Add automated architecture tests in `ChakraCore.Tests.Unit`.
   - Upgrade request diagnostics toward OpenTelemetry-compatible tracing/metrics conventions.

### Phase D: Governance Lock-in & Admin UI (Next Major Milestone)
1. Author root `AGENTS.md` (and `CLAUDE.md` pointer) + `docs/specs/_template.md` locking in the **Design → Implement → Review → Test** workflow for all future contributors and AI agents.
2. Scaffold `chakra_admin/` (React 19 + Vite SPA) consuming the finalized OpenAPI contract.

---

## 7. Future Multi-Agent Iteration Workflow (To Activate After v1.0)

Once Phase A–C stabilize, every new feature or business module will follow a strict 4-step loop:
1. **Design**: Create `docs/specs/YYYY-MM-DD-<topic>.md` defining target module, schema migration SQL, permission codes, API routes, and edge cases.
2. **Implement**: Build using the module template (`IChakraModule`, vertical slice CQRS, EF write / Dapper read, module-scoped migration).
3. **Review**: Verify zero warnings (`TreatWarningsAsErrors`), `[RequirePermission]` coverage, `is_del = false` in Dapper SQL, SnowflakeId string serialization, and module isolation.
4. **Test & Record**: Pass `dotnet test` (unit + integration), record verification results in the spec file, and update `README.md` / `CHANGELOG.md`.
