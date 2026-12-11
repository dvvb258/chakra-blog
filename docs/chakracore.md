# ChakraCore 现代化模块化单体架构设计与演进蓝图

> 本规范为仓库唯一权威架构文档（SSOT），与根目录 `AGENTS.md` 保持完全一致：
> - 所有源码、XML 文档注释、测试注释及配置文件注释均须使用**英文**；
> - 构建必须满足 `TreatWarningsAsErrors=true`、`EnforceCodeStyleInBuild=true` 与 `StyleCop.Analyzers` 零警告；
> - 严禁升级 `MediatR (>= 13.0)` 或 `FluentAssertions (>= 8.0)`。

---

## 1. 整体定位与核心设计原则

- **定位**：**PostgreSQL-First** 的 `.NET 10` 模块化单体（Modular Monolith）开源管理后台底座，兼具平滑演进为微服务的边界能力。
- **核心策略**：
  - `BuildingBlocks`：纯技术底座，零业务语义，严禁引用任何 `Modules.*`。
  - `Core Modules`：`System`（不可移除系统内核，整合用户/RBAC/菜单/系统配置/Outbox）+ `Logging`（不可移除审计日志模块，支持可选独立 `LoggingConnection`）组成开箱即用的极简管理内核，不夹杂任何行业业务字段。
  - `Business Modules`：业务模块按统一契约插拔扩展，通过 `IPermissionDefinitionProvider`、`IMenuSeedProvider`、`IDataSeeder` 自动向内核注册，无需修改内核（`BuildingBlocks` 及核心三模块）源码。

### 七大工程铁律

1. **内核纯净**：`BuildingBlocks.Core` 对 `Microsoft.AspNetCore.*`、`Microsoft.EntityFrameworkCore.*`、`Npgsql`、`Dapper` 及任何模块实现保持**零引用**，确保领域模型与 Web/ORM 框架彻底解耦。
2. **开源协议纯净（MIT / Apache-2.0 友好）**：
   - **CQRS 中介者**：严格锁定 **`MediatR 12.5.0`**（Apache-2.0），规避 v13+ 商业许可风险。
   - **测试断言库**：锁定 **`FluentAssertions 7.x`**（Apache-2.0）或使用 **`Shouldly`**（MIT）。
   - **依赖防护**：建议在 `.github/dependabot.yml` 中配置 `ignore` 规则，屏蔽 `MediatR >= 13.0` 等商业主版本自动升级 PR。
3. **多 Schema 逻辑隔离与单库务实边界**：每个模块独占一个 PostgreSQL Schema（`system`、`logging`、`<biz>`），严禁跨 Schema 建数据库物理外键（FK）或跨模块直接写表（`INSERT`/`UPDATE`/`DELETE`）；同 Schema 内部使用 `DeleteBehavior.Restrict` 外键保证引用完整性。在同库单体部署前提下，只读列表与统计查询允许在查询层通过带 Schema 前缀的 Dapper SQL 进行跨 Schema `JOIN`（如 `LEFT JOIN system.users`）。
4. **单一事实来源（Code First）**：采用 **EF Core Code First Migrations** 管理表结构，每个模块维护独立的迁移历史表（`<schema>.__ef_migrations_history`），杜绝 C# 实体与手写 SQL 不同步。
5. **可靠异步事件（自研轻量 Outbox）**：区分进程内领域事件（`IDomainEvent`）与跨模块集成事件（`IIntegrationEvent`）；集成事件在 `SaveChangesAsync` 同事务内写入 `system.outbox_messages`，提交后通过 `Channel<bool>` 唤醒后台线程，采用**短事务租约抢占（`FOR UPDATE SKIP LOCKED`）**异步可靠投递。
6. **全链路 UTC + `TimeProvider`**：后端统一注入 .NET 原生 `TimeProvider` 获取 UTC 时间（禁止直接调用 `DateTime.Now` / `DateTime.UtcNow`），API 统一输出 ISO-8601 UTC 字符串，前端负责本地时区转换。
7. **错误码国际化契约**：所有响应与错误（目标覆盖 400/401/403/404/409/422/429/500）全链路统一返回 `ApiResult<T>`（携带机器可读 `ErrorCode` 如 `IDENTITY.USER_DISABLED` + 英文 `Message` + `TraceId`），前端按 `ErrorCode` 做多语言映射。

---

## 2. 解决方案结构与模块拓扑

采用 **`BuildingBlocks`（底座内核） + `Modules`（核心/业务模块） + `Host`（唯一组合根）** 三段式结构，配合 `.slnx` 与 `Directory.Packages.props` 集中管理依赖。

