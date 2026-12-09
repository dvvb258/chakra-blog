# ChakraCore 现代化开源管理底座架构设计（.NET 10 落地蓝图 v1.2 定稿）

> **设计目标**：小而优雅、零循环引用、开源协议纯净（MIT/Apache-2.0）、务实 DDD、多副本安全、开箱即用。
>
> **核心技术栈**：`.NET 10` · `Modular Monolith（模块化单体）` · `Vertical Slice + 轻量 CQRS（MediatR 12.5.0 + EF Core Code First 写 + Dapper 读）` · `PostgreSQL（多 Schema 隔离）` · `FusionCache / HybridCache（L1 + 可选 Redis L2）` · `自研轻量 Transactional Outbox`。

## 1. 核心设计原则（重构纠偏与合规基线）

1. **内核纯净**：`BuildingBlocks.Core` 严禁引用 `Microsoft.AspNetCore.*` 与 `EF Core`，确保领域模型与 Web 框架彻底解耦。
2. **开源协议纯净（MIT 友好）**：
   * **CQRS 中介者**：严格锁定 **`MediatR 12.5.0`**（最后一个 Apache-2.0 免费开源版本），避免 v13+ 商业许可风险。
   * **测试断言库**：使用 **`Shouldly`**（MIT）或锁定 `FluentAssertions 7.x`。
   * **依赖更新防护**：在 `.github/dependabot.yml` 中配置 `ignore` 规则，屏蔽 `MediatR >= 13.0` 等商业主版本自动升级 PR。
3. **多 Schema 物理隔离**：每个模块独占一个 PostgreSQL Schema（`platform`、`identity`、`logging`、`<biz>`），严禁跨 Schema 随意 Join。
4. **单一事实来源（Code First）**：采用 **EF Core Code First Migrations** 管理表结构，杜绝 C# 实体与手写 SQL 脚本不同步的问题。
5. **可靠异步事件（自研轻量 Outbox）**：区分进程内领域事件（`IDomainEvent`）与跨模块集成事件（`IIntegrationEvent`）；集成事件在 `SaveChangesAsync` 同事务内写入 `platform.outbox_messages`，提交后通过 `Channel<bool>` 唤醒后台线程，采用**短事务租约抢占（`SKIP LOCKED`）**异步可靠投递。
6. **全链路 UTC + `TimeProvider`**：后端统一使用 .NET 原生 `TimeProvider` 获取 UTC 时间（便于单元测试 Mock），API 统一输出 ISO-8601 UTC 字符串，前端负责本地时区转换。
7. **错误码国际化契约**：所有错误（含 401/403/404/422/429/500）全链路统一返回 `ApiResult<T>`（携带 `ErrorCode` 如 `IDENTITY.USER_DISABLED` + 英文 `Message`），前端按 `ErrorCode` 映射多语言。

## 2. 解决方案结构与模块放置

采用 **`BuildingBlocks`（底座内核） + `Modules`（核心/业务模块） + `Host`（唯一启动项）** 三段式结构，配合 `.slnx` 与 `Directory.Packages.props` 集中管理依赖。

