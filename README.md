# Local Web Data Console

Local Web Data Console 是一个可本地部署的 Firecrawl 网页数据控制台。浏览器只访问本项目的 Backend；Backend 再访问固定为 `v2.11.162` 的 Firecrawl。页面打开即用，不需要账号。

当前 MVP 提供：

- 单页 Scrape：查看安全 Markdown 预览、Markdown/HTML 原文和链接，复制 Markdown，下载 MD/JSON。
- 站点 Map：获取、筛选、复制 URL，并下载 JSON。
- 小规模 Crawl：设置页数、深度、并发和路径规则，轮询进度并下载 JSON。
- 最近记录：当前浏览器最多保存 30 条操作摘要，不保存完整 Markdown 或 HTML。
- 健康状态：区分 Web UI、Backend 和 Firecrawl 状态。

## 重要安全说明

本版本**没有任何登录、认证、授权、用户隔离或 API Key 管理**。默认 Compose 将 UI 发布到宿主机的 `8088` 端口，是否能被局域网或公网访问取决于宿主机网络和防火墙。只应在本机或可信局域网使用，不要把端口直接暴露到公网。

Backend 始终拒绝回环、私网、链路本地、保留地址、云元数据地址和带用户名密码的 URL。`ALLOW_PRIVATE_NETWORK` 必须保持 `false`，启动脚本和 Backend 都会拒绝把它设为 `true`。

Firecrawl 上游 `api` 容器不再直接发布宿主机端口。`127.0.0.1:3002` 由受保护的调试代理提供，仅供本机 CLI 诊断：请求必须携带 `X-Crawler-Console-Debug: 1`，否则返回 403；代理同时拒绝浏览器 `Origin`/Fetch Metadata 请求和 CORS 预检，并移除上游 CORS 响应头。该标头不是密钥，不得用来替代回环绑定，也不得让前端调用 `3002`。代理通过 Docker 内置 DNS 每 5 秒重新解析上游 `api`，因此连续执行 `./scripts/up.sh`、重建 `api` 而复用代理时不会继续使用旧容器 IP。

若系统 DNS 对某个域名的全部答案都落在代理常用的 `198.18.0.0/15` Fake-IP 段，Backend 会通过 `DNS_OVER_HTTPS_BASE_URL`（默认 `https://dns.google/`）复核该域名的 A/AAAA 记录；这会把目标域名发送给该解析器。普通公网 DNS 结果不会触发复核，DoH 失败、返回空结果或包含非公网地址时仍会拒绝请求，`198.18.0.0/15` IP 字面量也始终拒绝。若需替换，请使用兼容 Google JSON `resolve` 响应的 HTTPS 解析器。

Firecrawl 的 `api` 与 `playwright-service` 通过一个不发布宿主机端口的本地 DNS-over-HTTPS bridge 解析公开目标，避免 Docker Desktop、路由器或代理软件改写/阻断普通 DNS 53 流量。默认查询发送到 Google DoH；可通过 `.env` 更换为可信的 RFC 8484 HTTPS 解析器。该设置不会关闭或放宽 Firecrawl 的私网地址检查。若默认 `172.30.53.0/24` 与现有 VPN 或 Docker 网络冲突，请同时修改 `FIRECRAWL_DOH_SUBNET` 与其中的 `FIRECRAWL_DOH_PROXY_IP`。

该项目不提供代理池、验证码绕过、登录态浏览器自动化、云端回退、高可用、自动备份、定时任务或无限规模抓取。目标站的 robots、反爬策略、网络连通性和页面兼容性仍可能导致抓取失败。

## 运行前准备

目标部署环境为安装了 Docker Compose `2.24.4+` 的 Linux/macOS 主机。安全覆盖使用 Compose `!reset` 取消上游 API 的端口发布，旧版本不受支持。需要：

- Git；
- Docker Desktop，或 Docker Engine + Docker Compose `2.24.4+`；
- `curl`；
- `jq`（运行 smoke/E2E 测试时需要）；
- Node.js `20.19+` 或 `22.12+` 及 npm（只在本机运行前端/E2E 测试时需要；推荐 Node.js 22）；
- 可访问 GitHub、容器镜像源和要抓取的公开网站。