```text
chakra-blog/
├── AGENTS.md                                      # 仓库级工程/注释/合规红线
├── docker-compose.yml                             # 一键本地环境（默认 PostgreSQL 17；--profile full 可选 Redis / Seq）
├── docs/
│   └── chakracore.md                              # 本文档（唯一权威架构蓝图 & 演进清单）
└── chakra_api/
    ├── ChakraCore.slnx
    ├── Directory.Build.props                      # 统一开启 TreatWarningsAsErrors、EnforceCodeStyleInBuild、StyleCop
    ├── Directory.Packages.props                   # 集中 NuGet 版本管理（锁定 MediatR 12.5.0 / FluentAssertions 7.2.0）
    ├── Dockerfile
    ├── src/
    │   ├── BuildingBlocks/                        # 【底座内核】零业务语义，严禁引用任何 Module
    │   │   ├── Chakra.BuildingBlocks.Core/        # 纯 C#（仅 MediatR 12.5.0 / FluentValidation / Yitter.IdGenerator）：
    │   │   │                                      #   Abstractions: IChakraModule, ICurrentUser, IRequestContext, ICacheService,
    │   │   │                                      #                 IStorageService, IAuditLogQueue, IDistributedLock, IDataSeeder,
    │   │   │                                      #                 IPermissionChecker, IUserAccessValidator,
    │   │   │                                      #                 IPermissionDefinitionProvider, IMenuSeedProvider
    │   │   │                                      #   Domain: Entity, AuditableEntity, IAggregateRoot, IDomainEvent, SnowflakeIdGenerator
    │   │   │                                      #   Events: IIntegrationEvent, EventNameAttribute
    │   │   │                                      #   Application: ICommand/IQuery, Result<T>, ApiResult<T>, PagedResult<T>,
    │   │   │                                      #                ValidationBehavior, AuditLogBehavior, [AuditLog], [SkipAuditLog]
    │   │   │                                      #   Common & Exceptions: UrlSafety, ConfigurationSecrets, Domain/Concurrency/ValidationException
    │   │   ├── Chakra.BuildingBlocks.Data/        # 数据底座：
    │   │   │                                      #   ModuleDbContext, AddModuleDbContext / AddPostgresModuleDbContext
    │   │   │                                      #   Interceptors: DomainEvent / AuditableEntity / OutboxSaveChanges
    │   │   │                                      #   Outbox: OutboxMessage, OutboxStatus, IntegrationEventRegistry, OutboxWakeupChannel
    │   │   │                                      #   Migrations: ModuleMigrator, ModuleDbContextRegistration
    │   │   │                                      #   Dapper & PG Provider: IDbConnectionFactory, Providers/PostgreSql/{NpgsqlConnectionFactory, PgDistributedLock}
    │   │   ├── Chakra.BuildingBlocks.Infrastructure/  # 默认基础设施实现：
    │   │   │                                      #   Caching: MemoryCacheService / L1+L2 RedisCacheService（支持空值缓存、Pub/Sub失效背板与原子 TrySetAsync）
    │   │   │                                      #   Storage: LocalFileStorageService
    │   │   └── Chakra.BuildingBlocks.Web/         # Web 适配层：
    │   │                                          #   IWebChakraModule, BaseApiController, CurrentUser, HttpRequestContext
    │   │                                          #   Authorization: RequirePermissionAttribute, PermissionPolicyProvider/Handler
    │   │                                          #   Filters & Middleware: IdempotentAttribute/Filter, GlobalExceptionHandler,
    │   │                                          #                         UseChakraStatusCodePages, TraceContextMiddleware, SecurityHeadersMiddleware, ForwardedHeadersSetup
    │   │                                          #   OpenAPI: BearerSecurityDocumentTransformer（53位短雪花原生数字无需 LongToString 转换）
    │   │
    │   ├── Modules/                               # 【核心与业务模块】单模块 1 实现项目 + 按需 1 .Contracts 项目
    │   │   ├── System/                            # [Order = 10, Schema = system, IsCore = true] 不可移除系统内核
    │   │   │   ├── Chakra.Modules.System.Contracts/ # IConfigReader, IUserLookupService, SystemConfigDto, UserSummaryDto, IntegrationEvents
    │   │   │   └── Chakra.Modules.System/           # OwnsOutboxTable=true, OutboxProcessor, system_configs, JWT/RefreshToken, RBAC 用户/角色/菜单/权限
    │   │   ├── Logging/                           # [Order = 20, Schema = logging, IsCore = true] 审计日志模块（无 .Contracts，可选独立 LoggingConnection）
    │   │   │   └── Chakra.Modules.Logging/            # ChannelAuditLogQueue, AuditLogWriter/Cleanup HostedService, 审计查询
    │   │   └── <Business>/                        # [Order >= 100, Schema = <business>] 可插拔业务模块（默认单实现项目）
    │   │       └── Chakra.Modules.<Business>/
    │   │
    │   └── Host/
    │       └── Chakra.ApiHost/                    # 【唯一组合根】模块装配、Options Fail-Fast、中间件编排、OpenAPI/Scalar、健康检查
    │
    └── tests/
        ├── Chakra.Tests.Architecture/             # NetArchTest 架构红线守卫（CI 必跑）
        ├── Chakra.Tests.Unit/                     # 底座核心、管道、安全工具与 Identity 单测（EF InMemory）
        └── Chakra.Tests.Integration/              # WebApplicationFactory + Testcontainers(PostgreSQL) 真实库端到端集成测试
```

---

## 3. 引用关系铁律与自动化架构守卫

```text
                        ┌──────────────────────┐
                        │    Chakra.ApiHost    │  (唯一允许引用所有 Module 实现的项目)
                        └──────────┬───────────┘
                                   │
          ┌────────────────────────┴────────────────────────┐
          ▼                                                 ▼
┌───────────────────┐                             ┌───────────────────┐
│  Modules.System   │                             │  Modules.Logging  │
└─────────┬─────────┘                             └─────────┬─────────┘
          │                                                 │
          │  【严禁模块实现层直接互引】跨模块协作通道：        │
          │  1. 异步联动：通过 Outbox 发布/订阅 *.Contracts 集成事件 (IIntegrationEvent)
          │  2. 同步调用：引用对方薄契约 *.Contracts（接口/DTO/事件/枚举）
          ▼                                                 ▼
┌───────────────────────────────────────────────────────────────────────────┐
│                           Chakra.BuildingBlocks                           │
│   Web ──► Core ◄── Data   |   Infrastructure ──► Core（彼此零横向互引）    │
└───────────────────────────────────────────────────────────────────────────┘
```

### 自动化架构守卫（`Chakra.Tests.Architecture/ArchitectureGuardTests.cs`）