```text
ChakraCore.slnx
├── Directory.Build.props                    # 统一开启 Nullable、ImplicitUsings、严格告警
├── Directory.Packages.props                 # 集中 NuGet 版本管理（锁定 MediatR 12.5.0）
├── docker-compose.yml                       # 一键本地环境（默认 PG；profiles 可选 Redis / Seq）
├── src/
│   ├── BuildingBlocks/                      # 【底座内核】与业务无关，严禁引用任何 Module
│   │   ├── Chakra.BuildingBlocks.Core/      # 纯 C#（仅依赖 MediatR 12.5.0 / FluentValidation / 零 Web/ORM 依赖）：
│   │   │                                    #   Domain: Entity, AuditableEntity, IAggregateRoot, IDomainEvent, SnowflakeId
│   │   │                                    #   Events: IIntegrationEvent, EventNameAttribute
│   │   │                                    #   Application: Result<T>, ApiResult<T>, PagedResult<T>, ICommand/IQuery,
│   │   │                                    #                ValidationBehavior, AuditLogBehavior
│   │   │                                    #   Abstractions: ICurrentUser, ICacheService, IStorageService, IAuditLogQueue,
│   │   │                                    #                 IDistributedLock, IChakraModule, IDataSeeder,
│   │   │                                    #                 IPermissionDefinitionProvider, IMenuSeedProvider
│   │   │                                    #   Exceptions: DomainException, ConcurrencyException, ValidationException
│   │   ├── Chakra.BuildingBlocks.Data/      # 数据底座：
│   │   │                                    #   ModuleDbContext 基类, AddModuleDbContext 扩展, OutboxMessage 实体
│   │   │                                    #   拦截器(DomainEvent / AuditableEntity / OutboxSaveChanges)
│   │   │                                    #   ModelBuilderExtensions (SnakeCase / 软删除 / 乐观锁 / 雪花ID)
│   │   │                                    #   IDbConnectionFactory (Dapper), ModuleMigrator & PgDistributedLock
│   │   └── Chakra.BuildingBlocks.Web/       # Web 适配层：
│   │                                        #   IWebChakraModule, BaseApiController, CurrentUser
│   │                                        #   GlobalExceptionHandler (IExceptionHandler), TraceContextMiddleware
│   │                                        #   SecurityHeadersMiddleware, IdempotentEndpointFilter
│   │                                        #   PermissionPolicyProvider/Handler, LongToStringJsonConverter
│   │
│   ├── Modules/                             # 【核心底座模块】单模块单项目，按需暴露 .Contracts
│   │   ├── Platform/                        # Schema: platform
│   │   │   ├── Chakra.Modules.Platform.Contracts/  # IConfigReader 等只读契约
│   │   │   └── Chakra.Modules.Platform/            # Outbox表迁移与Processor, 缓存实现, sys_configs, sys_dicts, 文件存储
│   │   ├── Identity/                        # Schema: identity
│   │   │   ├── Chakra.Modules.Identity.Contracts/  # IUserLookup 只读接口 / 集成事件 (UserDisabledIntegrationEvent)
│   │   │   └── Chakra.Modules.Identity/            # 用户, 角色, 菜单树, JWT/RefreshToken轮转, 会话治理
│   │   └── Logging/                         # Schema: logging
│   │       └── Chakra.Modules.Logging/             # 有界 Channel 审计队列, 批量写库, 定时清理, 日志查询
│   │
│   └── Host/
│       └── Chakra.ApiHost/                  # 【唯一启动项】只做装配：DI 注册、中间件编排、配置校验、OpenAPI/Scalar、健康检查
│
└── tests/
    ├── Chakra.Tests.Architecture/           # NetArchTest 架构守卫（CI 必跑）
    ├── Chakra.Tests.Unit/                   # 领域模型、管道、工具类单测
    └── Chakra.Tests.Integration/            # 基于 Testcontainers (PostgreSQL) 的端到端集成测试
```

## 3. 引用关系铁律与跨模块通信规范

```text
                        ┌──────────────────────┐
                        │    Chakra.ApiHost    │  (唯一允许引用所有 Module 实现的项目)
                        └──────────┬───────────┘
                                   │
          ┌────────────────────────┼────────────────────────┐
          ▼                        ▼                        ▼
┌───────────────────┐    ┌───────────────────┐    ┌───────────────────┐
│ Modules.Platform  │    │ Modules.Identity  │    │  Modules.Logging  │
└─────────┬─────────┘    └─────────┬─────────┘    └─────────┬─────────┘
          │                        │                        │
          │  【严禁模块实现层直接互引】跨模块协作仅允许两种合法通道：
          │  1. 异步联动：通过 Outbox 发布对方的 *.Contracts 集成事件 (IIntegrationEvent)
          │  2. 同步只读：引用对方极薄的 *.Contracts（仅放只读查询接口如 IUserLookup 与 DTO）
          ▼                        ▼                        ▼
┌─────────────────────────────────────────────────────────────────────┐
│                       Chakra.BuildingBlocks                         │
│            Web  ────────►  Data  ────────►  Core (零 Web/ORM 依赖)   │
└─────────────────────────────────────────────────────────────────────┘
```

