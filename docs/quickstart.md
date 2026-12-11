# ChakraCore 本地运行与联调指南

本文档用于帮助你在本地快速启动 `Chakra.ApiHost`，完成数据库迁移、内置超管初始化、健康检查以及认证/RBAC 接口联调。

---

## 1. 环境要求

- **.NET SDK**：`10.0.100` 及以上（仓库根目录通过 [chakra_api/global.json](../chakra_api/global.json) 配置 `"version": "10.0.100", "rollForward": "latestMajor"`）。
- **Docker / Docker Compose**（推荐）：用于启动 PostgreSQL 17（必选）以及可选的 Redis 7 / Seq。
  - 若不使用 Docker，请确保本机已安装并运行 PostgreSQL，并创建库 `chakracore`。

---

## 2. 启动基础设施（PostgreSQL）

在仓库根目录（`docker-compose.yml` 所在目录）执行：

### 最小启动（仅 PostgreSQL，推荐本地调试）

```powershell
docker compose up -d postgres
```

> 默认连接信息（见 [docker-compose.yml](../docker-compose.yml)）：
> - Host: `localhost` / Port: `5432`
> - Database: `chakracore`
> - Username / Password: `postgres` / `postgres`

### 完整启动（含 Redis 7 + Seq）

```powershell
docker compose --profile full up -d
```

查看容器健康状态：

```powershell
docker compose ps
```

---

## 3. 配置说明（Development 默认已就绪）

本地以 `Development` 环境启动时，会自动加载 [appsettings.Development.json](../chakra_api/src/Host/Chakra.ApiHost/appsettings.Development.json) 与 [launchSettings.json](../chakra_api/src/Host/Chakra.ApiHost/Properties/launchSettings.json)：

| 配置项 | Development 默认值 | 说明 |
| --- | --- | --- |
| `ConnectionStrings:DefaultConnection` | `Host=localhost;Port=5432;Database=chakracore;Username=postgres;Password=postgres;...` | 指向本地 PostgreSQL |
| `Database:AutoMigrate` | `true` | 启动时自动执行 EF 迁移与种子同步 |
| `OpenApi:Enabled` | `true` | 开启 `/openapi/v1.json` 与 Scalar UI |
| `Redis:Enabled` | `false` | 默认使用内存缓存；开启 Redis 时需先启动 `redis` 容器 |
| `JwtSettings:Secret` | 已内置本地测试密钥 | 非 Development 环境会通过 `JwtOptionsValidator` 校验，严禁使用占位符 |
| 监听地址（`ApiHost` profile） | `https://localhost:57059`、`http://localhost:57060` | 见 `launchSettings.json` |

### 默认初始化账号（首次建库自动写入）

当 `identity.users` 表为空时，[IdentityDataSeeder](../chakra_api/src/Modules/Identity/Chakra.Modules.Identity/Infrastructure/Seeding/IdentityDataSeeder.cs) 会自动创建内置角色（`super_admin`、`user`）、聚合菜单/权限并创建默认超级管理员：

- **`Development` 环境默认账号**：`admin` / `Chakra@2026!`（仅限本地 `Development` 兜底，可通过 `Identity:SeedAdmin:Username` / `Password` 覆盖）。
- **非 `Development` 环境强约束**：严禁使用模板弱口令，必须显式设置 `Identity:SeedAdmin:Password`（非占位符），或设置 `Identity:SeedAdmin:Enabled=false` 跳过引导账号写入，否则启动与 `--migrate-only` 会直接 fail-fast。

> 如需在非 `Development` 环境启动：
> 1. 必须设置非占位符环境变量 `JwtSettings__Secret`（至少 32 个字符）和真实 `ConnectionStrings__DefaultConnection`。
> 2. 必须配置非占位符 `Identity__SeedAdmin__Password`（或 `Identity__SeedAdmin__Enabled=false`）。
> 3. 默认 `Database:AutoMigrate` 为 `false`，请先运行 `--migrate-only` 完成建表；若开启多副本部署（`Deployment:MultiReplica=true`），必须同时启用 `Redis:Enabled=true`。

---

## 4. 数据库迁移与启动服务

### 4.1 仅执行迁移与种子（可选，建议首次先跑一次验证数据库连接）

```powershell
dotnet run --project chakra_api/src/Host/Chakra.ApiHost -- --migrate-only
```

执行成功后会在 PostgreSQL 中创建 `platform`、`logging`、`identity` 三个 schema 下的全部表及初始种子数据，随后进程自动退出。

### 4.2 启动 API 服务

```powershell
dotnet run --project chakra_api/src/Host/Chakra.ApiHost
```