已落地的守卫规则：
1. `BuildingBlocks.Core` 对 `Microsoft.AspNetCore`、`Microsoft.EntityFrameworkCore`、`Npgsql`、`Dapper`、`StackExchange.Redis`、`Data`、`Infrastructure`、`Web`、`Modules.*` **零引用**。
2. `BuildingBlocks.Data`、`BuildingBlocks.Infrastructure`、`BuildingBlocks.Web` 彼此间严格单向只依赖 `Core`，**互不引用**，且不引用 `Modules.*`。
3. `Controllers`（Web/Host/Modules）禁止直接引用 `EF Core`、`Dapper`、`Npgsql` 或 `BuildingBlocks.Data`，必须通过 `MediatR` 派发。
4. 所有非抽象 `DbContext` 必须继承自 `ModuleDbContext`。
5. 模块内 `.Domain` 命名空间必须保持纯 C#（禁止 `EF Core`、`Dapper`、`Npgsql`、`AspNetCore`、`Data`、`Web`、`Infrastructure`）。
6. 模块内 `.Application` 禁止引用 `Microsoft.AspNetCore`、`Npgsql` 及本模块 `.Controllers`；`.Controllers` 禁止引用 `Npgsql` 与 `Dapper`。
7. `Modules.*` 实现程序集之间 **零直接引用**（仅允许引用对方 `*.Contracts`）。
8. `*.Contracts` 禁止引用 ORM/Web/Data/Infrastructure，且禁止声明 `Entity`、`DbContext` 或 `IChakraModule`。
9. 所有 `IIntegrationEvent` 实现类必须标注 `[EventName("...")]`。
10. **接口防裸奔**：所有 Controller Action 或所在 Controller 必须显式标注 `[RequirePermission(...)]`、`[Authorize]` 或 `[AllowAnonymous]`。

> 注：关于“强化 `*.Contracts` 纯洁性、要求集成事件必须位于 `*.Contracts`、以及校验所有模块均被 `ApiHost` 挂载”等增强守卫，见第 10 节待修改清单。

---

## 4. 核心契约设计

### 4.1 模块注册契约（`IChakraModule` 与 `IWebChakraModule` 拆分）

为守住 `BuildingBlocks.Core` 对 `Microsoft.AspNetCore.*` 零引用的铁律，模块契约按宿主无关 / Web 适配拆分为两层：

```csharp
// 1. 位于 Chakra.BuildingBlocks.Core（宿主无关，可用于 Worker、CLI 或无 Web 测试）
public interface IChakraModule
{
    string Name { get; }
    string Schema { get; }
    int Order => 100;                                                  // System=10, Logging=20, Business>=100
    bool IsCore => false;                                              // Core modules (System, Logging) cannot be disabled at runtime
    IEnumerable<Assembly> ApplicationAssemblies => [GetType().Assembly]; // MediatR / FluentValidation 扫描
    IEnumerable<Assembly> ContractAssemblies => [];                    // *.Contracts 集成事件契约扫描

    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}

// 2. 位于 Chakra.BuildingBlocks.Web（供包含 HTTP 端点的模块实现）
public interface IWebChakraModule : IChakraModule
{
    Assembly? ControllerAssembly => GetType().Assembly;                // MVC ApplicationPart 扫描

    void ConfigureApp(IApplicationBuilder app) { }                     // 可选：模块专属中间件
    void MapEndpoints(IEndpointRouteBuilder endpoints) { }             // 可选：Minimal API 端点挂载
}
```

`Chakra.ApiHost` 启动装配时，通过 `ModuleCatalog` 自动扫描运行目录中的 `Chakra.Modules.*.dll`（跳过 `.Contracts.dll`），结合 `Modules` 配置过滤可选业务模块（`IsCore = true` 的 `System` 与 `Logging` 内核模块始终启用），按 `Order` 顺序对所有模块执行 `ConfigureServices`，挂载 `ControllerAssembly`，收集 `ApplicationAssemblies` 注册 MediatR / FluentValidation，合并 `ContractAssemblies + ApplicationAssemblies` 扫描注册 `IntegrationEventRegistry`，注册 `IModuleCatalog`，并在 HTTP 管道中执行 `ConfigureApp` 与 `MapEndpoints`。
- **编译期裁剪与运行期开关**：`Chakra.ApiHost.csproj` 预置 `<EnabledModules>` MSBuild 属性，支持按客户购买范围 `dotnet publish -p:EnabledModules=...` 剔除未购模块 DLL；运行时支持通过 `Modules:Enabled` / `Modules:RestrictBusinessModules` 控制启停，且 `/api/auth/me` 自动过滤未挂载模块的菜单并下发 `ActiveModules`。

### 4.2 领域基类分层（`Entity` vs `AuditableEntity`）

为避免日志表、Outbox 表、中间表背负多余审计字段，领域基类拆为两层。**严禁在属性初始化器中直接调用 `SnowflakeIdGenerator.NextId()`**，保持默认 `Id = 0` 供 ORM 物化；新建实体由工厂方法赋值，或由 `AuditableEntityInterceptor` 在 `Added && Id == 0` 时兜底补齐。

- **`Entity`**：含 `Id`（`long`）、`_domainEvents`（`IDomainEvent`）与 `_integrationEvents`（`IIntegrationEvent`）缓冲集合及清理方法。
- **`AuditableEntity : Entity`**：补充 `CreatedAt`、`CreatedBy`、`UpdatedAt`、`UpdatedBy`、`IsDeleted`（列名 `is_del`）、`DeletedAt`、`DeletedBy`、`Version`（乐观并发令牌），以及 `SoftDelete()` / `Restore()` 方法。

### 4.3 `Result<T>` 与 `IExceptionHandler` 双轨边界铁律

明确划清**预期业务失败**与**异常兜底**的红线：

- **轨道一：`Result` / `Result<T>`（所有预期内业务失败）**
  - 适用场景：记录不存在、状态不允许、业务唯一性冲突、业务级无权、无效凭证等。
  - Application Handler 返回 `Result` / `Result<T>`，Controller 通过 `BaseApiController.FromResult(...)` 映射为 HTTP 400 / 401 / 403 / 404 / 409 / 422 + `ApiResult<T>`。
- **轨道二：`IExceptionHandler`（仅兜底横切与非预期硬错误）**
  - `ValidationException` → HTTP 422（由 `ValidationBehavior` 统一抛出，携带字段错误字典）
  - `ConcurrencyException` → HTTP 409（由 `ModuleDbContext` 捕获 `DbUpdateConcurrencyException` 转换）
  - `DomainException` → HTTP 400（聚合根不变量被非法绕过等硬错误，透传 `ErrorCode`）
  - 其他未处理异常 → HTTP 500（生产环境隐藏异常细节，异步入队 `logging.audit_logs`）。

---

## 5. 单个模块内部代码放置规范（四目录 + 务实垂直切片）