### 自动化架构守卫（`Chakra.Tests.Architecture`）

1. `BuildingBlocks.Core` 对 `Microsoft.AspNetCore.*`、`Microsoft.EntityFrameworkCore.*`、`Modules.*` **零引用**。
2. `Modules.*` 之间 **零直接引用**（仅允许引用 `*.Contracts`）。
3. `*.Contracts` 项目仅允许包含接口、DTO、枚举和 `IIntegrationEvent`，禁止包含任何实现类或依赖 EF Core。
4. 模块内 `Domain` 命名空间 **禁止引用** `Infrastructure` 和 `EF Core`。
5. **接口防裸奔**：所有 Controller Action / Endpoint 必须显式标注 `[RequirePermission(...)]`、`[Authorize]` 或 `[AllowAnonymous]`。

## 4. 核心契约设计（Phase 0 落地标准）

### 4.1 模块注册契约（`IChakraModule` 与 `IWebChakraModule` 拆分）

为守住 `BuildingBlocks.Core` 对 `Microsoft.AspNetCore.*` 零引用的铁律，模块契约按宿主无关 / Web 适配拆分为两层：

```csharp
// 1. 位于 Chakra.BuildingBlocks.Core（纯宿主无关，可用于后台 Worker、CLI 或无 Web 集成测试）
public interface IChakraModule
{
    string Name { get; }                          // 如 "Identity"
    string Schema { get; }                        // 如 "identity"
    int Order => 100;                             // 控制启动与迁移顺序（Platform=10, Identity=20, Logging=30）
    IEnumerable<Assembly> ApplicationAssemblies => [GetType().Assembly]; // MediatR / FluentValidation 扫描

    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}

// 2. 位于 Chakra.BuildingBlocks.Web（供包含 HTTP 端点的业务模块实现）
public interface IWebChakraModule : IChakraModule
{
    Assembly? ControllerAssembly => GetType().Assembly;                  // MVC ApplicationPart 扫描

    void ConfigureApp(IApplicationBuilder app) { }                       // 可选：模块专属中间件/静态文件
    void MapEndpoints(IEndpointRouteBuilder endpoints) { }               // 可选：Minimal API 端点挂载
}
```

* `Chakra.ApiHost` 启动装配时，按 `Order` 顺序对所有模块执行 `ConfigureServices`，再通过 `if (module is IWebChakraModule webModule)` 挂载 `ControllerAssembly`、调用 `ConfigureApp` 与 `MapEndpoints`。

### 4.2 领域基类分层（`Entity` vs `AuditableEntity`）

为避免日志表、Outbox 表、多对多中间表背负多余的审计字段，领域基类拆为两层。**严禁在属性初始化器中直接调用 `SnowflakeIdGenerator.NextId()`**，防止 EF Core 反序列化查询结果时白白消耗雪花 ID 或在未初始化的单元测试中抛异常。

