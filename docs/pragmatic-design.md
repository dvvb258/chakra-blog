# ChakraCore 2.0 务实演进与轻量化改造设计

> 本文档面向当前仓库的真实业务背景（**以客户侧私有化独立部署为主、存在多业务共用同库、部分客户只用单模块、部分客户混用多模块并需要统一用户与审计日志**），给出一份**不推倒重来、保留高价值底座、大幅降低业务开发摩擦**的改造设计方案，供评审确认后再实施。

---

## 1. 设计背景与定位修正

### 1.1 我们真正要解决的问题
对照目前仓库 [chakra_api](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api) 的现状与实际交付模式，矛盾点不在于“模块化本身”，而在于**“用准微服务级别的隔离成本，去写同库同进程的私有化管理后台”**：

1. **物理架构其实已经是“单物理库”**：[ServiceCollectionExtensions.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Extensions/ServiceCollectionExtensions.cs) 中已经通过同一个 `ConnectionStrings:DefaultConnection` 构建了共享的 `NpgsqlDataSource`，各模块只是通过 PostgreSQL `schema` 与各自的 `ModuleDbContext` 做逻辑隔离。**完全不需要也不应该拆成“一模块一物理库”**——单物理库 + 多 Schema 既保留了客户按需裁剪表结构的能力，又把私有化运维和备份降到最低成本。
2. **已经跑通的高价值资产必须保留**：`BuildingBlocks` 提供的 `Result<T>` 双轨错误、`TimeProvider` 统一 UTC、雪花 ID、`AuditableEntityInterceptor`、`[RequirePermission]` 动态鉴权、`AuditLogBehavior` 审计队列、`GlobalExceptionHandler` 以及 `Identity / Logging / Platform` 核心模块已经完成且测试齐备，推倒重回纯 Equinox 属于负优化。
3. **多系统同库 + 静默跳转痛点适合收编成 Modular Monolith**：把原本独立部署但共用同一数据库、靠 URL 静默跳转串联的业务，收口到同一个 `Chakra.ApiHost` 进程中，可以一次性消灭跳转验签、多套登录态和重复的用户/日志同步代码。
4. **体感沉重的真正来源**：如果每个业务模块都必须建 `.Contracts`、强制通过 Outbox 异步通信、严禁跨 Schema 只读关联、且内部强套多层 DDD 模板，开发单个 CRUD 业务的摩擦会成倍放大。

### 1.2 总体改造方针：**三保留、三减负**

| 维度 | 保留（继续作为工程基线） | 减负（取消过度仪式感） |
| :--- | :--- | :--- |
| **技术底座** | `BuildingBlocks` 四层底座、`AGENTS.md` 中的注释/警告/许可证底线 | 不再拆出新的基础设施模块，所有横切能力统一沉淀在现有底座 |
| **核心内核** | 保留现有已落地的 `Platform` + `Logging` + `Identity`（不再推翻合并迁移历史） | 业务开发时将这三者视为**一个整体内核黑盒**，不再新增底座间的隔离契约 |
| **业务模块** | 单模块独占一个 Schema、写操作归属各自 `DbContext`、独立 `ModuleMigrator` | **取消强制 `.Contracts` 项目**；模块内回归 Equinox 风格极简写法；同库只读查询允许跨 Schema 联表/视图 |
| **通信机制** | 保留已建好的 `OutboxSaveChangesInterceptor` 与后台处理器引擎 | **取消“跨模块必须走 Outbox”约束**：同进程优先同步接口调用或同事务协作，仅外部副作用/解耦通知才用 Outbox |
| **交付裁剪** | 保留 `IChakraModule` 统一装配机制 | 增加**编译期裁剪 + 运行时启停**双层控制，适配“单模块客户”和“多模块客户”私有化交付 |

---

## 2. 现有代码对照与四个核心改造点

### 改造一：稳住现有三核心模块，停止“基础设施内部继续拆分”