每个模块保持 **1 个实现项目 + 按需 1 个 `.Contracts` 项目**（纯消费型模块如 `Logging` 可省略 `.Contracts`）。实现项目内部采用**务实垂直切片**组织代码（按职责归入四目录，不拆多余 `Repositories/`、`IUnitOfWork`、`Service` 接口或 AutoMapper；允许 `Application` Handler 直接使用本模块 `ModuleDbContext` 或 `IDbConnectionFactory + Dapper`）：

```text
Chakra.Modules.<Name>/
├── Controllers/                     # 继承 BaseApiController，仅路由、权限标记、ISender.Send + FromResult(...)
│                                    # HTTP 请求体 DTO（如 *Body / *Request）应置于此处
├── Application/                     # CQRS 单文件切片（按业务子域分文件夹，禁止依赖 AspNetCore / Controllers / Npgsql）
│   └── <SubDomain>/
│       └── <UseCase>.cs             # 1 用例 1 文件：Command/Query + Validator + Handler（写用 DbContext；复杂读用 IDbConnectionFactory + Dapper）
├── Domain/                          # 聚合根、实体、值对象、领域事件、本模块权限常量（纯 C#）
│   ├── Entities/
│   ├── Events/
│   └── Constants/
├── Infrastructure/
│   ├── Persistence/
│   │   ├── <Name>DbContext.cs       # 继承 ModuleDbContext，固定 Schema
│   │   ├── Configurations/          # IEntityTypeConfiguration<T>（含 WHERE is_del = false 局部唯一索引）
│   │   └── Migrations/              # EF Core Code First 迁移文件
│   ├── BackgroundJobs/              # 模块专属 BackgroundService
│   ├── Seeding/                     # IPermissionDefinitionProvider / IMenuSeedProvider / IDataSeeder
│   └── Services/                    # *.Contracts 接口实现（如 ConfigReaderService）
└── <Name>Module.cs                  # 实现 IWebChakraModule
```

### 强约束细则（写代码时逐条核对）

1. **ID 与时间**：实体无参构造保持 `Id = 0`，工厂方法或 `AuditableEntityInterceptor` 生成雪花 ID；时间统一注入 `TimeProvider` 使用 `DateTimeOffset`（UTC）。
2. **Dapper 与局部唯一索引规范**：
   - 简单单表操作直接在 Handler 中使用 `<Name>DbContext`（只读加 `.AsNoTracking()`）；复杂多表统计/分页直接在 Handler 中注入 `IDbConnectionFactory` 写 Dapper SQL，**必须带显式 Schema 前缀**（如 `FROM logging.audit_logs`）且过滤 `WHERE is_del = false`（若表有软删）。
   - 所有软删除表的业务唯一约束**必须**配置 PostgreSQL 局部唯一索引（`.HasFilter("is_del = false")`），避免软删后无法复用同名键。
3. **集成事件**：所有实现 `IIntegrationEvent` 的类型应放在 `*.Contracts` 中，必须标注 `[EventName("<module>.<event_name>.v1")]`，并由模块的 `ContractAssemblies` 暴露给宿主扫描注册。
4. **接口鉴权**：每个 Action 或 Controller 必须显式标注 `[RequirePermission(...)]`、`[Authorize]` 或 `[AllowAnonymous]`。

---

## 6. 核心两模块设计与边界

### 6.1 `Modules.System`（`Order = 10`, Schema: `system`, `IsCore = true`, `DefaultConnection`）
- `system.outbox_messages`：`SystemDbContext` 重写 `OwnsOutboxTable => true`，唯一负责建表迁移。字段：`id`, `event_name`, `payload` (`jsonb`), `occurred_at`, `status`, `locked_until`, `lease_token`, `processed_at`, `retry_count`, `next_retry_at`, `last_error`；包含 `Pending/Processing` 与 `Processed` 两组局部过滤索引。
- `system.system_configs`：轻量 KV 系统参数表（`key`, `value`, `group`, `description`, `is_public` + 审计/软删/并发字段），对外提供只读契约 `IConfigReader`。
- 后台任务：`OutboxProcessorHostedService`（监听 `OutboxWakeupChannel` + `OutboxOptions` 兜底轮询，逐条短事务抢占租约、携带 `lease_token` 防脑裂、停机主动释放未完成租约）、`OutboxCleanupHostedService` 与 `RefreshTokenCleanupHostedService`。
- **最小用户与权限模型（严禁塞入行业业务字段）**：
  - `system.users`：`id`, `username`, `password_hash`, `nickname`, `email`, `avatar`, `is_active`, `is_super_admin`, `token_valid_after` + 审计/软删/乐观锁字段。
  - `system.refresh_tokens`：支持基于 `(family_id) WHERE revoked_at IS NULL` 部分唯一索引与原子更新的 Token 轮转与 per-session 复用检测（`token_hash`, `user_id`, `family_id`, `expires_at`, `revoked_at`, `replaced_by_token_hash`, `version`）。
  - `system.roles`、`system.user_roles`：RBAC 角色与绑定（同 Schema 内均配置 `DeleteBehavior.Restrict` 外键，内置 `super_admin` 与系统角色受锁保护，仅 `User.IsSuperAdmin` 为唯一超管事实源，并基于分布式锁保护最后一名活跃超管）。
  - `system.menus`、`system.role_menus`：目录/页面/按钮三级菜单树，包含 `code`（幂等种子唯一键）、`parent_id`、`path`、`component`、`icon`、`permission_code`、`sort_order`；更新时做祖先环检测、树构建做 `visited`/深度保护并校验 `permission_code`，且 `/api/auth/me` 自动过滤未挂载业务模块的菜单。
  - `system.role_permissions`：角色绑定的权限码集合。
- **底座核心服务实现（缓存 + 主动失效）**：
  - `IPermissionChecker`：按 `userId` 缓存有效权限码集合及 `User.IsSuperAdmin` 通配符标记（单一超管事实来源），角色或授权变更时在 `SaveChangesAsync` 提交后主动失效相关用户缓存。
  - `IUserAccessValidator`：按 `userId` 缓存 `{ isActive, tokenValidAfter }`；启用 `Redis:Enabled=true` 时绕过进程本地 L1 直读 Redis L2（`Deployment:MultiReplica=true` 启动期强制要求启用 Redis），禁用用户/改密/全端登出时推进 `token_valid_after`（毫秒对齐）并立即删缓存。
