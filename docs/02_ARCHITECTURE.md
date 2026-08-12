# 02 — 架构与技术设计

## 1. 总体架构

```text
Browser
  │  http://localhost:8088
  ▼
Frontend Container (Nginx + React static files)
  ├── /             -> React SPA
  └── /api/*        -> proxy to backend:8080
                         │
                         ▼
                  ASP.NET Core 8 BFF
                  - request validation
                  - URL safety check
                  - Firecrawl adapter
                  - normalized response
                         │
                         ▼
             http://firecrawl-api:3002
                         │
                         ▼
              Firecrawl v2.11.162 stack
       API/worker + Playwright + Redis + RabbitMQ + PostgreSQL

Host CLI (optional diagnostics only)
  │  127.0.0.1:3002 + X-Crawler-Console-Debug: 1
  ▼
Protected debug proxy ──backend network──> Firecrawl API
```

Firecrawl 上游 API 本身不发布宿主机端口。生产主链路是 Browser → 同源 `/api` → BFF → Docker 内网 Firecrawl；右侧调试代理不在浏览器主链路中。

## 2. 设计原则

1. **Firecrawl 是引擎，BFF 是稳定边界。**
2. **前端不感知 Firecrawl 的字段大小写和内部错误格式。**
3. **不建设第二套任务队列。** Crawl job 由 Firecrawl 管理。
4. **不建设应用数据库。** 页面最近记录放 localStorage。
5. **不修改 Firecrawl 源码。** 使用固定 Tag、环境变量和 Compose override。
6. **单体前端 + 单体 BFF。** 不做微服务。

## 3. 目标代码目录

```text
src/
├── backend/
│   ├── CrawlerConsole.Api.csproj
│   ├── Program.cs
│   ├── Contracts/
│   ├── Endpoints/
│   ├── Firecrawl/
│   │   ├── FirecrawlClient.cs
│   │   ├── FirecrawlOptions.cs
│   │   ├── FirecrawlDtos.cs
│   │   └── IFirecrawlClient.cs
│   ├── Safety/
│   │   ├── UrlSafetyValidator.cs
│   │   └── IpAddressRules.cs
│   ├── Errors/
│   └── Dockerfile
└── frontend/
    ├── src/
    │   ├── api/
    │   ├── components/
    │   ├── features/scrape/
    │   ├── features/map/
    │   ├── features/crawl/
    │   ├── features/history/
    │   ├── hooks/
    │   ├── utils/
    │   └── App.tsx
    ├── nginx.conf
    └── Dockerfile
infra/
├── docker-compose.app.yml
├── firecrawl.override.yml
└── firecrawl-debug-proxy.conf
scripts/
├── bootstrap-firecrawl.sh
├── up.sh
├── down.sh
├── logs.sh
└── smoke-test.sh
tests/
└── e2e/
```

## 4. Backend 结构

采用 Minimal API，不引入 Controller 层、MediatR、Repository 或数据库。

建议模块：

- `Endpoints/HealthEndpoints.cs`
- `Endpoints/ScrapeEndpoints.cs`
- `Endpoints/MapEndpoints.cs`
- `Endpoints/CrawlEndpoints.cs`
- `Firecrawl/FirecrawlClient.cs`
- `Safety/UrlSafetyValidator.cs`
- `Errors/ApiExceptionHandler.cs`

核心接口：

```csharp
public interface IFirecrawlClient
{
    Task<ScrapeResult> ScrapeAsync(ScrapeRequest request, CancellationToken ct);
    Task<MapResult> MapAsync(MapRequest request, CancellationToken ct);
    Task<CrawlStartResult> StartCrawlAsync(CrawlStartRequest request, CancellationToken ct);
    Task<CrawlStatusResult> GetCrawlStatusAsync(string id, CancellationToken ct);
    Task<bool> IsReadyAsync(CancellationToken ct);
}
```

使用 `IHttpClientFactory` 注册 typed client。基础地址来自：

```text
FIRECRAWL_BASE_URL=http://firecrawl-api:3002
```

MVP 中 Firecrawl 关闭数据库认证，因此 BFF 不需要发送 API Key。

Firecrawl typed client 的 primary handler 必须显式设置 `AllowAutoRedirect=false`。Scrape、Map、Crawl 创建和状态查询收到任何 3xx 时直接返回统一 `UPSTREAM_INVALID_RESPONSE`，不读取或转发 `Location`、上游正文和堆栈。

## 5. URL 安全校验

### 允许

- `http://`、`https://`。
- 公网域名和公网 IP。
- 80、443，以及在配置中显式允许的端口；MVP 可直接只允许 80/443。

### 拒绝

