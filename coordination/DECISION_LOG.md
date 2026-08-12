# 决策日志

由 A0 维护。

## ADR-001：使用 BFF，不让前端直连 Firecrawl

状态：已接受。

原因：统一上游响应、隐藏内部地址、执行 URL 校验，并允许未来替换底层引擎而不改 UI。

## ADR-002：MVP 不做权限管理

状态：已接受。

不实现登录、用户、角色、RBAC、菜单权限、API Key 管理。目标环境为本机或可信局域网。

## ADR-003：MVP 不建设应用数据库

状态：已接受。

最近记录存 localStorage；Crawl job 使用 Firecrawl 原生任务。减少部署组件和数据模型。

## ADR-004：Firecrawl 固定 v2.11.162

状态：已接受。

通过脚本克隆精确 Tag，不追踪 main/latest，不修改上游源码。

## ADR-005：使用 .NET 8 + React/TypeScript

状态：已接受。

符合现有技术背景，成熟、易部署，适合作为轻量 BFF 和页面。

## ADR-006：必要安全边界不属于权限系统

状态：已接受。

保留 URL 私网阻断、超时、页数、深度、并发、输入大小和安全 Markdown 渲染。

## ADR-007：以移动后的 Desktop/bachong 为独立仓库

状态：已接受。

用户将项目移动到 `/Users/luobotou/Desktop/bachong` 后要求重新初始化。该目录是完整、未初始化的 DevPack 1.0，现直接作为项目根仓库；旧路径不再用于本项目后续实现，也不做清理或覆盖。

## ADR-008：OpenAPI 1.0 保持路径与数据结构，补齐已存在的错误响应

状态：已接受。

`contracts/openapi.yaml` 已通过 YAML 解析和 OpenAPI 3.1 lint，6 个路径与 PRD 一致，且不存在重复 YAML 键。基线校验器仅提示 `info.license` 以及两个健康检查未声明 4xx 响应。最终 PRD 可追溯核对中，保持现有路径、请求与成功响应不变，仅补充运行时早已存在的三个 POST 413、Crawl 创建 504 和 Crawl 状态 502，避免机器契约与统一错误边界不一致。补充后的最终 Redocly 校验结果为 0 error / 3 个上述非阻断 warning。

## ADR-009：仅在 Crawl 完成后由 BFF 聚合分页

状态：已接受。

浏览器始终只访问同源 BFF。Crawl 进行中直接返回当前状态；完成后由 BFF 追踪 Firecrawl 的 `next`，要求同源、同一路径、游标连续且不重复，并在 500 个文档上限内聚合，避免结果缺页和让浏览器直连 Firecrawl。

## ADR-010：对 Fake-IP 网络使用双层、失败关闭的 DNS 处理

状态：已接受。

当 BFF 的系统 DNS 结果全部位于 `198.18.0.0/15` 时，才通过可配置 DoH 对 A/AAAA 复核；复核失败、重定向、无效或仍为非公网地址均拒绝。Firecrawl 与 Playwright 容器使用可配置的可信 DNS，避免上游再次把域名解析为 Fake-IP。DoH 只在该兼容场景发送目标域名，隐私影响已写入 README。

## ADR-011：MVP 的私网阻断不可由配置关闭

状态：已接受。

`ALLOW_PRIVATE_NETWORK=true` 与 `ALLOW_LOCAL_WEBHOOKS=true` 均在启动脚本中拒绝，Backend 也拒绝前者，Firecrawl API 和 Playwright 的后者被固定为 `false`。回环、RFC1918、链路本地、保留地址、云元数据以及相关 IPv6 特殊段始终阻断。

## ADR-012：Markdown 预览不加载远程图片

状态：已接受。

Markdown 链接经过协议限制并在新窗口打开；图片语法只渲染为“外部图片已阻止”的文本提示，不创建 `img` 或 preload 请求，避免浏览器侧访问内网地址或泄露查看行为。HTML 结果仅按纯文本展示。

## ADR-013：本机验收临时使用 Docker raw socket

状态：已接受（仅验收环境）。

本机常规 Docker Desktop socket 存在陈旧的启动/附加请求，导致新容器停留在 Created；其 raw engine socket 可正常创建和运行容器，且不会停止或重启用户现有容器。本次完整栈验收通过显式 `DOCKER_HOST` 使用该 socket，仓库脚本与产品配置保持标准 Docker Compose 用法。

## ADR-014：上游 Firecrawl API 不直接发布，3002 仅由受保护调试代理提供

状态：已接受并验收。

背景：固定上游 Compose 原本把 Firecrawl API 直接发布到 `127.0.0.1:3002`，而上游响应存在宽松 CORS。只绑定回环地址不足以阻止本机浏览器中的外站页面绕过 BFF。

决定：

