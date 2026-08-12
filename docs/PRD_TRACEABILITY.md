# PRD 可追溯矩阵

本文档以 [`01_PRD.md`](01_PRD.md) 为唯一产品目标，把每项 P0 要求对应到实现位置和可重复验收证据。它是实时核对表，不是用“代码已存在”代替运行验收的完成声明。

状态定义：

- **已验收**：已有直接的构建、API、Docker 或真实浏览器证据。
- **按范围不实施**：PRD 明确列为 P1/P2 或非目标，本版本不应交付。

## 1. 当前证据快照

| 证据 | 当前结果 | 用途/限制 |
|---|---|---|
| Frontend `ci` / lint / Vitest / build | `npm ci` 0 vulnerability，lint、24/24 Vitest、production build 全部通过；最大 chunk 345.82 kB | 覆盖轮询、错误映射、history、下载及最终表单改动 |
| Backend locked restore / build / test | locked restore 通过，Release build 0 warning / 0 error，119/119 通过，format 通过 | 覆盖 URL/SSRF、重定向、DNS 总时限、统一错误、Firecrawl 适配和 API |
| 最终 Docker/Firecrawl | 冷停冷启与重复启动通过，init `Exited (0)`；代理/Playwright 保持不变而只 Recreate `api` 后全栈恢复；三个构建 SHA 一致 | 初始化、构建来源与连续启动可靠性的直接证据 |
| 严格 smoke / API E2E | 最终 smoke Map 20、Crawl 10/10；冷启动后额外 API E2E 通过；随后连续 3/3 轮 API E2E 均 Map 10、Crawl 10/10 | 正式结论以冷启动复验和连续三轮真实 API E2E 为准，smoke 只作诊断 |
| 系统 Chrome / 原生 Edge | Chrome 151.0.7922.137 与 Edge 151.0.4129.78 分别 8/8；覆盖真实 Scrape/Map/Crawl、复制下载历史、安全渲染、1024/768px 和 3002 阻断 | 两个原生浏览器的正式主流程、安全与可用性证据 |
| 恶意 Markdown/HTML 浏览器夹具 | 1/1 通过；脚本/事件未执行，远程图片未请求，HTML 仅作文本 | 直接支撑渲染安全要求 |
| 受保护 `3002` 调试代理 | `api` 无 host port；合法 CLI 200；无标头/Origin/OPTIONS/Sec-Fetch/错误 Host 均 403 且 0 ACAO；Chrome fetch/no-cors/header/form/img/script/beacon 均 403，`api` 无记录；Docker DNS `valid=5s` 动态重解析通过 `api` Recreate 回归 | **已在最终运行栈直接验收** |

