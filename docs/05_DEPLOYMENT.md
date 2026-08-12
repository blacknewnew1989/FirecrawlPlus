# 05 — 部署设计

## 1. 目标

面向 Ubuntu/macOS + Docker Compose `2.24.4+`，实现：

```bash
cp .env.example .env
./scripts/up.sh
```

即可启动系统。

## 2. Firecrawl 获取方式

不得把整个 Firecrawl 仓库提交进本项目。

`./scripts/bootstrap-firecrawl.sh` 负责：

1. 检查 git、docker、docker compose。
2. 创建 `.vendor`。
3. 克隆 `https://github.com/firecrawl/firecrawl.git` 到 `.vendor/firecrawl`。
4. 检出精确 Tag `v2.11.162`。
5. 若目录已存在，验证当前 Tag；不一致时给出明确错误或安全切换。
6. 创建 Firecrawl `.env`，但不得覆盖用户已有配置。
7. 创建共享网络 `crawler-console-net`。

`.vendor/` 必须写入 `.gitignore`。

## 3. 环境变量

根目录 `.env.example` 由 `contracts/env.example` 演化生成，至少包含：

```env
APP_PORT=8088
FIRECRAWL_VERSION=v2.11.162
FIRECRAWL_BASE_URL=http://firecrawl-api:3002
FIRECRAWL_HOST_PORT=127.0.0.1:3002
FIRECRAWL_DOH_SUBNET=172.30.53.0/24
FIRECRAWL_DOH_PROXY_IP=172.30.53.53
FIRECRAWL_DOH_UPSTREAM=https://dns.google/dns-query
FIRECRAWL_DOH_BOOTSTRAP=https://8.8.8.8/dns-query
POSTGRES_USER=postgres
POSTGRES_PASSWORD=change-me-to-a-long-random-password
POSTGRES_DB=postgres
CRAWL_CONCURRENT_REQUESTS=3
MAX_CONCURRENT_JOBS=2
BROWSER_POOL_SIZE=3
NUM_WORKERS_PER_QUEUE=4
BLOCK_MEDIA=true
LOGGING_LEVEL=info
ALLOW_PRIVATE_NETWORK=false
MAX_CRAWL_PAGES=500
MAX_CRAWL_DEPTH=5
MAX_CRAWL_CONCURRENCY=5
```

`up.sh` 必须拒绝空值、`postgres`、示例占位值和少于 24 个字符的数据库口令。首次缺少 `.env` 时只以 `0600` 创建模板并停止，要求用户先设置随机值；后续启动会安全收紧文件权限，但绝不回显或自动覆盖口令。可用 `openssl rand -base64 36` 生成候选值。

## 4. Compose 结构

### Firecrawl

使用：

```bash
docker compose \
  --env-file ../../.env \
  -f docker-compose.yaml \
  -f ../../infra/firecrawl.override.yml \
  up --build -d
```

实际相对路径由脚本正确计算，不能要求用户先 `cd` 到固定目录。

`firecrawl.override.yml` 负责：

- 将 `api` 加入外部网络 `crawler-console-net`。
- 设置网络别名 `firecrawl-api`。
- 用 `api.ports: !reset []` 取消上游 Compose 对 Firecrawl API 的宿主机直接发布。
- 增加 `firecrawl-debug-proxy`，只把该代理发布到 `127.0.0.1:3002`。
- 增加固定 digest、无宿主机端口的 `firecrawl-doh-proxy`；`api` 和 `playwright-service` 只使用其专用网络固定 IP 解析外部域名，避免普通 DNS 53 被阻断或改写。
- DoH bridge 使用只读文件系统、`no-new-privileges` 和空 capabilities；`ALLOW_LOCAL_WEBHOOKS=false` 及 Firecrawl 私网地址检查保持开启。
- 让调试代理通过 Docker DNS `127.0.0.11`（`valid=5s`）和变量 `proxy_pass` 动态解析 `api`，避免连续启动时缓存已 Recreate 容器的旧 IP。
- 不修改 Firecrawl 业务代码。
- 从已验证且干净的 `v2.11.162` checkout 注入实际 `GIT_SHA`，构建后核对 `/app/BUILD_SHA`、`FIRECRAWL_BUILD_SHA` 和 checkout commit 一致。
- 覆盖 `foundationdb-init` 为严格幂等命令：只接受成功或已确认的“Database already exists”原文，其他错误继续非零；`up.sh` 等待并要求该一次性容器为 `Exited (0)`。

因为安全覆盖使用 Compose `!reset`，`scripts/up.sh` 会拒绝低于 `2.24.4` 的 Docker Compose。

宿主机 `127.0.0.1:3002` 仅用于 CLI 调试。代理要求 `Host: 127.0.0.1`、`X-Crawler-Console-Debug: 1`，拒绝 `OPTIONS`、任何浏览器 `Origin`/Fetch Metadata 请求，并移除上游 CORS 头。例如：

```bash
curl --fail \
  --header 'X-Crawler-Console-Debug: 1' \
  http://127.0.0.1:3002/v0/health/readiness
```

