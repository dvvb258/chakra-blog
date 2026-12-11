# ChakraCore 2.0 内核收口与可选双库改造实施计划

> 本文档是 [pragmatic-design.md](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/docs/pragmatic-design.md) 的落地执行方案，面向当前尚未上线正式生产库的阶段，将原有的 **3 个核心模块（Platform + Logging + Identity）** 精简收口为 **2 个核心模块（System + Logging）**，并为 `Logging` 增加可选独立库支持（默认同库零运维，按需一键分库）。

---

## 1. 改造目标与最终拓扑

### 1.1 目标结构对比

| 维度 | 改造前（当前 3 模块内核） | 改造后（2 模块内核 + 可选日志分库） |
| :--- | :--- | :--- |
| **核心模块** | `Platform` + `Logging` + `Identity`（3 实现 + 2 Contracts） | **`System`**（`System` + `System.Contracts`）+ **`Logging`**（仅 1 个实现项目，无 `.Contracts`） |
| **核心 `DbContext`** | `PlatformDbContext` + `LoggingDbContext` + `IdentityDbContext` | **`SystemDbContext`**（`DefaultConnection`）+ **`LoggingDbContext`**（`LoggingConnection`） |
| **数据库连接** | 全部写死 `ConnectionStrings:DefaultConnection` | 业务/系统统一用 `DefaultConnection`；`Logging` 用 `LoggingConnection`（**未填或与默认相同时自动复用 `DefaultConnection`**） |
| **Outbox 表归属** | `platform.outbox_messages`（`PlatformDbContext` 独占迁移） | `system.outbox_messages`（`SystemDbContext` 独占迁移） |
| **业务模块扩展** | 需同时引用 `Platform.Contracts` 和 `Identity.Contracts` | 只需按需引用 `Chakra.Modules.System.Contracts`（自带用户查询、系统配置读取） |

### 1.2 最终目录结构（`chakra_api/src/Modules`）

```text
src/Modules/
├── System/                                    # [Order = 10, Schema = system, IsCore = true, Connection = DefaultConnection]
│   ├── Chakra.Modules.System.Contracts/       # IUserLookupService, UserSummaryDto, IConfigReader, SystemConfigDto, IntegrationEvents
│   └── Chakra.Modules.System/                 # 统一包含：Auth/Users/Roles/Menus/Permissions + SystemConfigs + OutboxProcessor
├── Logging/                                   # [Order = 20, Schema = logging, IsCore = true, Connection = LoggingConnection -> fallback DefaultConnection]
│   └── Chakra.Modules.Logging/                # ChannelAuditLogQueue, AuditLogWriter/Cleanup, AuditLogs Dapper 查询（无 .Contracts）
└── <Business>/                                # [Order >= 100, Schema = <biz>, IsCore = false, Connection = DefaultConnection]
    └── Chakra.Modules.<Business>/             # 业务模块默认仅建 1 个实现项目，按需引用 System.Contracts
```

---

## 2. 关键技术改造清单

### 2.1 `BuildingBlocks.Data`：支持按名称解析的可选多连接（带同库自动回退）

目前 [ServiceCollectionExtensions.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Extensions/ServiceCollectionExtensions.cs)、[IDbConnectionFactory.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Dapper/IDbConnectionFactory.cs) 和 [NpgsqlConnectionFactory.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Providers/PostgreSql/NpgsqlConnectionFactory.cs) 均只绑定单一 `DefaultConnection`。

**改造方案**：
1. **引入内部/公共连接源注册表 `NpgsqlDataSourceRegistry`（`Singleton`）**：
   - 启动时从 `ConnectionStrings:DefaultConnection` 构建主 `NpgsqlDataSource`（继续保留单 `NpgsqlDataSource` 注册，保证现有组件及健康检查兼容）；
   - 按模块声明的 `connectionName` 解析连接串：
     - 若 `ConnectionStrings:<connectionName>` 为空、空白，**或去除首尾空白后与 `DefaultConnection` 完全相等**：**直接复用主 `NpgsqlDataSource` 实例**（不新建连接池，物理上保持纯单库）；
     - 若确实配置了不同的连接串：按 `connectionName` 懒构建或启动期构建独立的 `NpgsqlDataSource` 并纳入 `IDisposable` / `IAsyncDisposable` 生命周期管理。