- `file:`、`ftp:`、`data:`、`javascript:` 等 scheme。
- URL 中的用户名和密码。
- `localhost`、`.localhost`、`.local`。
- IPv4/IPv6 回环。
- RFC1918 私网。
- 链路本地、组播、广播、未指定和保留地址。
- `169.254.169.254` 等云元数据地址。

实现要求：

1. 解析 URL。
2. DNS 解析目标主机。
3. 任意解析结果命中禁止范围则拒绝。
4. 结果缓存时间要短，或不缓存，避免错误长期保留。
5. 错误返回 `URL_NOT_ALLOWED`。

系统 DNS、Fake-IP 判断和必要的 A/AAAA DoH 复核共享同一个默认 5 秒总时限。系统 resolver 即使忽略取消令牌，请求也必须通过应用侧等待截止时间有界退出；无法在时限内确认公网地址时失败关闭，且不调用 Firecrawl。

这是唯一需要认真实现的安全边界，不扩展为用户权限系统。

## 6. Frontend 架构

不使用复杂全局状态。建议：

- React hooks 管理表单和结果。
- TanStack Query 可用于 health/status polling；若不引入也可使用简单 hooks。
- `localStorage` 保存最近记录和表单偏好。
- `react-markdown` + `rehype-sanitize` 渲染 Markdown。
- HTML 只在 `<pre><code>` 中作为文本展示。

API 基础路径固定为 `/api`，不从浏览器直接访问 3002。

## 7. Docker 网络

创建一个外部共享网络：

```text
crawler-console-net
```

Firecrawl Compose override 将 `api` 服务连接到该网络，并设置别名：

```text
firecrawl-api
```

应用 Compose：

- Backend 同时加入 `crawler-console-net` 和内部 `app-net`。
- Frontend 只加入 `app-net`。
- Backend 不需要映射宿主机端口。
- Frontend 映射 `8088:80`。
- Firecrawl 上游 `api` 的 `ports` 由 override 用 `!reset []` 取消；这要求 Docker Compose `2.24.4+`。
- `firecrawl-debug-proxy` 加入 Firecrawl `backend` 网络，通过 `.env` 把 `127.0.0.1:3002` 发布给宿主机。
- 调试代理只接受 Host `127.0.0.1`、不带浏览器 Origin/Fetch Metadata 且携带 `X-Crawler-Console-Debug: 1` 的 CLI 请求；`OPTIONS` 和其他请求返回 403，上游 CORS 头不向宿主机转发。
- 调试代理使用 Docker 内置 DNS `127.0.0.11`（缓存有效期 5 秒）和变量形式的反向代理目标动态解析 `api`，保证代理复用而 `api` Recreate 后仍能连接新容器。

## 8. Firecrawl 接入边界

本版本只依赖默认自托管栈中应支持的：

- `/v2/scrape`
- `/v2/map`
- `/v2/crawl`
- `/v2/crawl/{id}`
- `/v0/health/readiness`

不把以下能力写成 P0：

- Agent。
- Interact。
- Browser session。
- 页面 actions。
- 截图。
- Fire-engine 高级反爬。

## 9. 配置

Backend：

```text
ASPNETCORE_URLS=http://+:8080
FIRECRAWL_BASE_URL=http://firecrawl-api:3002
FIRECRAWL_REQUEST_TIMEOUT_SECONDS=75
ALLOW_PRIVATE_NETWORK=false
MAX_CRAWL_PAGES=500
MAX_CRAWL_DEPTH=5
MAX_CRAWL_CONCURRENCY=5
```

Frontend/Nginx：

```text
APP_PORT=8088
```

Firecrawl：

```text
USE_DB_AUTHENTICATION=false
POSTGRES_USER=postgres
POSTGRES_PASSWORD=<random>
POSTGRES_DB=postgres
INTERNAL_PORT=3002
FIRECRAWL_HOST_PORT=127.0.0.1:3002
CRAWL_CONCURRENT_REQUESTS=3
MAX_CONCURRENT_JOBS=2
BROWSER_POOL_SIZE=3
NUM_WORKERS_PER_QUEUE=4
BLOCK_MEDIA=true
LOGGING_LEVEL=info
```

`PORT` 仍作为固定上游 Compose 的兼容输入保留，但 `api.ports` 最终被重置；宿主机真正可见的是 `FIRECRAWL_HOST_PORT` 控制的受保护调试代理。

## 10. 可观测性

MVP 只要求：

- ASP.NET Core 结构化控制台日志。
- 每个请求输出 trace ID、endpoint、耗时和结果状态，不输出完整网页正文。
- Nginx 基础访问日志。
- `scripts/logs.sh` 聚合显示应用和 Firecrawl 日志。

不接 Sentry、Prometheus、OpenTelemetry 或 ELK，除非 P0 全部完成后仍非常容易加入。