- **用户信息扩展策略**：
  - 非侵入扩展：业务模块自建 `<biz>.user_profiles`，通过 `user_id` 关联并订阅 `System.Contracts` 中的 `UserCreatedIntegrationEvent` / `UserDeletedIntegrationEvent`。
  - 模板二开：直接扩展 `User` 实体并重新生成一次 Migration。

### 6.2 `Modules.Logging`（`Order = 20`, Schema: `logging`, `IsCore = true`, `LoggingConnection` → 回退 `DefaultConnection`）
- `logging.audit_logs`：统一承载 `AuditLogBehavior` 记录的操作审计与 `GlobalExceptionHandler` 上报的未处理异常详情（**不再单拆 `exception_logs` 表**），字段包括 `trace_id`, `user_id`, `username`, `action`, `resource`, `request_payload`, `is_success`, `error_code`, `error_message`, `details`, `duration_ms`, `ip_address`, `occurred_at`。
- 支持独立 `ConnectionStrings:LoggingConnection`：留空或与 `DefaultConnection` 相同时自动复用主连接池（物理单库）；配置不同连接串时自动走独立日志库连接池、迁移与就绪健康检查。
- 实现 `IAuditLogQueue`（`ChannelAuditLogQueue`，有界队列非阻塞入队，队满丢弃并限频记录 Warning）+ `AuditLogWriterHostedService`（每秒批量写库，优雅停机时排空队列）+ `AuditLogCleanupHostedService`（基于 `IDistributedLock` 互斥清理过期日志）。

---

## 7. 数据访问、SaveChanges 管道与 Outbox 闭环

### 7.1 多 Schema EF Core Code First 配置与可选双库

各模块在 `ConfigureServices` 中通过 `services.AddModuleDbContext<TDbContext>(configuration, Schema, Order, connectionName)` 统一装配（`Scoped` 拦截器，**禁用 `AddDbContextPool`**）：
- 默认复用 `DefaultConnection` 对应的共享 `NpgsqlDataSource`（单物理库）；
- `Logging` 等可选分库模块指定 `connectionName: "LoggingConnection"`——当该连接串未配置、为空或与 `DefaultConnection` 相同时，[NpgsqlDataSourceRegistry](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Providers/PostgreSql/NpgsqlDataSourceRegistry.cs) 自动复用主连接池；配置为独立库时自动创建专用连接池、迁移与 `/health/ready` 探活。
- 若极少数场景需跨 `ModuleDbContext` 强原子事务，注意各上下文默认各自从 `NpgsqlDataSource` 获取连接，不可直接将 `ContextA` 事务传给 `ContextB.Database.UseTransaction(...)`，须通过共享 `DbConnection` 事务协调器统一绑定连接。

每个模块独立的迁移命令：

```bash
dotnet ef migrations add Init<Module> \
  --project src/Modules/<Name>/Chakra.Modules.<Name> \
  --startup-project src/Host/Chakra.ApiHost \
  --context <Name>DbContext \
  --output-dir Infrastructure/Persistence/Migrations
```

### 7.2 `ModuleDbContext` 全局约定与拦截器顺序

1. `ModelBuilderExtensions.ApplyEntityConventions(schema)`：设置 `HasDefaultSchema(schema)`、`Entity.Id` 为 `ValueGeneratedNever()`、忽略内存事件集合、`AuditableEntity.IsDeleted` 映射 `is_del` + 全局查询过滤 `HasQueryFilter(e => !e.IsDeleted)`、`Version` 标为 `.IsConcurrencyToken()`。
2. Outbox 表归属：仅 `SystemDbContext` 设置 `OwnsOutboxTable => true`；其余 `ModuleDbContext` 通过 `ToTable("outbox_messages", OutboxSchema, t => t.ExcludeFromMigrations())` 共享表映射但不生成重复迁移。
3. **`SaveChangesAsync` 拦截器严序协同**：

```text
SaveChangesAsync() 触发
  ├─ 1. DomainEventInterceptor（SavingChangesAsync，事务提交前）
  │     └─ while 循环（maxDepth = 10）：收集并 ClearDomainEvents() 再 IPublisher.Publish(...)
  │        （铁律：IDomainEvent Handler 严禁再调用 SaveChangesAsync()，所有变更由外层原子提交）
  ├─ 2. AuditableEntityInterceptor（SavingChangesAsync，必须在第 1 步之后）
  │     └─ 统一补齐主操作及级联实体的雪花 ID（Added && Id == 0）、UTC 时间、操作人、软删信息与 Version
  ├─ 3. OutboxSaveChangesInterceptor（SavingChangesAsync，必须在第 1 步之后）
  │     └─ 收集所有 Entity.IntegrationEvents → OutboxMessage.Create(...) 同事务入库
  ├─ 4. EF Core 执行 SQL 并提交事务（DbUpdateConcurrencyException → ConcurrencyException）
  └─ 5. OutboxSaveChangesInterceptor（SavedChangesAsync，事务提交后）
        └─ 发送 OutboxWakeupChannel 信号唤醒 OutboxProcessor（失败时在 SaveChangesFailedAsync 复位状态）
```

### 7.3 启动期并发安全迁移与 Dapper 规范

- `ModuleMigrator` 使用 `PgDistributedLock`（`pg_try_advisory_lock` 独占连接）保证多实例部署下按 `Order` 顺序安全执行 `MigrateAsync()`，随后按 `IDataSeeder.Order` 执行幂等种子。
- 注：PostgreSQL 会话级咨询锁不兼容 PgBouncer Transaction Pooling 模式；若生产启用该模式，迁移与分布式锁需直连端口或改用租约表/Redis 实现。

### 7.4 CQRS 管道与 Outbox 三段式消费