首次运行会从 Firecrawl 官方仓库克隆精确标签 `v2.11.162` 到 `.vendor/firecrawl`，并在本机构建多个容器，耗时和资源占用会明显高于普通前端项目。

确认环境：

```bash
git --version
docker version
docker compose version
curl --version
jq --version
```

## 一键启动

在仓库根目录执行：

```bash
cp .env.example .env
```

先编辑 `.env`，将 `POSTGRES_PASSWORD` 改为至少 24 个字符的本机随机值。例如可运行下面的命令生成候选值，再由你写入 `.env`：

```bash
openssl rand -base64 36
```

`.env` 不应提交到 Git。`up.sh` 会把文件权限收紧到仅当前用户可读写，并拒绝空值、`postgres`、示例占位值或少于 24 个字符的口令；错误信息不会回显口令。

然后启动：

```bash
./scripts/up.sh
```

脚本会依次校验环境、准备 Firecrawl、创建共享 Docker 网络、等待 Firecrawl 就绪、构建前后端并等待应用就绪。完成后打开：

<http://localhost:8088>

验证真实主流程：

```bash
./scripts/smoke-test.sh
```

Smoke test 不使用 mock：Scrape 默认请求 `https://example.com`；Map 默认请求 `https://docs.firecrawl.dev` 并要求非空 URL 列表；Crawl 默认对同一公开文档站显式使用 `limit=10`，必须轮询到 `completed`、至少返回 1 页且不超过 10 页。可用 `SMOKE_SCRAPE_URL`、`SMOKE_MAP_URL`、`SMOKE_CRAWL_URL` 替换目标。它用于快速诊断；正式交付仍以连续 API E2E、浏览器 E2E 和冷启动复验为准。

## 日常管理

查看全部日志：

```bash
./scripts/logs.sh
```

只看应用或 Firecrawl 日志：

```bash
./scripts/logs.sh app
./scripts/logs.sh firecrawl
```

持续跟踪日志：

```bash
./scripts/logs.sh all --follow
```

停止服务：

```bash
./scripts/down.sh
```

停止操作会保留 Docker volumes 和 `.vendor/firecrawl`，下次可再次执行 `./scripts/up.sh`。脚本不会删除用户数据、镜像或上游源码目录。

查看容器状态：

```bash
docker compose --project-directory "$PWD" --env-file .env -f infra/docker-compose.app.yml ps
```

## 页面使用

### 单页抓取

1. 打开“单页抓取”，输入公开的 `http://` 或 `https://` URL。
2. 选择 Markdown、HTML、Links；默认请求 Markdown 和 Links。
3. 点击“开始抓取”。
4. 在预览、Markdown、HTML、链接和 Metadata 之间切换。
5. 使用“复制 Markdown”“下载 MD”或“下载 JSON”导出结果。

HTML 永远只作为文本显示，不会注入页面执行。Markdown 未启用原始 HTML，并经过安全清洗。

### 站点 Map

输入站点根 URL，可选搜索关键词和结果上限，点击“获取 URL”。结果支持本地筛选、复制全部 URL 和下载 JSON。Map 只发现上游返回的 URL，不保证覆盖目标站全部页面。

### 整站抓取

输入根 URL，并设置最大页数、最大深度、最大并发及可选路径规则。建议先用 3～10 页验证目标站。创建任务后页面每 2 秒轮询一次；后台标签页会降低轮询频率。任务最终可能为 completed、failed 或 cancelled，失败原因会在页面显示。

### 最近记录

最近记录保存在当前浏览器 `localStorage`，最多 30 条，只包含类型、URL、时间、状态和可选 Crawl job ID。清理浏览器网站数据会删除这些记录；换浏览器或换设备不会同步。

更详细的操作与错误说明见 [用户指南](docs/user-guide/README.md)，验收覆盖见 [测试矩阵](docs/user-guide/TEST_MATRIX.md)。

## 配置