不带标头返回 403 是预期结果。该标头是浏览器阻断机制的一部分，不是身份凭据；因此代理必须继续只绑定回环地址。连续启动可靠性验收应覆盖“代理保持 Running、`api` 被 Recreate”的真实场景，并要求 readiness 和全栈启动仍通过。

### 应用

`infra/docker-compose.app.yml` 至少包含：

- `backend`
- `frontend`
- 内部网络 `app-net`
- 外部网络 `crawler-console-net`

Frontend：

```text
${APP_PORT:-8088}:80
```

Backend：

- 不映射宿主机端口。
- 加入两个网络。
- healthcheck 调用自身 `/api/health/live` 或等效轻量接口。

## 5. 脚本职责

### `scripts/up.sh`

- 校验环境。
- 校验 Docker Compose 不低于 `2.24.4`。
- 确保 `.env` 存在；无则从 `.env.example` 复制。
- 调用 bootstrap。
- 启动 Firecrawl。
- 等待 readiness，带最大等待次数。
- 核对 `api`、`playwright-service` 实际只使用配置的 DoH bridge，并执行真实公网域名解析探针。
- 构建并启动应用。
- 输出访问地址和诊断命令。

### `scripts/down.sh`

- 停止应用。
- 停止 Firecrawl。
- 默认不删除 volumes、镜像或 `.vendor`。
- 可提供 `--purge`，但必须清楚说明会删除本地数据；P0 可不实现。

### `scripts/logs.sh`

支持：

```bash
./scripts/logs.sh
./scripts/logs.sh app
./scripts/logs.sh firecrawl
```

### `scripts/smoke-test.sh`

依次验证：

1. Backend live。
2. Firecrawl readiness。
3. `POST /api/scrape` 默认抓取 `https://example.com`，Markdown 非空。
4. `POST /api/map` 默认抓取 `https://docs.firecrawl.dev`，必须返回非空 links，且 `count` 与数组长度一致。
5. 对 `https://docs.firecrawl.dev` 创建显式 `limit=10`、深度 1、并发 2 的 Crawl，必须轮询到 `completed`，且返回 1～10 页和非空标准化页面列表。

可通过 `SMOKE_SCRAPE_URL`、`SMOKE_MAP_URL`、`SMOKE_CRAWL_URL` 覆盖默认目标。默认验收不接受 Crawl 失败终态作为通过。

## 6. Nginx

Frontend 容器中的 Nginx：

- `/api/` 代理到 `http://backend:8080`。
- `/` 使用 SPA fallback 到 `index.html`。
- 设置合理的代理超时，Scrape 至少 75 秒。
- 禁止缓存 `/api`。
- 静态 hash 资源长期缓存。
- 不配置登录、basic auth 或 API key。
- Backend 网络不可达、连接超时或上游协议无效时返回统一 `503/BACKEND_UNAVAILABLE` JSON 和 Nginx request ID；Backend 自己返回的 502/503/504 JSON 必须原样保留。

## 7. 本地开发

安全调试代理不是 BFF 主链路，本机 Backend 不应将 `FIRECRAWL_BASE_URL` 指向它。开发 Backend 时，让进程加入 `crawler-console-net` 并使用内网别名 `http://firecrawl-api:3002`。最简单的方式是先启动 Firecrawl，再在 .NET SDK 容器中运行 Backend：

```bash
cp .env.example .env
./scripts/bootstrap-firecrawl.sh
FIRECRAWL_HOST_PORT=127.0.0.1:3002 \
INTERNAL_PORT=3002 \
docker compose \
  --project-directory .vendor/firecrawl \
  --env-file .env \
  -f .vendor/firecrawl/docker-compose.yaml \
  -f infra/firecrawl.override.yml \
  up --build --detach

# 终端 1：在共享网络中启动开发 Backend
docker run --rm \
  --network crawler-console-net \
  --publish 127.0.0.1:5000:5000 \
  --volume "$PWD:/workspace" \
  --workdir /workspace \
  --env ASPNETCORE_URLS=http://+:5000 \
  --env FIRECRAWL_BASE_URL=http://firecrawl-api:3002 \
  mcr.microsoft.com/dotnet/sdk:8.0-bookworm-slim \
  dotnet run --project src/backend

# 终端 2：启动 Vite
npm --prefix src/frontend ci
npm --prefix src/frontend run dev
```

Vite dev server 默认代理 `/api` 到 `http://127.0.0.1:5000`；可用 `VITE_API_PROXY_TARGET` 覆盖。上面的 Firecrawl Compose 命令必须保持调试代理的回环端口绑定。

## 8. 资源配置

MVP 默认较低并发：

```text
CRAWL_CONCURRENT_REQUESTS=3
MAX_CONCURRENT_JOBS=2
BROWSER_POOL_SIZE=3
NUM_WORKERS_PER_QUEUE=4
```

不要在代码里假设服务器具有 GPU。普通抓取不需要 GPU。

## 9. 不做的部署工作

- TLS 证书自动签发。
- 公网域名。
- Kubernetes。
- 高可用。
- 自动扩容。
- 自动备份。
- 用户认证。

README 必须明确：无认证版本只用于本机或可信局域网，不应直接暴露公网。这是部署说明，不要求开发权限模块。