- **MediatR 12.5.0 管道**：`Controller → ValidationBehavior → AuditLogBehavior → Handler`。
- **Outbox 消费（At-Least-Once，消费端必须幂等）**：
  1. **短事务 1（逐条抢占租约）**：`WITH claimed AS (... WHERE status='Pending' AND next_retry_at <= now() ORDER BY occurred_at, id LIMIT 1 FOR UPDATE SKIP LOCKED) UPDATE ... SET status='Processing', locked_until=now()+@leaseDuration, lease_token=@leaseToken RETURNING ...` 立刻提交释放行锁（同时基于数据库 `now()` 回收超时僵尸消息并递增 `retry_count`）。
  2. **事务外派发**：`IntegrationEventRegistry.ResolveType(eventName)` 反序列化并由 `IPublisher.Publish` 进程内派发；停机取消时主动释放未完成的租约。
  3. **短事务 2（围栏回写状态）**：所有完成/失败更新均带 `WHERE id = @id AND lease_token = @leaseToken AND status = 'Processing'`；成功置 `Processed`；失败按指数退避重置 `Pending`，超过 `OutboxOptions.MaxRetries`（默认 5）转 `DeadLetter`。
  - **显式事务挂钩**：`OutboxSaveChangesInterceptor` 同时实现 `IDbTransactionInterceptor`，显式事务真正提交后才唤醒后台线程，回滚时恢复实体事件并分离整批暂存/已跟踪 `OutboxMessage`。

---

## 8. 基础设施与 HTTP 管道规范

### 8.1 HTTP 中间件严格顺序（`Chakra.ApiHost`）

1. `UseForwardedHeaders()`（配置可信反向代理网段与 `ForwardLimit`）
2. `TraceContextMiddleware`（读取/生成 `X-Trace-Id`，注入响应头、日志 Scope 与慢请求告警 `>500ms`）
3. `UseCors()`（**置于 `UseExceptionHandler` 之前**，确保异常响应也带 CORS 头）
4. `SecurityHeadersMiddleware`（`nosniff`、`DENY`、`strict-origin-when-cross-origin`；请求体默认上限 `10MB` 配在 Kestrel）
5. `UseSerilogRequestLogging()`（过滤 `/health/*` 探针噪音）
6. `UseExceptionHandler()`（`GlobalExceptionHandler`）
7. `UseRateLimiter()`（按 IP 限流敏感认证接口，429 返回 `ApiResult`）
8. `UseAuthentication()`（JWT Bearer + `OnTokenValidated` 实时校验 `IUserAccessValidator`，401/403 返回 `ApiResult`）
9. `UseAuthorization()`（全局 `FallbackPolicy` 默认 `RequireAuthenticatedUser`，结合 `PermissionPolicyProvider` + `PermissionAuthorizationHandler`；匿名端点须显式 `[AllowAnonymous]`）
10. `MapControllers()` / 模块 `MapEndpoints()` / `/health/live` & `/health/ready` / OpenAPI + Scalar

### 8.2 工程能力与本地 DX

- **优雅停机**：`HostOptions.ShutdownTimeout = 15s`；`AuditLogWriterHostedService` 在 `StopAsync` 先关闭 Channel 写入端并排空积压日志。
- **OpenAPI + Scalar**：原生 `Microsoft.AspNetCore.OpenApi` + `Scalar.AspNetCore`，配合 `BearerSecurityDocumentTransformer` 注册 JWT Bearer 鉴权；主健采用 53 位短雪花（`5+6` 位宽），2164 年前均安全处于 JS `Number.MAX_SAFE_INTEGER` 之内，直接以 JSON 原生数值传输。
- **一键本地环境**：根目录 `docker-compose.yml` 默认仅启动 PostgreSQL 17，`--profile full` 可按需拉起 Redis 与 Seq；支持 `--migrate-only` 独立迁移命令行参数。

---

## 9. 新增业务模块接入指南与演进克制清单

### 新增业务模块 5 步法（务实极简模式）
1. **创建工程**：在 `src/Modules/<Name>/` 创建 `Chakra.Modules.<Name>`（**默认不建 `*.Contracts`**，仅在需对外暴露写接口或集成事件时按需拆分），加入 `ChakraCore.slnx`；若多模块共用核心业务主数据（如客户/组织/商品），应归口至独立共享基础模块，避免在业务模块间同步冗余。
2. **配置数据层**：新建 `<Name>DbContext : ModuleDbContext`（固定 `Schema`，保持 `OwnsOutboxTable => false`），生成首个 Migration；禁止跨 Schema 建物理外键，跨模块联动优先同步接口，Outbox 仅用于外部副作用或异步重试场景。
3. **声明扩展点**：按需实现 `IPermissionDefinitionProvider`、`IMenuSeedProvider`（以 `code` 作为幂等键）、`IDataSeeder`。
4. **编写 `<Name>Module.cs`**：实现 `IWebChakraModule`，设置 `Order >= 100`、`ApplicationAssemblies`（及按需 `ContractAssemblies`），注册 `AddModuleDbContext` 与服务。
5. **挂载与裁剪**：在 `Chakra.ApiHost.csproj` 添加 `<ProjectReference>`（可按 `$(EnabledModules)` 条件引入，支持私有化编译裁剪），Host 通过 `ModuleCatalog` 自动发现并受 `Modules:Enabled` 控制，最后运行 `dotnet test` 确保架构守卫全部通过。

### 克制清单与未来多租户演进原则

| 能力 | 暂不纳入原因 | 未来扩展方式与约束 |
| :--- | :--- | :--- |
| **多租户（Multi-Tenancy）** | 私有化部署与托管客户可控阶段，**独立进程 + 独立库**在升级窗口、故障隔离、连接池安全与按客户裁剪上明显更优 | 托管客户激增后再升级为“共享进程 + 一租户一库”：见下方演进备忘与 3 条自律红线 |
| **行级数据权限（DataScope）** | 强绑定组织架构与业务语义 | 作为独立业务模块 `Modules.Organization` 按需接入 |
| **重型调度框架（Hangfire/Quartz）** | 引入大量调度表和运维负担 | 底座仅靠 `BackgroundService` + `IDistributedLock`；复杂 Cron 留作按需引入 |
| **外部 MQ（RabbitMQ/Kafka）** | 单体阶段属于过度设计 | Outbox 已解耦持久化与派发，当前通过 MediatR `IPublisher` 进程内派发，拆微服务时替换为外部 MQ 投递器即可 |
| **后端多语言翻译表** | 维护成本高且拖慢查询 | 坚持 `ErrorCode` + 前端国际化映射方案 |