2. **扩展 `IDbConnectionFactory`**：
   - 保留现有 `IDbConnection CreateConnection()`（默认连 `"DefaultConnection"`，零破坏）；
   - 新增重载 `IDbConnection CreateConnection(string connectionName)`，供 `Logging` 等允许分库的模块在 Dapper 查询时传入 `"LoggingConnection"`。
3. **扩展 `AddModuleDbContext` / `AddPostgresModuleDbContext`**：
   - 增加可选参数 `string connectionName = "DefaultConnection"`；
   - 根据 `connectionName` 从 `NpgsqlDataSourceRegistry` 解析对应连接源配置给 `options.UseNpgsql(...)`；
   - `ModuleDbContextRegistration` 记录 `ConnectionName`，方便 `ModuleMigrator` 与健康检查识别。
4. **Outbox 表 Schema 常量收口**：
   - 在 [ModuleDbContext.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Persistence/ModuleDbContext.cs#L53-L63) 中，将当前硬编码的 `"platform"` 统一改为 `OutboxSchema = "system"`（`system.outbox_messages`），其他模块的 `ModuleDbContext` 继续通过 `ExcludeFromMigrations()` 保持兼容；
   - 注意：`LoggingDbContext` 若指向独立日志库，其 `LoggingDbContext` 永远不应写 `OutboxMessages`（保持 `Logging` 不发布集成事件的约定即可）。

---

### 2.2 合并 `Platform` + `Identity` → `Chakra.Modules.System`

由于当前尚未有正式生产库，采用**直接合并 + 重建初始迁移**的方式，彻底消除两套迁移与跨模块胶水：

1. **契约项目合并：`Chakra.Modules.System.Contracts`**
   - 合并原 `Platform.Contracts`（`IConfigReader`、`SystemConfigDto`、`SystemConfigUpdatedIntegrationEvent`）与 `Identity.Contracts`（`IUserLookupService`、`UserSummaryDto`、`IdentityIntegrationEvents`）；
   - 集成事件 `[EventName("...")]` 保持稳定契约名或更新为 `system.*`（建议统一为 `system.config_updated.v1`、`system.user_created.v1` 等，无历史消息包袱时一次命名规范到位）。
2. **实现项目合并：`Chakra.Modules.System`**
   - 注册模块 `SystemModule : IWebChakraModule`：`Name => "System"`、`Schema => "system"`、`Order => 10`、`IsCore => true`；
   - 合并原 `Platform` 与 `Identity` 的实体、应用用例、服务、后台任务与 Seeders：
     - **`SystemDbContext`**（`Schema => "system"`，`OwnsOutboxTable => true`）：包含 `Users`、`Roles`、`Menus`、`UserRoles`、`RoleMenus`、`RolePermissions`、`RefreshTokens`、`SystemConfigs` 以及 `OutboxMessages`（全部位于 `system` Schema 下，1 份 `system.__ef_migrations_history`）；
     - **`SystemDataSeeder`**：合并原 `PlatformDataSeeder`（`Order = 10`）与 `IdentityDataSeeder`（`Order = 20`），或在一个 `SystemDataSeeder` 内部先初始化默认配置再初始化角色/超管/汇总菜单；
     - **`OutboxProcessorHostedService` & `OutboxCleanupHostedService`**：内部 SQL 中的表名从 `platform.outbox_messages` 更新为 `system.outbox_messages`。
3. **对外 HTTP 路由策略（建议保持兼容或统一前缀，二选一确认）**
   - **默认建议（零前端适配成本）**：保持现有对外路由不变：
     - `/api/auth/**`
     - `/api/admin/identity/users`、`/roles`、`/menus`、`/permissions`
     - `/api/admin/platform/configs`、`/api/platform/configs/public`
     - `/api/admin/logging/audit-logs`
   - 若后续前端也尚未定型、希望路径更统一，也可顺手把 `/api/admin/platform/configs` 调整为 `/api/admin/system/configs`（实施前请确认是否保持旧路由）。
4. **清理旧项目**：
   - 从 `ChakraCore.slnx`、`Chakra.ApiHost.csproj` 及测试项目中移除 `Chakra.Modules.Platform*` 与 `Chakra.Modules.Identity*`，删除旧文件夹与旧迁移，为 `SystemDbContext` 生成 1 份干净的 `InitSystem` 迁移。

---

### 2.3 `Chakra.Modules.Logging` 接入可选独立日志库

1. **模块注册**：
   - `LoggingModule` 保持 `Name => "Logging"`、`Schema => "logging"`、`Order => 20`、`IsCore => true`；
   - 调用 `services.AddModuleDbContext<LoggingDbContext>(configuration, Schema, Order, connectionName: "LoggingConnection");`；
   - `Logging` 不设 `.Contracts` 项目，保持最轻形态。
2. **Dapper 查询对齐**：
   - [GetAuditLogs.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Modules/Logging/Chakra.Modules.Logging/Application/AuditLogs/GetAuditLogs.cs) 与 [GetAuditLogById.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Modules/Logging/Chakra.Modules.Logging/Application/AuditLogs/GetAuditLogById.cs) 统一通过 `connectionFactory.CreateConnection("LoggingConnection")` 打开连接。
3. **配置示例（`appsettings.json`）**：
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Host=localhost;Port=5432;Database=chakracore;Username=postgres;Password=postgres;",
     "LoggingConnection": "",
     "Redis": "localhost:6379"
   }
   ```
   - `LoggingConnection` 留空或与 `DefaultConnection` 相同时，**自动共用 `chakracore` 单库**；
   - 填入不同库名或不同主机（如 `Database=chakracore_logs`）时，启动迁移与读写自动路由到独立日志库。

---

### 2.4 `Chakra.ApiHost` 启动校验与健康检查适配

1. **[ModuleCompositionValidator.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Extensions/ModuleCompositionValidator.cs)**：
   - 将首模块校验从 `"Platform"` 更新为 `"System"`（确保 `System` 模块 `Order` 最小且 `system.outbox_messages` 最先完成迁移）；
   - 确保 `System` 和 `Logging` 两个核心模块均存在且唯一拥有 1 个 `IsOutboxTableOwner == true`。
2. **[HostServiceCollectionExtensions.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Extensions/HostServiceCollectionExtensions.cs)**：
   - `PostgresReadinessHealthCheck` 探测 `DefaultConnection`；当 `LoggingConnection` 配置了不同于 `DefaultConnection` 的独立连接池时，同步探测日志库连通性（同库时不重复发 `SELECT 1`）。
3. **[Program.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Program.cs)**：
   - `ModuleCatalog.DiscoverCandidateModules(new SystemModule(), new LoggingModule())`。

---

## 3. 测试、守卫与文档同步清单

1. **架构守卫测试（[ArchitectureGuardTests.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/tests/Chakra.Tests.Architecture/ArchitectureGuardTests.cs)）**：
   - 验证合并后全部 11 项架构红线继续 100% 通过（`BuildingBlocks.Core` 纯净、Controller 不绕过 MediatR、模块实现不互引、所有实现模块均已挂载在 `ApiHost`）。
2. **单元测试（`Chakra.Tests.Unit`）**：
   - 合并更新 `PlatformAndLoggingTests.cs`、`IdentityModuleTests.cs`、`SaveChangesPipelineTests.cs`、`ModuleCatalogTests.cs` 对应命名空间与 `SystemDbContext`；
   - **新增多连接回退单测**：验证 `LoggingConnection` 留空 / 相同 / 不同三种配置下 `NpgsqlDataSourceRegistry` 与 `IDbConnectionFactory` 的复用与隔离行为。
3. **集成测试（`Chakra.Tests.Integration`）**：
   - 更新 `EndToEndPostgresTests.cs` 中的表名检查（`platform.outbox_messages` → `system.outbox_messages`）与路由/模型引用。
4. **权威文档同步**：
   - 更新根目录 [AGENTS.md](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/AGENTS.md) 与 [docs/chakracore.md](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/docs/chakracore.md) 中的模块拓扑说明，确保文档与代码 100% 一致（SSOT）。

---

## 4. 实施前确认项

在动手修改代码前，请确认以下 **2 个细节**（如无特殊意见，将按括号内默认项执行）：
1. **对外 API 路由是否保持不变**？（默认：**保持现有 `/api/auth/**`、`/api/admin/identity/**`、`/api/admin/platform/configs` 不变**，还是顺便把配置路由也改为 `/api/admin/system/configs`？）
2. **表 Schema 命名**：合并进 `SystemDbContext` 后，表全部放到统一的 `system` Schema（默认推荐：`system.users`、`system.system_configs`、`system.outbox_messages`），还是依然保留 `identity.*` + `platform.*` 两套 Schema 映射？