常用变量位于根目录 `.env`：

| 变量 | 默认值 | 说明 |
|---|---:|---|
| `APP_PORT` | `8088` | UI 宿主机端口 |
| `FIRECRAWL_VERSION` | `v2.11.162` | 必须保持精确版本 |
| `FIRECRAWL_HOST_PORT` | `127.0.0.1:3002` | 受保护调试代理的本机绑定；不是浏览器 API |
| `FIRECRAWL_DOH_SUBNET` | `172.30.53.0/24` | DoH bridge 专用 Docker `/24`；冲突时可整体替换 |
| `FIRECRAWL_DOH_PROXY_IP` | `172.30.53.53` | DoH bridge 在上述子网中的固定地址 |
| `FIRECRAWL_DOH_UPSTREAM` | `https://dns.google/dns-query` | Firecrawl 外部域名的 RFC 8484 DoH 上游 |
| `DNS_OVER_HTTPS_BASE_URL` | `https://dns.google/` | 仅代理 Fake-IP 场景使用的 Google JSON 兼容解析器 |
| `POSTGRES_PASSWORD` | 说明性占位值 | 首次启动前必须替换为至少 24 个字符的随机值，否则启动被拒绝 |
| `ALLOW_PRIVATE_NETWORK` | `false` | 必须保持 `false`；MVP 不支持私网目标 |
| `MAX_CRAWL_PAGES` | `500` | Backend Crawl 页数硬上限 |
| `MAX_CRAWL_DEPTH` | `5` | Backend Crawl 深度硬上限 |
| `MAX_CRAWL_CONCURRENCY` | `5` | Backend Crawl 并发硬上限 |
| `FIRECRAWL_READY_TIMEOUT_SECONDS` | `240` | Firecrawl 首次构建/就绪等待时间 |
| `APP_READY_TIMEOUT_SECONDS` | `120` | 应用就绪等待时间 |

修改配置后重新执行 `./scripts/up.sh`。不要提交 `.env`、密码、密钥或代理凭据。

## 开发与测试

### Backend（本机有 .NET 8 SDK）

```bash
dotnet restore src/backend/CrawlerConsole.sln
dotnet build src/backend/CrawlerConsole.sln --no-restore
dotnet test src/backend/CrawlerConsole.sln --no-build
```

### Backend（本机没有 dotnet）

可用官方 .NET 8 SDK 容器执行同一套测试：

```bash
docker run --rm \
  --volume "$PWD:/workspace" \
  --workdir /workspace \
  mcr.microsoft.com/dotnet/sdk:8.0-bookworm-slim \
  dotnet test src/backend/CrawlerConsole.sln --configuration Release
```

### Frontend

```bash
npm --prefix src/frontend ci
npm --prefix src/frontend run lint
npm --prefix src/frontend run test -- --run
npm --prefix src/frontend run build
```

### 部署配置与脚本

```bash
bash -n scripts/*.sh tests/e2e/*.sh
docker compose --project-directory "$PWD" --env-file .env.example -f infra/docker-compose.app.yml config
./scripts/bootstrap-firecrawl.sh
PORT=127.0.0.1:3002 \
FIRECRAWL_HOST_PORT=127.0.0.1:3002 \
INTERNAL_PORT=3002 \
docker compose \
  --project-directory "$PWD/.vendor/firecrawl" \
  --env-file "$PWD/.env.example" \
  -f "$PWD/.vendor/firecrawl/docker-compose.yaml" \
  -f "$PWD/infra/firecrawl.override.yml" \
  config
```

### 真实 API E2E

先执行 `./scripts/up.sh`，再连续运行三次：

```bash
for run_number in 1 2 3; do
  ./tests/e2e/api-e2e.sh
done
```

该脚本额外验证私网 URL 拒绝、404/405/413/415 统一 JSON、Crawl 上限，以及真实 Scrape/Map/Crawl。默认 Map/Crawl 目标为 `https://docs.firecrawl.dev`，Map 必须非空，Crawl 显式使用 `limit=10` 且必须成功完成并返回页面。仅在诊断特定目标站的可移植性时，才可显式设置 `E2E_REQUIRE_CRAWL_COMPLETED=false` 接受带可读原因的失败终态；该降级不能作为 PRD 完成证据。