#### 未来“独立进程独立库 → 共享进程独立库”预留红线与改造成本备忘
- **现阶段必须守住的 3 条零成本纪律（保证未来切多租户时业务代码零改动）**：
  1. 业务模块严禁直接读取 `IConfiguration.GetConnectionString` 或手动 `new NpgsqlConnection`，必须走 `ModuleDbContext` / `IDbConnectionFactory`。
  2. 严禁绕开 `ICacheService` 与 `IStorageService`（不在业务代码里直接注 `IMemoryCache` 或自拼本地文件路径）。
  3. 严禁在应用层用进程级静态字典缓存业务状态。
- **未来切换共享进程需重点改造的基础设施点位**：`Scoped ITenantContext` 与识别中间件；`NpgsqlDataSourceRegistry` 升级为按 `(tenantId, connectionName)` 路由并压低单租户 `MaxPoolSize`；`ModuleMigrator` 遍历活跃租户库；`ICacheService` / `IStorageService` 统一拼 `{TenantId}:` 前缀；JWT 签发并强校验 `tid` Claim；所有后台 Worker（Outbox、AuditLog、RefreshToken 清理）按租户路由执行。**特别注意**：`PgDistributedLock` 使用会话级 Advisory Lock，不兼容 PgBouncer 事务级连接池，届时若上 PgBouncer 需切换为 Redis 分布式锁或锁专用直连连接。

---

## 10. 当前施工状态与待修改 / 演进清单（Review Backlog）

### 10.1 已完成基线（Phase 0 & Phase 1）
- [x] `BuildingBlocks.Core / Data / Infrastructure / Web` 四件套拆分与 `NetArchTest` 12 条基础架构守卫落地。
- [x] `SaveChanges` 三段式拦截器、雪花 ID、时区 UTC 改造、SSRF/路径穿越工具、Fail-Fast Options 校验落地。
- [x] `Modules.Platform`（`OutboxProcessorHostedService` + `system_configs` CRUD + 首个迁移）与 `Modules.Logging`（有界 Channel 审计队列 + 批量写入 + 定时清理 + Dapper 分页查询 + 首个迁移）落地。

---

### 10.2 待修改与架构加固清单（建议按优先级整改）

#### 【P0】正确性、安全与契约闭环（最高优先级）

1. [x] **修复 Scoped `OutboxSaveChangesInterceptor` 跨 `DbContext` 状态污染**
   - 已改用 `ConditionalWeakTable<DbContext, OutboxPendingState>` 按 `DbContext` 隔离状态，并在 `SaveChangesFailed` 中恢复实体事件并置 `OutboxMessage` 为 `Detached`。
2. [x] **补齐全链路统一 `ApiResult<T>` 与 JSON 序列化闭环**
   - 已配置 `ApiBehaviorOptions.InvalidModelStateResponseFactory`、启用 `UseChakraStatusCodePages()`（覆盖 404/405/415 等空状态响应）并配置 `ConfigureHttpJsonOptions`。
3. [x] **映射 PostgreSQL 唯一约束与并发冲突错误码（消除 500 泄漏）**
   - 已在 `ModuleDbContext` 将 PG `23505`（唯一冲突）映射为 `ConflictException`（409），`40001`/`40P01` 映射为 `ConcurrencyException`（409）。
4. [x] **修复 `ICacheService` 无法缓存 `null` 值与 `[Idempotent]` 并发竞态**
   - 已在 `MemoryCacheService` 与 `RedisCacheService` 支持空值哨兵缓存，在 Redis 模式补齐 L1+L2 + Pub/Sub 失效背板，新增原子 `TrySetAsync`（Redis `SET NX`）；`[Idempotent]` 改用原子加锁并在异常/422/5xx 时自动释放键；移除 `PUT` 配置接口上的多余 `[Idempotent]`。
5. [x] **消除认证/授权 Fail-Open 降级与超管撤权延迟**
   - 已调整 `OnTokenValidated` 缺失 `IUserAccessValidator` 时 Fail-Closed；`PermissionAuthorizationHandler` 缺失 `IPermissionChecker` 时 Fail-Closed，并将超管判定收敛至 `IPermissionChecker` 缓存（`PermissionMetadata.SuperAdminWildcard`）；`[RequirePermission]` 构造禁止空参数。
   - 后续补充：待 Phase 2 `IdentityModule` 落地后，在启动期增加强校验。
6. [x] **修复 `PostgresReadinessHealthCheck` “假绿”并补齐 Redis 探活**
   - 缺失 `NpgsqlDataSource` 时 `/health/ready` 已改为返回 `Unhealthy`，并增加 `RedisReadinessHealthCheck`（启用 Redis 时执行 `PING` 探活）。

---

#### 【P1】数据可靠性、可观测性与架构边界微调

7. [x] **修正 `AuditableEntityInterceptor` 与 `PlatformDataSeeder` 细节缺陷**
   - 已在 `AuditableEntityInterceptor` 的 `Added && IsDeleted` 分支补齐 `DeletedAt`/`DeletedBy`；`PlatformDataSeeder` 在种子保存前清理集成事件，避免首次初始化误发业务事件。
8. [x] **解决审计日志重复入队、查询反模式与字段错位**
   - 已通过 `IRequestContext.MarkAuditRecorded()` 与 `GlobalExceptionHandler` 去重 500 审计记录；为 `AuditLogEntry` 补全 `ErrorMessage` 并修复 `AuditLog.FromEntry` 字段映射；`GetAuditLogs` 改用动态 `WHERE` 拼接并新增 `GetAuditLogById` 详情接口；`AuditLogWriterHostedService` 增加瞬时重试与 Serilog 兜底；`AuditLogCleanupHostedService` 改为分批 `DELETE`。
   - 后续注意：当前 `RequestPayload` 仍保留可选字段（默认 `null`），待需要请求体脱敏采集中再接入；异步审计队列定位为“尽力而为操作审计（不阻塞主事务）”。