```csharp
// 1. 轻量基类：仅含雪花 ID 与事件集合（适合 Outbox、日志、中间表）
public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];
    private readonly List<IIntegrationEvent> _integrationEvents = [];

    // 保留无参构造供 ORM 物化（默认 Id = 0）；新建实体由工厂方法赋值，拦截器在 Added && Id == 0 时兜底补齐
    public long Id { get; protected set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();
    public IReadOnlyCollection<IIntegrationEvent> IntegrationEvents => _integrationEvents.AsReadOnly();

    protected void AddDomainEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
    protected void AddIntegrationEvent(IIntegrationEvent integrationEvent) => _integrationEvents.Add(integrationEvent);

    public void ClearEvents()
    {
        _domainEvents.Clear();
        _integrationEvents.Clear();
    }
}

// 2. 完整审计基类：适合业务主表（用户、角色、配置等），由拦截器自动填充
public abstract class AuditableEntity : Entity
{
    public DateTimeOffset CreatedAt { get; internal set; }
    public long? CreatedBy { get; internal set; }
    public DateTimeOffset UpdatedAt { get; internal set; }
    public long? UpdatedBy { get; internal set; }

    public bool IsDeleted { get; protected set; }
    public DateTimeOffset? DeletedAt { get; internal set; }
    public long? DeletedBy { get; internal set; }

    public int Version { get; internal set; } // 乐观并发控制令牌

    public void SoftDelete() => IsDeleted = true;
}
```

### 4.3 `Result<T>` 与 `IExceptionHandler` 双轨边界铁律

为避免代码风格分裂，明确划清**预期业务失败**与**异常兜底**的红线（废弃原骨架中的 `NotFoundException` 与常规 `BusinessException`）：

* **轨道一：`Result<T>`（所有预期内的业务流）**
  * 适用场景：记录不存在、状态不允许操作、数据唯一性冲突、业务级权限不足等。
  * 应用层 Handler 一律返回 `Result<T>`（包含 `IsSuccess`、`Value`、`ErrorCode`、`ErrorMessage`、`ErrorType`）。
  * Controller 通过 `BaseApiController.FromResult(Result<T>)` 统一转换为对应的 HTTP 404/409/403/400 + `ApiResult<T>`。
* **轨道二：`IExceptionHandler`（仅兜底横切与非预期硬错误）**
  * `ValidationException` → HTTP 422（由 `ValidationBehavior` 统一抛出，不侵入 Handler）
  * `ConcurrencyException` → HTTP 409（由 `ModuleDbContext` 捕获 `DbUpdateConcurrencyException` 转换）
  * `DomainException` → HTTP 400（聚合根不变量被非法绕过的程序级硬错误，透传 `ErrorCode`）
  * 其他未处理异常 → HTTP 500（生产环境隐藏堆栈，异步入队 `logging.exception_logs`）。

## 5. 模块内部规范：务实 DDD + 垂直切片

每个模块内部不拆多项目，仅用文件夹做逻辑分层，用 `Features/` 做垂直切片：

```text
Chakra.Modules.Identity/
├── Domain/                                  # 【领域层】聚合根、实体、值对象、领域事件（纯 C#）
│   └── Users/
│       ├── User.cs                          # 继承 AuditableEntity；静态工厂 Create() 赋值雪花ID；Disable() 产生集成事件
│       └── Events/UserDisabledDomainEvent.cs
├── Features/                                # 【应用层 - 垂直切片】一个用例一个目录，高内聚
│   ├── Auth/Login/
│   │   ├── LoginCommand.cs                  # Command + Validator + Handler
│   │   └── LoginResponse.cs
│   └── Users/
│       ├── DisableUser/                     # 写操作：注入 IdentityDbContext (EF Core)
│       └── GetUserPagedList/                # 读操作：注入 IIdentityDbConnectionFactory (Dapper)
├── Infrastructure/                          # 【基础设施层】
│   ├── Persistence/
│   │   ├── IdentityDbContext.cs             # 继承 ModuleDbContext
│   │   ├── Configurations/                  # IEntityTypeConfiguration<T>
│   │   └── Migrations/                      # EF Core 自动生成的迁移文件
│   ├── Seeding/IdentityDataSeeder.cs        # 实现 IDataSeeder & IMenuSeedProvider
│   └── Services/                            # JwtTokenService, UserAccessValidator, UserLookupService (实现 Contracts)
├── Controllers/                             # 【接口层】极薄，只做路由、权限标记、MediatR.Send 与 FromResult
├── IdentityModule.cs                        # 实现 IWebChakraModule
└── IdentityPermissions.cs                   # 权限常量（如 "identity:user:disable"）
```