目前 [Program.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Program.cs#L76-L82) 硬编码注册了三个核心模块：
- `PlatformModule`（Order = 10，Schema = `platform`）
- `LoggingModule`（Order = 20，Schema = `logging`）
- `IdentityModule`（Order = 30，Schema = `identity`）

**为什么建议“不强行合并代码，只在规则上收口”？**
- 这三个模块的代码、EF Core Migration 和单元测试/集成测试均已落地，强行合并成一个 `SystemModule` 需要重写迁移脚本、合并 `DbContext` 和调整大量测试，投入产出比低。
- **更务实的做法**：
  1. 冻结这三个模块的定位——它们共同构成“**不可拆卸的系统内核**”，[ModuleCompositionValidator.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Extensions/ModuleCompositionValidator.cs) 继续保证核心底座启动完整性。
  2. 如果多个业务模块之间除了“用户/日志”外，还高度共用**公共业务主数据**（如客户档案、门店/组织、基础商品、通用字典），**不要塞进某一个业务模块再用事件同步**，而是只允许新增一个共享底层模块（如 `Modules.MasterData`）或归入 `Platform`，供所有业务模块只读引用。

---

### 改造二：业务模块极简化（模块间守边界，模块内像 Equinox）

以后新增业务模块（例如 `Order`、`Crm`、`Cms`）时，**不要套用复杂的多层拆包模板**，统一采用“**单项目 + Feature 切片**”结构：

#### 1. 项目形态：默认只建 1 个 `.csproj`
```text
src/Modules/<Biz>/
└── Chakra.Modules.<Biz>/
    ├── <Biz>Module.cs                  # 实现 IWebChakraModule，Order >= 100，Schema = <biz>
    ├── Domain/                         # 实体、值对象、领域规则（无复杂 DDD 分层时直接写精简实体）
    ├── Features/                       # 按用例垂直切片（替代冗长的 Application/DTO/Validator 分散目录）
    │   └── Orders/
    │       ├── CreateOrder.cs          # Command + Validator + Handler 放同一文件或紧邻目录
    │       └── GetOrderList.cs         # Query + Dapper/EF 只读投影
    ├── Infrastructure/
    │   ├── Persistence/                # <Biz>DbContext + Migrations + EntityConfigurations
    │   └── Seeding/                    # PermissionProvider + MenuSeedProvider + DataSeeder
    └── Controllers/                    # 极薄 API 控制器，直接 Send MediatR
```

#### 2. 两条务实放宽规则
1. **`.Contracts` 按需创建，默认不建**：
   - 仅当模块 B 真的需要调用模块 A 的业务写能力或强类型契约时，才抽 `Chakra.Modules.<Biz>.Contracts`。
   - 仅仅为了查用户昵称、读取系统配置，直接注入已有的 `IUserLookupService` / `IConfigReader` 即可；不需要为每个新模块预先建一个空的 `.Contracts` 项目。
2. **守住“写隔离”，放开“只读联表”**：
   - **硬红线（不退让）**：模块 A 的 `DbContext` / Dapper 严禁 `INSERT/UPDATE/DELETE` 模块 B Schema 下的表；所有写入必须通过目标模块自身暴露的应用服务或接口完成。
   - **务实放宽（同库红利）**：在**同一个 PostgreSQL 实例、单库部署**的前提下，报表统计、后台列表查询（如订单列表直接 `LEFT JOIN identity.users` 查创建人姓名，或跨模块只读视图 `JOIN`）允许通过 Dapper 只读 SQL 完成，不再要求为了显示一个用户名而冗余字段并维护 Outbox 同步。

#### 3. Outbox 降级为“按需工具”，而非“默认通信通道”
- 保留现有的 [OutboxSaveChangesInterceptor.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Data/Interceptors/OutboxSaveChangesInterceptor.cs) 与 `Platform` 中的处理器（零维护成本，保留即可）。
- 明确使用边界：
  - **同进程同库内协同**（如“审批通过后同步更新业务单状态”）：优先注入模块接口同步执行；若极少数场景需要跨 `ModuleDbContext` 的强原子事务，注意当前 `AddPostgresModuleDbContext` 使用的是各自从 `NpgsqlDataSource` 获取的连接，**不能直接把 ContextA 的事务丢给 `ContextB.Database.UseTransaction(...)`**，届时需在 `BuildingBlocks.Data` 补一个共享 `DbConnection` 的事务协调器即可。
  - **异步最终一致性场景**（如“发邮件/短信、推外部 Webhook、触发耗时异步任务、允许主业务先成功再重试”）：才定义 `[EventName("...")]` 的 `IIntegrationEvent` 写入 Outbox。

#### 4. 为“将来万一拆库”预留的 3 条低成本红线
不需要现在上分布式事务，只要在单库开发期守住以下三条低成本约束，未来随时可拆：
1. **禁止跨 Schema 建数据库物理外键（FK）**：只保留逻辑外键字段（如 `user_id`、`customer_id`）及索引，不在数据库层锁死跨模块引用。
2. **写操作严禁跨模块直连表**：模块 A 修改模块 B 数据只能调用模块 B 的服务接口，未来拆库只需替换该接口实现。
3. **跨模块只读查询收口在查询层**：Dapper 跨 Schema `JOIN` 只用于列表/报表只读投影，不混入写命令或领域实体逻辑。

---

### 改造三：私有化交付的“按需裁剪 + 模块启停”机制（已落地基础能力）

目前已在底座和宿主层落地以下基础拼装能力，新增业务模块时无需再手动改 `Program.cs` 写死数组：

1. **核心模块保护（[IChakraModule.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Core/Abstractions/IChakraModule.cs)）**：
   - 新增 `bool IsCore => false;` 标记，`PlatformModule`、`LoggingModule`、`IdentityModule` 声明为 `true`，确保系统内核永不被配置意外禁用。
2. **编译期裁剪与自动发现（[Chakra.ApiHost.csproj](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Chakra.ApiHost.csproj)、[ModuleCatalog.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Extensions/ModuleCatalog.cs)）**：
   - `Chakra.ApiHost.csproj` 预置 `<EnabledModules>` 属性钩子，未来引入业务模块时按 `Condition="'$(EnabledModules)' == 'All' Or $(EnabledModules.Contains('Order'))"` 引用即可，发布命令 `dotnet publish -p:EnabledModules=Order` 时不会把未购模块 DLL 打包给客户；
   - `ModuleCatalog.DiscoverCandidateModules(...)` 自动扫描当前运行目录下的 `Chakra.Modules.*.dll`（跳过 `.Contracts.dll`）发现模块，不再需要维护 `#if` 条件编译代码。
3. **运行时模块开关（[ModulesOptions.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Configuration/ModulesOptions.cs)）**：
   - 支持通过 `appsettings.json` 的 `Modules:Enabled`（或 `Modules:RestrictBusinessModules=true` 进入纯内核模式）过滤可选业务模块；
   - 未启用的模块不注册 DI、不挂载 Controller、不执行 `ModuleMigrator`、不注入权限与菜单种子。
4. **菜单防残留与前端协同（[IModuleCatalog.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/BuildingBlocks/Chakra.BuildingBlocks.Core/Abstractions/IModuleCatalog.cs)、[GetCurrentUserProfile.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Modules/Identity/Chakra.Modules.Identity/Application/Auth/GetCurrentUserProfile.cs)）**：
   - `GetCurrentUserProfileHandler`（`/api/auth/me`）会根据当前已挂载模块的权限集合过滤失效模块菜单（即便库里曾种子过旧菜单且当前登录者为 SuperAdmin 也不会泄漏），并自动裁剪空目录；
   - 同时通过 `CurrentUserProfileDto.ActiveModules` 返回当前激活模块列表，前端主框架据此决定是否隐藏“模块切换器”。

---

### 改造四：已有“同库 + 静默跳转”老系统的渐进收编策略

针对你们手里现有的多个历史系统，**强烈建议不要停下业务去一次性重写所有老系统**，而是分三步平滑收编：

1. **Phase 1：新底座上线 + 统一登录收口（止血）**
   - 把 `ChakraCore 2.0` 作为唯一的用户中心与新业务宿主跑起来；
   - **所有新增主业务**，一律直接作为 `Modules.<NewBiz>` 写进 `ChakraCore 2.0`，不再新开独立项目；
   - 老系统暂不立即重写业务代码，若必须短期共存，先让老系统停掉自建登录逻辑，改为信任新底座签发的统一 JWT（或在同一域名/反代下共用网关鉴权，取消乱七八糟的 URL 传参静默跳转）。
2. **Phase 2：提取公共主数据（定边界）**
   - 盘点目前老系统共用同一数据库里的核心共享表（如客户、员工、部门、商品等），在 `ChakraCore 2.0` 中确定其唯一归属（放入共享底座或独立的 `MasterData` 模块），避免后续新模块继续往老表上乱挂外键。
3. **Phase 3：老业务按收益逐步迁入（消化存量）**
   - 每次某个老系统遇到大改版或高发维护痛点时，按模块为单位迁入 `Chakra.Modules.<LegacyBiz>`，保留兼容迁移或做好历史数据表映射；
   - 迁完一个，下线一个旧进程，最终自然收束到“1 个前端壳 + 1 个后端模块化宿主 + 1 个 PostgreSQL 库”。

---

## 3. 需要同步调整的规范与测试约束

若采纳上述设计，后续实施时仅需对现有仓库规则做小幅调整，依然能保持 `TreatWarningsAsErrors=true` 与架构测试全绿：

1. **调整 [ArchitectureGuardTests.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/tests/Chakra.Tests.Architecture/ArchitectureGuardTests.cs)**：
   - **继续保留**：`BuildingBlocks` 分层纯净检查、Controller 不绕过 MediatR（或简单只读查询允许规范，视你最终偏好）、`ModuleDbContext` 继承与独立连接检查、业务模块不互相直接引用实现项目检查。
   - **明确允许**：业务模块直接引用 `Chakra.Modules.Identity.Contracts`、`Chakra.Modules.Platform.Contracts`，不强制所有业务模块都必须拥有独立的 `.Contracts` 程序集。
2. **调整 [ModuleCompositionValidator.cs](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/chakra_api/src/Host/Chakra.ApiHost/Extensions/ModuleCompositionValidator.cs)**：
   - 当支持运行时模块筛选时，确保 `Platform`、`Logging`、`Identity` 三大核心模块不可被配置文件意外禁用；若未启用任何业务模块，仍应允许 Host 正常作为纯管理内核启动（便于初始化验证和单底座交付）。
3. **更新 [docs/chakracore.md](file:///e:/code/DvvbCode/DvvbCode/chakra-blog/docs/chakracore.md)**：
   - 在架构蓝图中把“强制 `.Contracts` + 强制 Outbox 通信 + 严禁跨 Schema 只读关联”降级为“按场景选用的指导原则”，补充编译期裁剪与 `Modules:Enabled` 装配规范。

---

## 4. 下一步确认清单（供决策）

在动手修改代码前，建议先拍板以下 **3 个具体决策**：

1. **模块裁剪方式**：是否需要同时支持 **MSBuild 编译期裁剪（防客户拿到未购买模块 DLL）** 和 **配置文件运行时启停**，还是前期先只做运行时配置开关？
2. **公共业务主数据**：除了用户/角色/菜单/配置/审计日志外，你们当前多个系统共用的核心表（如客户/组织/商品）是否需要现在就规划一个共享基础模块？
3. **跨模块只读查询尺度**：在业务模块里，写列表/报表时是否接受“写操作严格走 EF + 各自 Schema，复杂跨模块列表查询允许在模块内直接写带 Schema 前缀的 Dapper 只读 `JOIN`”？