9. [x] **强化 `Outbox` 可运维性与模块启动校验**
   - 已为 `platform.outbox_messages` 索引增加局部过滤 `status IN ('Pending', 'Processing')`，`ClaimBatchAsync` 补全 `ORDER BY occurred_at, id`；新增 `OutboxCleanupHostedService` 分批清理历史 `Processed` 记录；`ModuleMigrator` 启动前已校验存在唯一 `OwnsOutboxTable` 且拥有最小 `Order`。
   - 后续补充：DeadLetter 人工查询与重放端点可按运营需求在管理后台补充。
10. [x] **收敛“伪数据库无关性”并强化现行架构守卫**
    - 保持单模块单项目 + 垂直切片简洁性；已将 `UpsertSystemConfigBody` 移入 `Controllers/` 并拆出 `PublicConfigsController` 与 `AdminSystemConfigsController`；`ArchitectureGuardTests` 已新增 `IIntegrationEvent` 必须位于 `*.Contracts`、`*.Contracts` 禁止放服务实现、`.Application` 禁止引用 `BackgroundJobs/Seeding` 及全部模块均被 `ApiHost` 挂载的守卫。
11. [x] **主键与 `long` 序列化策略决策（已定稿：53 位短雪花 `5 + 6` + 原生 JSON 数字）**
    - 已将 `SnowflakeIdGenerator` 调优为 `WorkerIdBitLength = 5`（32 节点 `0..31`）+ `SeqBitLength = 6`（6.4 万/秒，2164 年前安全保持 `<= 9,007,199,254,740,991`），并清理全局 `LongToStringJsonConverter` 与 `LongToStringOpenApiSchemaTransformer`，同步将 `PagedResult.Total` 升级为 `long`。
    - 后续注意：若多副本容器化部署无法人工区分 `Snowflake:WorkerId`，后续可补充基于 PostgreSQL 租约表的自动 `WorkerId` 分配。

---

#### 【P2】工程 DX 与配置运维细节

12. [x] **补齐独立迁移 CLI 与环境默认配置**：已为 `Program.cs` 增加 `--migrate-only` 启动参数，并将 `appsettings.Development.json` 的 `Database:AutoMigrate` 设为 `true`。
13. [x] **OpenAPI & 基础工程规范完善**：已注册 `BearerSecurityDocumentTransformer`、补充 `chakra_api/global.json`、将 `chakra_api/.editorconfig` 注释统一为英文、将 `LocalFileStorageService` 超限异常调整为 `413` 并增加 `contentType` 格式校验。
    - 后续注意：生产部署若未位于可信内网代理后，需按需关闭 `ReverseProxy:TrustPrivateNetworks` 并显式配置 `KnownProxies`/`KnownNetworks`；多副本文件存储需搭配共享 PVC 或接入 S3/MinIO。

---

### 10.3 Phase 2 & Phase 3 后续施工清单

#### Phase 2：`Modules.Identity` 核心认证与权限闭环
- [x] 建表与迁移：`users`、`refresh_tokens`、`roles`、`user_roles`、`menus`、`role_menus`、`role_permissions`（所有软删业务唯一键配置 `WHERE is_del = false` 局部唯一索引）。
- [x] 实现认证流：登录、Refresh Token 轮转与复用检测吊销、登出/踢下线（刷新 `token_valid_after`）、修改密码；为登录/刷新端点挂载 `[EnableRateLimiting("auth-ip-limit")]`（对应 `HostServiceCollectionExtensions.AuthRateLimitPolicy`）。
- [x] 实现带缓存的 `IPermissionChecker` 与 `IUserAccessValidator`（角色权限变更联动失效，确保超管撤权即时生效）。
- [x] 实现汇聚所有 `IPermissionDefinitionProvider` + `IMenuSeedProvider` 的启动期幂等同步 Seeder（不覆盖管理员在后台手动修改的菜单标题与排序）及默认超管初始化。
- [x] 实现用户/角色/菜单/权限管理 API（全量标注 `[RequirePermission]`）。

#### Phase 3：底座加固与真实数据库集成测试
- [x] `v1.1` 安全与可靠性加固：单一超管权威（`User.IsSuperAdmin`）+ 分布式锁保护最后超管、系统角色锁定与差集绑定同步、非 Development 弱口令 fail-fast 与种子完整性校验、严格 PUT DTO 语义、Refresh Token 原子轮转与清理任务、单端登出语义修正、Identity 同 Schema 外键与 `23503` 冲突映射、菜单深度/成环检测、Outbox 逐条租约围栏 / `Processed` 索引 / 显式事务拦截器、`FallbackPolicy`、统一 `JwtOptions` 与 `ModuleCompositionValidator`、修复 `Dockerfile`。
- [x] 新增 `Chakra.Tests.Integration`（`WebApplicationFactory` + `Testcontainers` PostgreSQL），覆盖真实 PG 迁移、并发 `23505` / `23503` 冲突、并发 Refresh Token 轮转、Outbox 逐条租约与停机/超时回收、Dapper 分页、以及“超管登录 → 查动态菜单 → 授权 → 禁用用户旧 Token 立即 401 → 审计入库”端到端闭环（无 Docker 本机开发可用 `--filter "Category!=Integration"`，CI/Docker 环境全量运行）。
- [ ] 部署边界与后续演进：当前内置 `FixedWindow` 限流与 `LocalFileStorageService` 面向单副本；多副本部署需开启 `Deployment:MultiReplica=true`（强校验 `Redis:Enabled=true` 与显式 `Snowflake:WorkerId`），并配合网关/Redis 限流与共享对象存储（S3/MinIO）；按需补充 `Modules.Sample` 标准业务模板与 CI 工作流。