## 6. 数据访问与 EF Core Code First 规范

### 6.1 多 Schema 的 EF Core Code First 配置

每个模块拥有独立的 `DbContext`（继承自 `ModuleDbContext`），在 `ConfigureServices` 中通过 `BuildingBlocks.Data` 提供的 `services.AddModuleDbContext<TDbContext>(...)` 统一装配（**写死拦截器顺序且全部以 `Scoped` 生命周期注册，禁止使用 `AddDbContextPool`**）：

```csharp
services.AddModuleDbContext<IdentityDbContext>(configuration, schema: "identity", npgsql =>
{
    // 每个模块的迁移记录独立存放在各自 Schema 下（如 identity.__ef_migrations_history）
    npgsql.MigrationsHistoryTable("__ef_migrations_history", "identity");
    npgsql.MigrationsAssembly(typeof(IdentityDbContext).Assembly.FullName);
});
```

* **开发期生成迁移命令**（按模块独立执行，互不干扰）：

```bash
dotnet ef migrations add InitIdentity \
  --project src/Modules/Identity/Chakra.Modules.Identity \
  --startup-project src/Host/Chakra.ApiHost \
  --context IdentityDbContext \
  --output-dir Infrastructure/Persistence/Migrations
```

### 6.2 `ModuleDbContext` 全局约定与 Outbox 表归属

1. **`ModelBuilderExtensions.ApplyEntityConventions(schema)`**：
   * 自动设置 `modelBuilder.HasDefaultSchema(schema)`。
   * 所有 `Entity` 子类：`Id` 配置为 `ValueGeneratedNever()`（客户端雪花 ID）。
   * 所有 `AuditableEntity` 子类：`IsDeleted` 映射到 `is_del` 并挂载全局过滤 `HasQueryFilter(e => !e.IsDeleted)`；`Version` 标记为 `.IsConcurrencyToken()`。
2. **Outbox 表的统一映射与防迁移冲突**：
   * `PlatformDbContext` 是唯一负责生成 `platform.outbox_messages` 建表迁移的上下文。
   * 其他模块继承的 `ModuleDbContext` 基类同样映射 `OutboxMessage`（使其天然参与单次 `SaveChangesAsync` 的隐式原子事务），但显式配置 **`ToTable("outbox_messages", "platform", t => t.ExcludeFromMigrations())`**，杜绝其他模块生成重复建表迁移。
3. **PostgreSQL 软删除唯一索引铁律**：
   * 凡是软删除表上的业务唯一键（如用户名、邮箱、角色编码），**必须**配置部分唯一索引（Partial Unique Index），避免软删除后无法复用同名数据：

```csharp
builder.HasIndex(x => x.Username)
       .IsUnique()
       .HasFilter("is_del = false");
```

4. **拦截器拆分与 `SaveChangesAsync` 严序协同（全部 `Scoped` 注册）**：