- 用 Compose `api.ports: !reset []` 取消上游 API 的宿主机端口，因此最低要求 Docker Compose `2.24.4`。
- Backend 仍在共享 Docker 网络内通过 `http://firecrawl-api:3002` 访问上游。
- 新增 `firecrawl-debug-proxy`，只绑定 `127.0.0.1:3002`。它要求 Host `127.0.0.1` 和 `X-Crawler-Console-Debug: 1`，拒绝 `OPTIONS`、Origin 及 Fetch Metadata 请求，并移除上游 CORS 头。
- 调试代理通过 Docker 内置 DNS `127.0.0.11`（`valid=5s`）和变量形式的 `proxy_pass` 动态解析 `api`，避免 `api` 被 Recreate 后继续使用旧容器 IP。
- 自定义标头只是浏览器阻断组合的一部分，不是密钥；回环绑定、Host/Origin/Fetch 检查不得移除。

影响：本场景下的直接 readiness 调试必须显式添加该标头；浏览器主链路不变，仍只访问同源 `/api`。最终配置已通过多轮 `up.sh` 部署；curl 的无标头/Origin/OPTIONS/Sec-Fetch/错误 Host 请求均 403 且无 CORS 允许头，系统 Chrome 从独立 origin 的 fetch/no-cors/custom header/form/img/script/beacon 也全部被代理拒绝，上游 `api` 无记录。代理保持 Running、`api` 实际 Recreate 的连续启动场景中，readiness 与全栈启动通过；其后的最终严格 smoke、连续三轮 API E2E、Chrome 8/8 和原生 Edge 8/8 均通过。

## ADR-015：正式交付采用失败关闭的全链路门禁

状态：已接受并完成最终运行态复验。

背景：`main@ddaf851` 的主流程已可运行，但正式验收发现自动重定向、DNS 安全时限、弱口令、一次性初始化退出码、统一错误、构建来源、Crawl 轮询诊断和原生 Edge 证据缺口。

决定：

- Firecrawl typed client 关闭所有自动重定向；任意 3xx 在读取正文前转为 `502/UPSTREAM_INVALID_RESPONSE`。
- 系统 DNS、Fake-IP 判定和必要的 DoH 复核共享一个 5 秒总截止时间；无法确认公网地址时以 `403/URL_NOT_ALLOWED` 失败关闭。
- `up.sh` 拒绝空值、已知占位值、`postgres` 和少于 24 个字符的数据库口令，并将本地 `.env` 权限收紧为 `0600`。
- 只在 FoundationDB 返回已确认的“数据库已存在”结果时把重复初始化视为成功；其他错误保留非零退出，`up.sh` 必须检查一次性容器最终为 `Exited (0)`。
- Firecrawl 构建参数从已验证 checkout 动态取得，运行时 `/app/BUILD_SHA` 与 `FIRECRAWL_BUILD_SHA` 必须等于固定 commit。
- `/api` 的 404、405、413、415 和 Backend 网关故障统一返回 JSON envelope；前端保留标题、消息和 Trace ID。
- Crawl 连续三次查询失败后停止自动轮询，用户继续时清零并立即查询；终态不再创建定时器。
- Chrome 与原生 Microsoft Edge 使用同一完整 Playwright 套件；同引擎 Chromium 结果不能替代 Edge。

影响：快速 smoke 只用于诊断。源码门禁、冷启动后复验、连续三轮真实 API E2E、初始化/构建来源、稳定性、故障恢复、Chrome 8/8 和原生 Edge 8/8 均已有当前证据；正式结论为 GO。

## ADR-016：Firecrawl 出站解析改用容器内 DoH bridge

状态：已接受并完成目标地址复验。

背景：运行环境的普通 DNS 53 流量把 `zh.wikipedia.org` 解析到非 Wikimedia 地址，导致 Firecrawl 返回 `ERR_CONNECTION_RESET`。前端、BFF URL 校验和中文路径编码均正确；容器内 HTTPS 可正常访问 DoH。

决定：不修改 `.vendor/firecrawl`，在 Compose override 中新增固定 digest 的 cloudflared DNS-over-HTTPS sidecar。`api` 与 `playwright-service` 仅使用其专用网络固定 IP 作为 DNS；sidecar 不发布宿主机端口、只读运行、移除 capabilities，并继续保持 `ALLOW_LOCAL_WEBHOOKS=false`。子网、sidecar IP 和 RFC 8484 上游可在 `.env` 覆盖，启动脚本校验配置并验证两个抓取容器的实际 DNS。

影响：外部域名查询默认发送给 Google DoH；专用 `/24` 冲突时必须成对调整子网与 sidecar IP。sidecar 故障时不会回落到可能被污染的普通 DNS。原始中文 Wikipedia URL 已在 `PROXY_SERVER` 为空时通过真实 `/api/scrape`，返回非空 Markdown。

---

## 后续决策模板

### ADR-XXX：标题

- 状态：提议/已接受/已废弃
- 背景：
- 决定：
- 原因：
- 影响：