## 2. 目标与成功标准

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 3/P0-1 | Docker 一键启动 | [`scripts/up.sh`](../scripts/up.sh)、[`bootstrap-firecrawl.sh`](../scripts/bootstrap-firecrawl.sh)、[`docker-compose.app.yml`](../infra/docker-compose.app.yml)、[`firecrawl.override.yml`](../infra/firecrawl.override.yml) | 最终安全配置已多轮通过 `up.sh`；代理保持 Running、`api` Recreate 的连续启动场景也已就绪 | **已验收** |
| 3/P0-2 | 无需登录，打开即用 | [`App.tsx`](../src/frontend/src/App.tsx)；无认证中间件 | Chrome、原生 Edge 与应用内页面实看均从首页直接使用，无登录/用户/Key 入口 | **已验收** |
| 3/P0-3 | Scrape、Map、Crawl 真实运行 | [`ScrapeEndpoints.cs`](../src/backend/Endpoints/ScrapeEndpoints.cs)、[`MapEndpoints.cs`](../src/backend/Endpoints/MapEndpoints.cs)、[`CrawlEndpoints.cs`](../src/backend/Endpoints/CrawlEndpoints.cs)、[`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs) | 最终栈的严格 smoke 与 API E2E 均通过；Map 20/10，Crawl 均 10/10 | **已验收** |
| 3/P0-4 | 前端只连 BFF，不直接暴露 Firecrawl API | [`client.ts`](../src/frontend/src/api/client.ts) 只请求 `/api`；[`nginx.conf`](../src/frontend/nginx.conf) 同源代理；[`firecrawl.override.yml`](../infra/firecrawl.override.yml) 重置上游端口并增加受保护调试代理；[`firecrawl-debug-proxy.conf`](../infra/firecrawl-debug-proxy.conf) 动态解析容器上游 | `api` 无 host port；curl 门禁与系统 Chrome 七类跨源绕过全部被 403，上游无记录；`api` Recreate 后代理仍可就绪 | **已验收** |
| 3/P0-5 | 可复制、查看、下载结果 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx)、[`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`download.ts`](../src/frontend/src/utils/download.ts) | Chrome 与原生 Edge 均实际复制 Markdown，下载并解析 Scrape MD/JSON、Map JSON、Crawl JSON | **已验收** |
| 3/P0-6 | 错误能区分输入、Firecrawl、目标站、超时 | [`ApiExceptionHandler.cs`](../src/backend/Errors/ApiExceptionHandler.cs)、[`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs)、[`RequestErrorAlert.tsx`](../src/frontend/src/components/RequestErrorAlert.tsx)、[`client.ts`](../src/frontend/src/api/client.ts) | Backend 119/119 和 API E2E 验证各错误类型；停止 Firecrawl 后页面/API 明确 unavailable，恢复后重新可用 | **已验收** |
| 3/成功-1 | 新环境按 README 无需改代码可运行 | [`README.md`](../README.md)、[`.env.example`](../.env.example)、[`up.sh`](../scripts/up.sh) | 最终配置多轮从 `up.sh` 成功启动，含代理复用与 `api` Recreate 的真实回归 | **已验收** |
| 3/成功-2 | example.com 抓取非空 Markdown | [`smoke-test.sh`](../scripts/smoke-test.sh)、[`api-e2e.sh`](../tests/e2e/api-e2e.sh) | 最终栈已实测 HTTP 200 且 Markdown 非空 | **已验收** |
| 3/成功-3 | 公开文档站 Map 返回 URL | 两个真实脚本默认使用 `docs.firecrawl.dev` 并要求 links 非空 | 最终栈 smoke 返回 20 条，API E2E 返回 10 条 | **已验收** |
| 3/成功-4 | `limit=10` Crawl 显示状态并在成功后显示页面 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)；两个真实脚本显式发送 `limit=10` | 最终栈 smoke/API E2E 均 completed 10/10 且 pages 非空；页面状态/结果显示有 Chrome 证据 | **已验收** |
| 3/成功-5 | 刷新浏览器后仍看到最近记录 | [`history.ts`](../src/frontend/src/utils/history.ts)、[`App.tsx`](../src/frontend/src/App.tsx) 初始从 localStorage 加载 | Frontend 24/24 验证存取/损坏恢复/上限/污染值；Chrome 与 Edge 验证摘要可在页面重载后读回 | **已验收** |

## 3. 核心功能

### 3.1 系统状态

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 5.1-1 | 显示 Web UI 可用 | [`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | 系统 Chrome 页面真实打开 | **已验收** |
| 5.1-2 | 显示 Backend 可用/不可用 | [`HealthEndpoints.cs`](../src/backend/Endpoints/HealthEndpoints.cs)、[`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | `/api/health/live` 真实通过；Frontend/API 错误测试覆盖 Backend 不可达文案 | **已验收** |
| 5.1-3 | 显示 Firecrawl 可用/不可用 | 同上，BFF `IsReadyAsync` 标准化为 `ok/unavailable` | 停止 `firecrawl-api` 后 health 为 `firecrawl=unavailable`、页面显示“Firecrawl 不可用”；启动并 healthy 后恢复“Firecrawl 可用” | **已验收** |
| 5.1-4 | 显示目标版本 `v2.11.162` | [`HealthEndpoints.cs`](../src/backend/Endpoints/HealthEndpoints.cs)、[`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | `/api/health` 和 Chrome 均显示固定版本 | **已验收** |
| 5.1-5 | 显示检查时间，支持“重新检查” | [`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | Firecrawl 停止/恢复的系统 Chrome 验收直接验证状态重新检查和更新 | **已验收** |

### 3.2 单页 Scrape

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 5.2-输入-1 | 必填 URL | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`RequestValidator.cs`](../src/backend/Validation/RequestValidator.cs) | Backend 参数/安全测试和 Chrome 真实提交通过 | **已验收** |
| 5.2-输入-2 | Markdown 默认，HTML/Links 可选 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`Requests.cs`](../src/backend/Contracts/Requests.cs) | Chrome 真实返回 Markdown/Links；Backend 测试验证 formats 传递 | **已验收** |
| 5.2-输入-3 | “仅保留正文”默认开启 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx) | 前端默认值和 Backend 转发测试可见 | **已验收** |
| 5.2-输入-4 | 缓存默认 5 分钟，高级可调 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`FirecrawlClientTests.cs`](../tests/backend/CrawlerConsole.Api.Tests/FirecrawlClientTests.cs) | 默认 300000 ms，上游 `maxAge` 映射已有测试 | **已验收** |
| 5.2-输入-5 | 超时默认/上限 60 秒 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`RequestValidator.cs`](../src/backend/Validation/RequestValidator.cs) | 默认 60000 ms，上限与映射有 Backend 测试 | **已验收** |
| 5.2-操作-1 | 开始抓取，loading 防重复 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx) | Chrome 真实提交并展示结果；loading 状态绑定按钮 | **已验收** |
| 5.2-操作-2 | 可取消前端等待 | `AbortController` + “取消等待”按钮 | 请求期间按钮展示并中止前端 `AbortController`，不建设后台取消系统 | **已验收** |
| 5.2-输出-1 | 成功/失败状态 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`RequestErrorAlert.tsx`](../src/frontend/src/components/RequestErrorAlert.tsx) | 成功态 Chrome 通过，失败文案由测试覆盖 | **已验收** |
| 5.2-输出-2 | 标题/描述/来源 URL/HTTP/语言元数据 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx)、[`FirecrawlResponseParser.cs`](../src/backend/Firecrawl/FirecrawlResponseParser.cs) | Chrome 真实 Metadata 面板，Backend 测试覆盖 `sourceURL` 标准化 | **已验收** |
| 5.2-输出-3 | Markdown 安全预览和原文 | [`MarkdownView.tsx`](../src/frontend/src/components/MarkdownView.tsx)、[`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx) | 恶意夹具 1/1 通过，真实 Markdown 预览/原文可切换 | **已验收** |
| 5.2-输出-4 | HTML 只作代码文本，不注入 DOM | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx) 使用 `pre` | 恶意 HTML 夹具中脚本/事件未执行 | **已验收** |
| 5.2-输出-5 | 链接列表 | [`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx) | Chrome 真实 Scrape 显示 1 条链接 | **已验收** |
| 5.2-输出-6 | 复制 Markdown、下载 `.md` 和标准 JSON | [`clipboard.ts`](../src/frontend/src/utils/clipboard.ts)、[`download.ts`](../src/frontend/src/utils/download.ts)、[`ScrapePanel.tsx`](../src/frontend/src/features/scrape/ScrapePanel.tsx) | Chrome 真实复制提示成功，MD/JSON 实际下载且 JSON 可解析 | **已验收** |

### 3.3 站点 Map

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 5.3-输入-1 | 根 URL，可选搜索词 | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx)、[`MapEndpoints.cs`](../src/backend/Endpoints/MapEndpoints.cs) | Backend 测试验证 search 传递；Chrome 真实提交 | **已验收** |
| 5.3-输入-2 | limit 默认 500，上限 5000 | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx)、[`RequestValidator.cs`](../src/backend/Validation/RequestValidator.cs) | 默认/上限实现可见，Backend 参数测试覆盖 | **已验收** |
| 5.3-输出-1 | URL 总数 | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx) `Statistic` | 最终栈公开文档站 Map 分别返回 count=20/10 | **已验收** |
| 5.3-输出-2 | 标题/URL/描述表格 | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx)、[`FirecrawlResponseParser.cs`](../src/backend/Firecrawl/FirecrawlResponseParser.cs) | Backend 119/119 覆盖字符串/对象 links 标准化；真实 API 返回非空标准对象列表 | **已验收** |
| 5.3-输出-3 | 表格内本地过滤 | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx) 本地 `filteredLinks` | 系统 Chrome 主流程验证表格过滤，过滤不产生新 API 请求 | **已验收** |
| 5.3-输出-4 | 复制全部 URL | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx) | 系统 Chrome 主流程已验证复制入口和成功提示 | **已验收** |
| 5.3-输出-5 | 下载 JSON（CSV 可选） | [`MapPanel.tsx`](../src/frontend/src/features/map/MapPanel.tsx) | Chrome 已实际下载 `site-map.json` 并验证 count/links | **已验收** |

### 3.4 整站 Crawl

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 5.4-输入-1 | 根 URL | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`CrawlEndpoints.cs`](../src/backend/Endpoints/CrawlEndpoints.cs) | 真实 API/Chrome 提交通过 | **已验收** |
| 5.4-输入-2 | 最大页数默认 50，1～500 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`RequestValidator.cs`](../src/backend/Validation/RequestValidator.cs) | `limit=501` 真实 API E2E 返回 400 `VALIDATION_ERROR`；10 页直测完成 | **已验收** |
| 5.4-输入-3 | 深度默认 2，0～5 | 同上 | Backend 参数测试覆盖；真实 10 页测试使用 depth=1 | **已验收** |
| 5.4-输入-4 | 并发默认 2，1～5 | 同上 | Backend 参数测试覆盖；真实 10 页测试使用 concurrency=2 | **已验收** |
| 5.4-输入-5 | Include/Exclude Paths 每行一条 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`validation.ts`](../src/frontend/src/utils/validation.ts) | Backend 119/119 验证拆分、校验和上游传递 | **已验收** |
| 5.4-输入-6 | 每页只保留正文默认开启 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs) | Backend 转发测试及真实 Crawl 主流程 | **已验收** |
| 5.4-流程-1～2 | 创建任务，BFF 返回标准 job ID | [`CrawlEndpoints.cs`](../src/backend/Endpoints/CrawlEndpoints.cs)、[`FirecrawlResponseParser.cs`](../src/backend/Firecrawl/FirecrawlResponseParser.cs) | 真实 Crawl 获得 job ID；API E2E 校验非空安全 ID | **已验收** |
| 5.4-流程-3 | 前端每 2 秒轮询 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)；后台页降为 5 秒 | Chrome 真实任务从 scraping 轮询到 completed | **已验收** |
| 5.4-流程-4 | queued/scraping/completed/failed/cancelled | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`FirecrawlResponseParser.cs`](../src/backend/Firecrawl/FirecrawlResponseParser.cs) | Vitest 验证三个终态停止轮询；Chrome 直接观测 scraping/completed | **已验收** |
| 5.4-流程-5 | completed/total/进度百分比 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`crawl.ts`](../src/frontend/src/utils/crawl.ts) | Chrome 真实显示 1/1；10/10 API 直测成功 | **已验收** |
| 5.4-流程-6 | 完成后显示结果列表 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx) | 系统 Chrome 主流程已显示页面结果；最终栈 API 两次返回 10/10 非空 pages | **已验收** |
| 5.4-流程-7 | 失败后显示可读 Firecrawl 错误 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs) | Backend 错误映射、终态解析和 Frontend Alert 测试通过 | **已验收** |
| 5.4-输出-1 | 每页标题/URL/HTTP/Markdown 长度 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx) 结果表 | Chrome 真实显示 HTTP 200 和 Markdown 字符数 | **已验收** |
| 5.4-输出-2 | 点击查看每页 Markdown | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx) Drawer + `MarkdownView` | 系统 Chrome 主流程验证页面 Drawer 与安全 Markdown 预览 | **已验收** |
| 5.4-输出-3 | 下载标准化 Crawl JSON | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx) | Chrome 已实际下载、解析 completed JSON 和 pages | **已验收** |
| 5.4-边界 | 不做跨设备历史/任务库/WebSocket | 无应用数据库；Crawl 使用 Firecrawl job + HTTP polling | 代码/依赖静态检查，Compose 无应用 DB | **按范围不实施** |

### 3.5 最近记录

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 5.5-1 | localStorage 最多 30 条 | [`history.ts`](../src/frontend/src/utils/history.ts)、[`history.test.ts`](../src/frontend/src/utils/history.test.ts) | Frontend 24/24 已覆盖上限、损坏恢复、超大值和污染字段规范化 | **已验收** |
| 5.5-2 | 保存 type/URL/time/status/Crawl job ID | [`history.ts`](../src/frontend/src/utils/history.ts) | Chrome 真实 localStorage 同时存在 Scrape/Map/Crawl，Crawl Job ID 正确 | **已验收** |
| 5.5-3 | 只保存摘要，不存大型 HTML/Markdown | [`history.ts`](../src/frontend/src/utils/history.ts)、[`ui.spec.ts`](../tests/e2e/ui.spec.ts) | Chrome 直接解析 localStorage，不含 markdown/html/result/data，大小 <32 KB | **已验收** |
| 5.5-4 | 点击记录回填表单 | [`HistoryPanel.tsx`](../src/frontend/src/features/history/HistoryPanel.tsx)、[`App.tsx`](../src/frontend/src/App.tsx) | 系统 Chrome 主流程验证记录与表单回填；768px 验证三类表单输入保留 | **已验收** |
| 5.5-5 | 单条删除 | [`HistoryPanel.tsx`](../src/frontend/src/features/history/HistoryPanel.tsx)、[`App.tsx`](../src/frontend/src/App.tsx) | 系统 Chrome 历史记录验收与存储测试通过 | **已验收** |
| 5.5-6 | 清空全部 | 同上 | 系统 Chrome 历史记录验收与存储测试通过 | **已验收** |

### 3.6 错误处理

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 5.6-1 | URL 格式错误 | [`validation.ts`](../src/frontend/src/utils/validation.ts)、[`RequestValidator.cs`](../src/backend/Validation/RequestValidator.cs) | Backend 参数测试与前端可读错误逻辑 | **已验收** |
| 5.6-2 | 回环/私网地址 | [`UrlSafetyValidator.cs`](../src/backend/Safety/UrlSafetyValidator.cs)、[`IpAddressRules.cs`](../src/backend/Safety/IpAddressRules.cs) | `127.0.0.1` 真实 API E2E 返回 403 `URL_NOT_ALLOWED`；Backend 覆盖 IPv4/IPv6/元数据/保留段 | **已验收** |
| 5.6-3 | Firecrawl 未启动 | [`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs)、[`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | Backend 测试验证 503 `FIRECRAWL_UNAVAILABLE`；真实停止容器后 health 为 unavailable、页面明确显示不可用，恢复后重新可用 | **已验收** |
| 5.6-4 | Firecrawl 目标网页失败 | [`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs)、[`FirecrawlResponseParser.cs`](../src/backend/Firecrawl/FirecrawlResponseParser.cs) | Backend 119/119 覆盖上游拒绝/目标失败映射，Frontend 转为中文可读文案 | **已验收** |
| 5.6-5 | 请求超时 | [`FirecrawlClient.cs`](../src/backend/Firecrawl/FirecrawlClient.cs) 映射 504，前端错误字典 | Backend 119/119 覆盖超时映射，OpenAPI 已声明 504 | **已验收** |
| 5.6-6 | Crawl 任务失败 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx) | Frontend 24/24 的终态、连续失败暂停与 Backend 错误映射覆盖 failed/cancelled | **已验收** |
| 5.6-7 | Backend 未启动 | [`client.ts`](../src/frontend/src/api/client.ts)、[`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | Frontend API 测试验证网络错误转为中文可读文案 | **已验收** |
| 5.6-8 | 不显示笼统 `Request failed` 或原始堆栈 | [`ApiErrorWriter.cs`](../src/backend/Errors/ApiErrorWriter.cs)、[`ApiExceptionHandler.cs`](../src/backend/Errors/ApiExceptionHandler.cs)、[`client.ts`](../src/frontend/src/api/client.ts) | API E2E 错误均含 code/message/traceId，不含堆栈；70 KB 请求返回统一 JSON 413 | **已验收** |

## 4. 页面结构和非功能要求

| PRD | 要求 | 实现位置 | 直接验收证据 | 当前状态 |
|---|---|---|---|---|
| 6-1 | 单页，顶部状态 + Scrape/Map/Crawl/最近记录四 Tab | [`App.tsx`](../src/frontend/src/App.tsx)、[`StatusHeader.tsx`](../src/frontend/src/components/StatusHeader.tsx) | 系统 Chrome 真实显示并操作四 Tab | **已验收** |
| 6-2 | 无登录/用户/管理/权限 UI | 前端页面与依赖中无该模块 | Chrome + 静态检查通过 | **已验收** |
| 7/可用性-1 | 中文界面 | 全部前端面板 | Chrome 真实 UI | **已验收** |
| 7/可用性-2 | 表单保留上一次输入 | Ant Design Form 状态；历史记录可回填 URL | Chrome 与 Edge 8/8 均验证 768px 切换 Tab 后三类 URL 输入保留，并验证历史记录回填 | **已验收** |
| 7/可用性-3 | 关键操作有 loading/成功/失败 | 三个 Panel 的 loading、message、Alert | Chrome 主流程和错误逻辑测试 | **已验收** |
| 7/可用性-4 | 大段 Markdown 稳定滚动 | [`styles.css`](../src/frontend/src/styles.css)、[`MarkdownView.tsx`](../src/frontend/src/components/MarkdownView.tsx)、[`PlainTextPreview.tsx`](../src/frontend/src/components/PlainTextPreview.tsx) | 系统 Chrome 验证超长 Markdown/HTML 只渲染前 200000 字符，页面可继续切换功能，下载保留完整内容 | **已验收** |
| 7/兼容-1 | Chrome、Edge 当前稳定版 | React/Ant Design 标准 Web API | Chrome 151.0.7922.137 与原生 Edge 151.0.4129.78 分别运行同一套 8 tests / 3 files，均 8/8 | **已验收** |
| 7/兼容-2 | 1024px 体验完整 | [`styles.css`](../src/frontend/src/styles.css) 响应式布局 | 系统 Chrome 1024px 无整页横向溢出，关键操作未遮挡 | **已验收** |
| 7/兼容-3 | 768px 仍可用 | [`styles.css`](../src/frontend/src/styles.css) 断点 + 表格内滚动 | 系统 Chrome 768px 无整页横向溢出，Tab 切换和输入保留可用 | **已验收** |
| 7/性能-1 | 前端不加载 Firecrawl 内部日志 | 前端 API 类型和 BFF 契约无日志字段 | Chrome 网络请求只访问标准 BFF 端点 | **已验收** |
| 7/性能-2 | Crawl 默认 50、上限 500 | [`CrawlPanel.tsx`](../src/frontend/src/features/crawl/CrawlPanel.tsx)、[`BackendOptions.cs`](../src/backend/Configuration/BackendOptions.cs) | UI 默认值、Backend 测试、limit=501 真实拒绝 | **已验收** |
| 7/性能-3 | Scrape 超时上限 60 秒 | [`RequestValidator.cs`](../src/backend/Validation/RequestValidator.cs) | Backend 边界测试 | **已验收** |
| 7/性能-4 | 大 Markdown 不阻塞 UI，下载保留全量 | `PlainTextPreview` 限制原文预览长度；`downloadText` 仍使用完整结果 | Frontend 24/24 与 Chrome/Edge 均验证 200000 字符预览截断，复制/下载保留完整内容 | **已验收** |
| 7/可维护-1 | BFF 标准化 Firecrawl 响应 | [`FirecrawlResponseParser.cs`](../src/backend/Firecrawl/FirecrawlResponseParser.cs)、[`Responses.cs`](../src/backend/Contracts/Responses.cs) | Backend 119/119，含 sourceURL/sourceUrl、Map 字符串/对象和无效 JSON 测试 | **已验收** |
| 7/可维护-2 | Firecrawl 与项目解耦，不改上游 | [`bootstrap-firecrawl.sh`](../scripts/bootstrap-firecrawl.sh)、[`firecrawl.override.yml`](../infra/firecrawl.override.yml) | 固定 tag/commit 与上游工作树干净已检查 | **已验收** |
| 7/可维护-3 | 所有配置来自环境变量 | [`.env.example`](../.env.example)、Backend options、Compose 插值 | 最终合并 Compose 已展开并两次真实启动 | **已验收** |

## 5. 版本范围与安全边界

| PRD/开发指令 | 要求 | 实现位置/证据 | 当前状态 |
|---|---|---|---|
| 8/P0 | 系统状态、Scrape、Map、Crawl、安全 Markdown、导出、localStorage、Docker/smoke | 上述逐项矩阵；严格脚本、浏览器 E2E、连续启动和构建测试均通过 | **已验收** |
| 开发指令 | URL scheme、回环/私网/保留/元数据拒绝 | `UrlSafetyValidator` + `IpAddressRules` + 真实 127.0.0.1 API E2E | **已验收** |
| 开发指令 | 请求体/URL/页数/深度/并发/超时上限 | `RequestBodySizeMiddleware`、`RequestValidator`、`BackendOptions`；70 KB 413 和 limit=501 真实 E2E | **已验收** |
| 开发指令 | Markdown 安全渲染，不执行 HTML/Script | `MarkdownView`、HTML `pre`；恶意浏览器夹具 1/1 通过 | **已验收** |
| 开发指令 | Firecrawl API 不能直接供浏览器调用 | 上游 `api.ports` 重置，回环调试代理要求 CLI 标头并拒绝 Origin/Fetch/CORS；系统 Chrome 七类攻击路径全部 403，上游无记录 | **已验收** |
| 8/P1 | Batch Scrape、JSON Schema、本地全文搜索、Crawl 取消、队列备份、CSV | 未列入 P0；Scrape 的“取消等待”仅取消前端等待，不是 Crawl 后台取消 | **按范围不实施** |
| 8/P2 | 账号/权限/多租户、云回退、代理池、定时、高级反爬、登录态自动化 | 前后端、Compose 和导航无这些能力 | **按范围不实施** |

## 6. 交付物

| PRD 9 | 交付物 | 位置 | 当前状态 |
|---|---|---|---|
| 9-1 | 可运行源码 | [`src/backend`](../src/backend)、[`src/frontend`](../src/frontend) | 最终栈已多轮真实启动，严格 API 主流程和连续重建回归通过 |
| 9-2 | README | [`README.md`](../README.md) | 已更新为受保护调试代理和严格 10 页验收口径 |
| 9-3 | `.env.example` | [`.env.example`](../.env.example) | 已交付；密码为明确占位值，`.env` 不提交 |
| 9-4 | Dockerfile/Compose | Backend/Frontend Dockerfile、[`infra`](../infra) | 已交付；受保护代理已部署，动态 Docker DNS 与 `api` Recreate 场景已验收 |
| 9-5 | bootstrap/up/down/logs/smoke 脚本 | [`scripts`](../scripts) | 已交付；smoke 已升级为公开文档站 Map + 严格 10 页 Crawl |
| 9-6 | OpenAPI | [`contracts/openapi.yaml`](../contracts/openapi.yaml) | 已补齐框架、网关和健康错误响应及 license；Redocly 0 error / 0 warning |
| 9-7 | 自动化测试 | [`tests/backend`](../tests/backend)、[`src/frontend`](../src/frontend)、[`tests/e2e`](../tests/e2e) | Backend 119/119；Frontend 24/24 + lint/build；Chrome 8/8；Edge 8/8；冷启动复验、连续三轮 API E2E、稳定性和故障恢复均通过 |
| 9-8 | Delivery Report | [`DELIVERY_REPORT.md`](../DELIVERY_REPORT.md) | 已记录最终栈、连续启动修复和全部直接验收证据 |

## 7. 最终收口结论

P0/P1 发布阻断项及 P2 包体/OpenAPI 项均已关闭。冷启动后额外 API E2E、连续三轮真实 API E2E、100/50/10 稳定性、Firecrawl/Backend 故障恢复、Chrome 8/8、原生 Edge 8/8 和应用内页面实看均通过；当前正式结论为 GO，无待回填验收项。