```text
SaveChangesAsync() 触发
  │
  ├─ 1. DomainEventInterceptor（SavingChangesAsync，事务提交前）
  │     └─ while 循环（maxDepth = 10）：先收集并 ClearDomainEvents() 再 IPublisher.Publish(...)
  │        （铁律：IDomainEvent Handler 严禁再调用 SaveChangesAsync()，所有变更统一由外层原子提交）
  │
  ├─ 2. AuditableEntityInterceptor（SavingChangesAsync，必须在第 1 步之后）
  │     └─ 为主操作及 DomainEventHandler 新增/修改的实体统一补齐雪花 ID（Added && Id == 0）、
  │        审计时间（TimeProvider.GetUtcNow()）/操作人（ICurrentUser.UserId）与 Version；
  │        通过检测 IsDeleted 属性由 false → true 变更填充 DeletedAt/DeletedBy
  │
  ├─ 3. OutboxSaveChangesInterceptor（SavingChangesAsync，必须在第 1 步之后）
  │     └─ 一次性收集主操作 + 所有 DomainEventHandler 产生的 IntegrationEvents
  │        → 通过 OutboxMessage.Create(...) 自行赋值雪花 ID 与 OccurredAt，Add 到当前 DbContext 同事务落库
  │
  ├─ 4. EF Core 执行 SQL 并提交数据库事务（ModuleDbContext 捕获 DbUpdateConcurrencyException → ConcurrencyException）
  │
  └─ 5. OutboxSaveChangesInterceptor（SavedChangesAsync，事务提交后）
        └─ 仅当 CurrentTransaction is null（或显式事务提交后）发送 Channel 信号唤醒 OutboxProcessor；
           SaveChangesFailedAsync 中务必复位本次保存的待唤醒状态标记
```

### 6.3 启动期安全自动迁移与幂等数据种子

* **多实例并发安全迁移**：`ApiHost` 启动时（由 `Database:AutoMigrate` 控制），通过 `PgDistributedLock` 使用**独占连接**获取 PostgreSQL 咨询锁，按模块 `Order` 顺序对每个 `ModuleDbContext` 执行 `await db.Database.MigrateAsync()`，完成后解锁并关闭连接。
* **幂等数据种子（`IDataSeeder`）**：迁移完成后，按顺序执行所有 `IDataSeeder`（初始化超管、默认角色、聚合所有 `IMenuSeedProvider` 幂等 Upsert 菜单与按钮权限、初始化默认系统参数）。

### 6.4 Dapper 读库规范

* 启动时全局设置 `DefaultTypeMap.MatchNamesWithUnderscores = true`。
* 各模块定义专属连接工厂接口（如 `IIdentityDbConnectionFactory`），底层共享同一个 `NpgsqlDataSource` 连接池。
* **铁律**：所有 Dapper SQL 必须显式带 Schema 前缀（`FROM identity.users`）且显式过滤 `WHERE is_del = false`。

## 7. CQRS 管道与自研轻量 Outbox 闭环

### 7.1 MediatR 12.5.0 管道编排

```text
HTTP Request
  └──► Controller (路由绑定 + [RequirePermission] + 可选 [Idempotent] + MediatR.Send + FromResult)
        └──► 1. ValidationBehavior<,>    (自动执行 FluentValidation，失败抛出 ValidationException -> 422)
              └──► 2. AuditLogBehavior<,> (拦截 ICommand 或 [AuditLog]，记录耗时并写入有界 Channel)
                    └──► Handler (写操作走 EF Core DbContext；读操作走 Dapper；业务失败返回 Result<T>)
```

### 7.2 自研轻量 Outbox（~200 行，短事务租约模式）

* **事件稳定标识**：所有进入 Outbox 的 `IIntegrationEvent` 必须标注稳定字符串别名（如 `[EventName("identity.user_disabled.v1")]`），启动时扫描所有 `*.Contracts` 建立 `EventName <-> Type` 映射表。**严禁存储 CLR `AssemblyQualifiedName`**，避免类重命名或移动命名空间后存量消息反序列化失败。
* **数据表（`platform.outbox_messages`）**：`id`, `event_name`, `payload JSONB`, `occurred_at`, `status`（`Pending` / `Processing` / `Processed` / `DeadLetter`）, `locked_until`, `processed_at`, `retry_count`, `next_retry_at`, `last_error`。
* **三段式短事务消费（绝不在锁行事务内执行业务）**：
  1. **短事务 1（抢占租约）**：使用 `SELECT ... FROM platform.outbox_messages WHERE status = 'Pending' AND next_retry_at <= now() ORDER BY occurred_at LIMIT 20 FOR UPDATE SKIP LOCKED` 批量抢占，立即更新为 `status = 'Processing'` 与 `locked_until = now() + interval '5 minutes'` 后**立刻提交事务释放行锁**。
  2. **事务外派发**：逐条反序列化并通过 MediatR `IPublisher.Publish(...)` 派发给消费端。
  3. **短事务 2（回写状态）**：成功则更新为 `Processed`；失败则按指数退避计算 `next_retry_at` 并重置为 `Pending`，超过最大重试次数标记为 `DeadLetter`。