### 浏览器 E2E

```bash
npm --prefix tests/e2e ci
npm --prefix tests/e2e exec -- playwright install chromium
npm --prefix tests/e2e test
```

正式浏览器验收必须分别使用已安装的 Google Chrome 和 Microsoft Edge 稳定版：

```bash
PW_CHANNEL=chrome npm --prefix tests/e2e test
PW_CHANNEL=msedge npm --prefix tests/e2e test
```

若缺少 Edge，可按 Playwright 官方方式执行 `npm --prefix tests/e2e exec -- playwright install msedge`；不能用 Chromium 结果代替原生 Edge。

## 常见故障

### Docker daemon 未启动

`./scripts/up.sh` 会直接提示 Docker 不可用。启动 Docker Desktop 或 Docker Engine 后，确认 `docker info` 成功再重试。

### 8088 或 3002 端口被占用

检查占用并停止冲突服务，或在 `.env` 修改 `APP_PORT`。调试代理绑定如需修改，应继续保持 `FIRECRAWL_HOST_PORT=127.0.0.1:<端口>`；不要把它改为 `0.0.0.0`。

直接检查调试代理时使用：

```bash
curl --fail \
  --header 'X-Crawler-Console-Debug: 1' \
  http://127.0.0.1:3002/v0/health/readiness
```

不带该标头返回 403 是预期的安全行为。产品主流程应始终通过 `http://localhost:8088/api` 验证。

### 首次启动 Firecrawl 超时

首次构建需要拉取镜像并编译 Firecrawl。先查看：

```bash
./scripts/logs.sh firecrawl
```

网络或机器较慢时，可在 `.env` 增大 `FIRECRAWL_READY_TIMEOUT_SECONDS` 后重试。不要删除 `.vendor/firecrawl` 中的上游源码来“修复”普通超时。

### 页面显示 Backend 不可用

检查应用容器和日志：

```bash
docker compose --project-directory "$PWD" --env-file .env -f infra/docker-compose.app.yml ps
./scripts/logs.sh app
curl --fail http://127.0.0.1:${APP_PORT:-8088}/api/health/live
```

### Backend 可用但 Firecrawl 不可用

执行 `./scripts/logs.sh firecrawl`，重点检查 api、playwright-service、Redis、RabbitMQ 和 Postgres 容器。`/api/health` 返回 HTTP 200 并在 `data.firecrawl` 中报告 `unavailable`，这是健康状态而不是假成功抓取。

### URL 被拒绝

如果页面显示“该网址不可抓取”，请确认目标是公开 `http/https` 地址，不是 localhost、私网 IP、云元数据地址、保留地址、非标准端口或带用户名密码的 URL。MVP 不支持通过配置放开内部地址。

使用 Fake-IP 代理时，如果日志显示 DNS-over-HTTPS 复核失败，先检查主机/容器能否访问 `https://dns.google`；复核失败会安全拒绝，而不会放行合成地址。

### 目标站抓取失败或超时

目标站可能限制自动访问，或 Firecrawl 无法解析页面。先尝试 `https://example.com` 区分本地栈故障和目标站限制，再根据页面 Trace ID 查应用日志。不要把目标站拒绝误判成登录/权限问题。

## 项目边界与文档

- [产品需求](docs/01_PRD.md)
- [架构设计](docs/02_ARCHITECTURE.md)
- [API 契约](contracts/openapi.yaml)
- [部署设计](docs/05_DEPLOYMENT.md)
- [测试与验收](docs/06_TEST_AND_ACCEPTANCE.md)
- [正式交付阻断缺陷修复 PRD](docs/09_BUG_FIX_PRD.md)
- [PRD 可追溯矩阵](docs/PRD_TRACEABILITY.md)
- [用户指南](docs/user-guide/README.md)
- [测试矩阵](docs/user-guide/TEST_MATRIX.md)