> 说明：
> - 直接运行 `dotnet run --project ...` 会自动读取 `launchSettings.json` 的 `ApiHost` profile，使用 `Development` 环境，并监听 `http://localhost:57060` 与 `https://localhost:57059`。
> - 若在未启用 `launchSettings.json` 的环境中运行，请加上 `--environment Development` 或自行设置 `ASPNETCORE_ENVIRONMENT=Development`。

---

## 5. 验证服务与打开 API 文档

服务启动后，可在浏览器或命令行访问：

- **存活检查**：`http://localhost:57060/health/live`
- **就绪检查**（校验 PostgreSQL / 可选 Redis 连通性）：`http://localhost:57060/health/ready`
- **OpenAPI 文档 JSON**：`http://localhost:57060/openapi/v1.json`
- **Scalar 交互式接口文档**：`http://localhost:57060/scalar/v1`

---

## 6. 快速接口联调示例（PowerShell）

以下脚本可直接在 PowerShell 中运行，完整验证“公开接口 → 超管登录 → 获取动态菜单与权限 → 刷新 Token → 管理端查询”：

```powershell
$baseUrl = "http://localhost:57060"

# 1. 健康检查
Invoke-RestMethod "$baseUrl/health/ready"

# 2. 匿名查询公开配置
Invoke-RestMethod "$baseUrl/api/platform/configs/public" | ConvertTo-Json -Depth 5

# 3. 超管登录（注意：/api/auth/login 与 /api/auth/refresh 默认限流 10 次/分钟/IP）
$loginBody = @{
    username = "admin"
    password = "Chakra@2026!"
} | ConvertTo-Json

$loginResp = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/auth/login" -ContentType "application/json" -Body $loginBody
$accessToken = $loginResp.data.accessToken
$refreshToken = $loginResp.data.refreshToken
$headers = @{ Authorization = "Bearer $accessToken" }

# 4. 查询当前登录用户资料、权限与动态菜单树
Invoke-RestMethod -Uri "$baseUrl/api/auth/me" -Headers $headers | ConvertTo-Json -Depth 8

# 5. 查询管理端核心接口（需要认证与权限）
Invoke-RestMethod -Uri "$baseUrl/api/admin/identity/permissions" -Headers $headers | ConvertTo-Json -Depth 5
Invoke-RestMethod -Uri "$baseUrl/api/admin/identity/users" -Headers $headers | ConvertTo-Json -Depth 5
Invoke-RestMethod -Uri "$baseUrl/api/admin/identity/roles" -Headers $headers | ConvertTo-Json -Depth 5
Invoke-RestMethod -Uri "$baseUrl/api/admin/identity/menus" -Headers $headers | ConvertTo-Json -Depth 6
Invoke-RestMethod -Uri "$baseUrl/api/admin/logging/audit-logs" -Headers $headers | ConvertTo-Json -Depth 5

# 6. 刷新 Token（旧 RefreshToken 会被轮转吊销；重复使用旧 Token 会触发整条家族吊销）
$refreshBody = @{ refreshToken = $refreshToken } | ConvertTo-Json
$refreshResp = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/auth/refresh" -ContentType "application/json" -Body $refreshBody
$newAccessToken = $refreshResp.data.accessToken

# 7. 退出登录
Invoke-RestMethod -Method Post -Uri "$baseUrl/api/auth/logout" -Headers @{ Authorization = "Bearer $newAccessToken" } -ContentType "application/json" -Body "{}"
```

### 如需启用 Redis 缓存测试

1. 启动完整容器组：`docker compose --profile full up -d`
2. 命令行覆盖开启 Redis：
   ```powershell
   dotnet run --project chakra_api/src/Host/Chakra.ApiHost -- --Redis:Enabled=true
   ```

---

## 7. 构建与测试

```powershell
# 全解决方案编译（开启 TreatWarningsAsErrors 与 StyleCop 检查）
dotnet build chakra_api/ChakraCore.slnx

# 运行架构守卫测试与单元测试
dotnet test chakra_api/ChakraCore.slnx
```

---

## 8. 常见问题排查

1. **启动报 PostgreSQL 连接失败**：确认 `docker compose up -d postgres` 已处于 `healthy` 状态，且本机 `5432` 端口未被其他 PostgreSQL 实例占用。
2. **非 Development 环境启动报 `JwtSettings:Secret` 或 `Identity:SeedAdmin:Password` 验证失败**：生产环境禁止使用占位符或开发默认密码，请通过环境变量传入真实密钥与初始管理员密码。
3. **Docker 镜像构建**：`chakra_api/Dockerfile` 已包含所有模块与契约项目，可在 `chakra_api` 目录下直接执行 `docker build -t chakracore-api .`。