* **僵尸消息回收 & 消费端幂等铁律**：
  * `OutboxProcessor` 每次轮询同时回收超时任务（`WHERE status = 'Processing' AND locked_until < now()` 重置为 `Pending`），防止实例宕机导致消息卡死。
  * 该模式提供 **At-Least-Once（至少一次）** 投递保证，**所有 `IIntegrationEvent` 消费端 Handler 必须保证幂等性**。

## 8. 现代化底座基础设施清单（小而全）

### 8.1 HTTP 中间件管道顺序（`Chakra.ApiHost`，严格按序）

1. `UseForwardedHeaders()`：正确解析反向代理后的客户端真实 IP 与协议。
2. `TraceContextMiddleware`：最先读取或生成 `X-Trace-Id`，写入响应头与 Serilog `LogContext`，记录慢请求告警（如 > 500ms），确保后续所有异常/CORS 响应都携带追踪号。
3. `UseCors()`：**必须置于 `UseExceptionHandler()` 之前**，确保 422/500 等异常响应同样携带 `Access-Control-Allow-Origin` 头；仅在配置了有效 Origin（支持环境变量 `CORS_ALLOWED_ORIGINS`）时启用。
4. `SecurityHeadersMiddleware`：注入基础安全头（`X-Content-Type-Options: nosniff`、`X-Frame-Options: DENY`、`Referrer-Policy: strict-origin-when-cross-origin`）。*(注：全局请求体 10MB 上限通过 Kestrel `Limits.MaxRequestBodySize` 配置，文件上传接口单独使用 `[RequestSizeLimit]` 放宽，不放在此中间件中。)*
5. `UseSerilogRequestLogging()`：位于异常拦截外层，准确记录最终 4xx/5xx 状态码与耗时（自动过滤 `/health/*` 探针噪音）；配合 `Program.cs` 顶部的 Bootstrap Logger 确保启动崩溃也有日志。
6. `UseExceptionHandler()`（.NET 原生 **`IExceptionHandler`**）：统一拦截 422/409/400/500 并输出 `ApiResult<object?>`。
7. `UseRateLimiter()`：原生限流中间件，对登录、刷新令牌等敏感接口按 IP 限流，返回统一 429 `ApiResult`。
8. `UseAuthentication()`：JWT Bearer + `OnTokenValidated` 调用 `IUserAccessValidator`（结合 `ICacheService` 短 TTL 缓存 + 禁用/改密主动失效，校验 `is_active` 与 `token_valid_after`）；401/403 统一输出 `ApiResult`。
9. `UseAuthorization()`：`PermissionPolicyProvider` + `PermissionAuthorizationHandler`（对接 `[RequirePermission]`，超管放行 + 缓存权限集合）。
10. `MapControllers()` / Endpoints。

### 8.2 必备工程能力清单

1. **防重复提交（轻量 `[Idempotent]`）**：
   * 基于 `ICacheService` 实现的 Endpoint Filter / Action Filter，读取请求头 `X-Idempotency-Key`（短 TTL，如 10 秒），拦截前端双击或网络重试导致的 POST 重复创建。
2. **启动期强类型配置校验（Fail-Fast）**：
   * 所有配置类（`JwtSettings`、`SnowflakeOptions`、`RedisOptions`、`StorageOptions`）统一使用 `AddOptions<T>().BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()`。
   * 启动时强校验：`JwtSettings:Secret` 禁止占位符或弱密钥；`Snowflake:WorkerId` 必须在 `0..15` 范围内，否则拒绝启动。
3. **分级缓存（L1 + 可选 Redis L2）**：
   * 封装 `ICacheService`，底层推荐 **`FusionCache`**（MIT）或 .NET 10 原生 `HybridCache`：默认进程内 L1；当 `Redis:Enabled = true` 时自动叠加 Redis L2 + 跨实例失效背板（Backplane）+ 防缓存击穿。
4. **轻量分布式锁（`IDistributedLock`）**：
   * 默认基于 PostgreSQL `pg_try_advisory_lock` 实现（零额外组件），保护 `LogCleanupBackgroundService` 及未来所有定时任务在多副本下不重复执行。
   * **连接生命周期铁律**：因 PG 会话级咨询锁绑定物理 TCP 连接，`PgDistributedLock` 拿到锁后，必须在返回的 `IAsyncDisposable` 句柄内部**独占持有该条已打开的 `NpgsqlConnection`**，直到 `DisposeAsync` 先执行 `pg_advisory_unlock` 再关闭归还连接池。
   * **PgBouncer 兼容说明**：会话级咨询锁不兼容 PgBouncer 的 Transaction Pooling 模式；若生产环境启用该模式，迁移与分布式锁需配置直连端口，或将 `IDistributedLock` 切换为 PG 租约表 / Redis 实现。
5. **后台任务与优雅停机（Graceful Shutdown）**：
   * `OutboxProcessor`、`AuditLogProcessor`、`LogCleanupBackgroundService` 均使用 `BackgroundService` + `PeriodicTimer`。
   * `AuditLogProcessor` 在 `StopAsync` 时先关闭有界 Channel 写入端，将队列中剩余日志排空落库后再退出；宿主配置 `HostOptions.ShutdownTimeout = TimeSpan.FromSeconds(15)`。
6. **健康检查、可观测性与现代 API 文档（DX）**：
   * 暴露 `/health/live`（进程存活）与 `/health/ready`（检查 PostgreSQL、可选 Redis 连通性）。
   * 预留 `OpenTelemetry` 接入点（Tracing + Metrics + OTLP 导出），按配置开关启用。
   * 使用 .NET 10 原生 `Microsoft.AspNetCore.OpenApi` + **`Scalar.AspNetCore`** 替代传统 Swashbuckle，并通过自定义 `IOpenApiSchemaTransformer` 将 `long` / `long?` 映射为 `string`（配合 `LongToStringJsonConverter`），防止前端精度丢失。
   * 根目录提供 `docker-compose.yml`（默认仅起 PostgreSQL，`--profile full` 可选拉起 Redis 与 Seq），做到 `docker compose up -d && dotnet run` 两分钟跑通。

## 9. v1.0 克制清单（明确“不放进底座”的能力）

为了守住“小而优雅”，以下能力仅保留架构扩展点，**绝不写进 v1.0 底座核心**：

| 能力 | 暂不纳入原因 | 未来扩展方式 |
| :--- | :--- | :--- |
| **多租户（Multi-Tenancy）** | 会瞬间让所有 Dapper SQL、全局过滤器、缓存 Key 和唯一索引复杂度翻倍 | 确有 SaaS 需求时再以 `ITenantContext` + EF 拦截器独立演进 |
| **行级数据权限（部门树/DataScope）** | 强绑定具体组织架构，通用性差 | 作为独立业务模块 `Modules.Organization` 按需接入 |
| **重型任务调度（Hangfire / Quartz）** | 引入大量调度表和运维负担 | 底座仅靠 `BackgroundService` + PG 轻锁够用；复杂 Cron 留作可选扩展 |
| **外部 MQ（RabbitMQ / Kafka）** | 单体阶段纯属过度设计 | Outbox 已解耦事件持久化与派发，拆微服务时仅需替换投递目标 |
| **后端多语言翻译表** | 维护成本高且拖慢查询 | 坚持 `ErrorCode` + 前端国际化映射方案 |