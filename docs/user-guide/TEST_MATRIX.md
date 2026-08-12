# 测试与验收矩阵

该矩阵把 PRD P0、部署设计和安全边界映射到可重复验证。真实抓取测试必须连接实际 Firecrawl；带响应夹具的测试只用于隔离验证前端渲染安全，不能替代真实 E2E。

| ID | 验收项 | 层级/自动化 | 通过标准 |
|---|---|---|---|
| BUILD-BE-01 | Backend restore/build/test | .NET solution | 构建成功，单元与 API 集成测试全通过 |
| BUILD-FE-01 | Frontend ci/lint/test/build | npm/Vitest | 锁文件安装、lint、逻辑测试和生产构建全通过 |
| DEPLOY-01 | Compose 配置可展开 | Docker Compose `2.24.4+` | App 与 Firecrawl+安全 override 均 config 成功，服务和网络引用有效 |
| DEPLOY-02 | Firecrawl 固定版本与构建 SHA（BF-006） | bootstrap + Git + Docker 人工门禁 | `.vendor/firecrawl` 精确为 `v2.11.162` 对应 commit 且干净；`/app/BUILD_SHA`、`FIRECRAWL_BUILD_SHA` 与该 commit 相同，不接受 `unknown` |
| DEPLOY-03 | 正式环境口令（BF-003） | `scripts/test-env-safety.sh` 自动 + 当前 `.env` 人工门禁 | 空值、`postgres`、示例占位和少于 24 字符均拒绝；合格值不回显，`.env` 为 0600 且未被 Git 跟踪 |
| DEPLOY-04 | FoundationDB 初始化幂等（BF-004） | Docker 人工集成 | 首次启动、保留 volume 重复启动、`down` 后启动均 `Exited (0)`；其他错误仍阻断启动 |
| STACK-01 | 完整栈启动 | `./scripts/up.sh` | UI、Backend、Firecrawl 均就绪，UI 为 8088 |
| HEALTH-01 | Backend liveness | API E2E | `/api/health/live` 返回 `success=true,data.status=ok` |
| HEALTH-02 | Firecrawl 状态 | API/UI E2E | `/api/health` 报告版本及可用性；页面状态与 API 一致 |
| SCRAPE-01 | 真实 Scrape | smoke + API E2E | example.com 返回非空标准化 Markdown |
| SCRAPE-02 | 页面 Scrape | Playwright 真实 E2E | 页面提交产生真实 `/api/scrape`，结果及复制/下载入口出现 |
| MAP-01 | 真实 Map | smoke + API E2E | `docs.firecrawl.dev` 返回非空 `links`，`count > 0` 且与数组长度一致 |
| CRAWL-01 | 限制参数传入 | Backend 适配测试 + API E2E | 上游请求包含 limit/depth/concurrency；E2E 显式发送 `limit=10` |
| CRAWL-02 | 创建与轮询 | API + Playwright 真实 E2E | `docs.firecrawl.dev` 获得安全 job ID，轮询到 completed，返回 1～10 页且至少一页 Markdown 非空；failed/cancelled 不作正式通过 |
| CRAWL-03 | 上限拒绝 | API E2E | limit=501 返回 HTTP 400 `VALIDATION_ERROR` |
| CRAWL-04 | 轮询故障诊断与暂停（BF-007） | Vitest fake timers 自动 + Playwright 真实终态 | 错误标题、消息、Trace ID、次数可见；连续 3 次失败后无新定时器/请求；继续后立即查询；成功清零；三个终态不再轮询 |
| URL-01 | 私网 URL 拒绝 | Backend 测试 + API/稳定性 E2E | 127.0.0.1 与 169.254.169.254 等地址在调用 Firecrawl 前返回 HTTP 403 `URL_NOT_ALLOWED`；50 并发全部有界返回 |
| URL-02 | 重定向不跟随（BF-001） | Backend 自动化 | 301/302/303/307/308 和同源/跨源跳转均 502 `UPSTREAM_INVALID_RESPONSE`；跨源目标收到 0 请求，响应不泄漏 Location/正文 |
| URL-03 | DNS 总时限与失败关闭（BF-002） | Backend 自动化 | 系统 resolver 和 DoH 挂起均在共享总时限内返回 403 `URL_NOT_ALLOWED`，Firecrawl 请求数为 0；正常公网解析不调用 DoH |
| ERROR-01 | 统一 API 错误（BF-005） | Backend/API E2E | 404/405/415/普通与分块 413 均为 `application/json`，含 code、message、traceId，不含 HTML、内部地址或堆栈 |
| ERROR-02 | Firecrawl 停止 | 人工集成验收 | 健康状态为 unavailable，抓取返回清晰 503 错误，Backend 不崩溃 |
| ERROR-03 | Backend 停机 JSON（BF-005） | `gateway-error-e2e.sh`，A0 人工停/启 Backend | UI 仍可访问；API 返回 502/503/504 `BACKEND_UNAVAILABLE` JSON 和非空 Trace ID；恢复 Backend 后健康检查通过 |
| PORT-01 | 上游 API 不直接发布 | 合并 Compose + 容器状态 | `api` 无宿主机端口，只有调试代理绑定 `127.0.0.1:3002` |
| PORT-02 | 调试代理 CLI 门禁 | curl | readiness 仅在 Host 正确且携带 `X-Crawler-Console-Debug: 1` 时成功；其他请求 403 |
| PORT-03 | 浏览器不能绕过 BFF | Chrome + curl | Origin/Fetch Metadata/OPTIONS/错误 Host 均被拒绝，无 CORS 允许头，真实浏览器跨源尝试失败 |
| PORT-04 | `api` 重建后代理可恢复 | Docker 连续启动 | 调试代理保持 Running、`api` Recreate 后，Docker DNS 动态重解析生效，readiness 与全栈启动通过 |
| SAFE-UI-01 | 外站 HTML/Markdown 不执行外部资源 | Playwright 恶意夹具 + 静态检查 | 无脚本/事件处理器执行，HTML 只在 `pre` 文本中出现，Markdown 图片不产生浏览器请求 |
| AUTH-01 | 无登录/权限入口 | Playwright + 静态检查 | 首页可直接使用，页面无登录、注册、用户、角色、权限或 Key 管理入口 |
| HISTORY-01 | 最近记录上限和损坏恢复 | Vitest | 损坏 JSON 恢复为空，最多保留 30 条 |
| HISTORY-02 | 最近记录无大型正文 | Playwright 真实 E2E | localStorage 只含摘要，不含 markdown/html/result/data |
| EXPORT-01 | Scrape 导出 | UI E2E + Playwright CLI 真实浏览器 | 复制 Markdown 成功，MD/JSON 实际下载且内容可解析 |
| EXPORT-02 | Map/Crawl 导出 | Playwright CLI 真实浏览器 | Map/Crawl JSON 实际下载并通过字段、数量和终态校验 |
| RESPONSIVE-01 | 1024px 可用 | Playwright + 人工 | 页面无整页横向溢出，关键操作未遮挡 |
| RESPONSIVE-02 | 768px 可用 | Playwright + 人工 | 三条主流程仍可操作，表格内容可横向滚动 |
| BROWSER-01 | Google Chrome 正式回归 | `PW_CHANNEL=chrome` Playwright | 当前完整套件全绿，覆盖真实主流程、下载/复制/历史、安全和响应式 |
| BROWSER-02 | 原生 Microsoft Edge（BF-008） | `PW_CHANNEL=msedge` Playwright | 原生 Edge 当前稳定版运行同一完整套件并全绿；未安装/未运行必须标记“验证未完成” |
| STABILITY-01 | 有界并发稳定性 | `stability-e2e.sh` | 100 并发 live 全成功、50 并发私网/metadata 全部 403、10 并发真实 Scrape 全 2xx 且 Markdown 非空 |
| DOC-01 | 文档与实现一致 | README 审查 | 安装、启动、停止、日志、测试、风险和边界均有真实命令，不宣传未实现能力 |

## BF-001～BF-008 收口矩阵

| 缺陷 | 自动化证据 | 人工/集成证据 | 放行条件 |
|---|---|---|---|
| BF-001 | Backend 覆盖 301/302/303/307/308、同源/跨源及攻击目标 0 请求 | 审阅生产 handler 配置与当前日志脱敏 | 所有 Firecrawl 操作不跟随 3xx，统一 502 且无泄漏 |
| BF-002 | Backend 用悬挂 system resolver/DoH、正常公网与特殊地址测试总时限和调用次数 | 当前代理/Fake-IP 环境执行公开域名一次 | 超时有界、403 fail-closed、未确认公网时 Firecrawl 0 请求 |
| BF-003 | `scripts/test-env-safety.sh` 覆盖弱值、权限与不回显 | 当前 `.env` 只报告分类、0600、未跟踪 | 无占位/弱口令或秘密输出 |
| BF-004 | `up.sh` 对非零/异常初始化阻断；Compose override 只接受明确“已存在”结果 | 首次、重复、冷停冷启分别保存 `foundationdb-init` `Exited (0)` | 三种启动均 0，其他错误非零 |
| BF-005 | Backend/API E2E 覆盖 404/405/413/415；Playwright 覆盖 UI 错误映射 | A0 只停 Backend 后运行 `gateway-error-e2e.sh`，随后恢复 | 全部统一 JSON；网关为 `BACKEND_UNAVAILABLE`，UI 提示明确 |
| BF-006 | `up.sh` 自动比较 checkout、`/app/BUILD_SHA`、环境 SHA | 记录固定 tag/commit、镜像 ID且确认 vendor 干净 | 三个 SHA 完全一致且不是 `unknown` |
| BF-007 | Vitest fake timers 覆盖三次暂停、继续、成功清零和终态无计时器；API/Playwright 真实轮询 | 查看一次真实错误 Trace ID 复制与 completed 10 页上限 | 诊断完整且无失控轮询；正式 Crawl 必须 completed |
| BF-008 | Chrome/Edge 执行相同 8 条 Playwright 用例 | 保存两个原生浏览器版本与当前命令输出 | 两者全绿；未安装/未运行 Edge 即“验证未完成” |

## 标准验证命令

```bash
dotnet restore src/backend/CrawlerConsole.sln
dotnet build src/backend/CrawlerConsole.sln --no-restore
dotnet test src/backend/CrawlerConsole.sln --no-build

npm --prefix src/frontend ci
npm --prefix src/frontend run lint
npm --prefix src/frontend run test -- --run
npm --prefix src/frontend run build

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
./scripts/up.sh
./scripts/smoke-test.sh
./tests/e2e/api-e2e.sh
./tests/e2e/stability-e2e.sh

npm --prefix tests/e2e ci
npm --prefix tests/e2e run test -- --list
PW_CHANNEL=chrome npm --prefix tests/e2e run test
PW_CHANNEL=msedge npm --prefix tests/e2e run test
```

`gateway-error-e2e.sh` 只能在 Frontend 保持运行且 Backend 已由 A0 明确停止时执行；脚本不会改变容器状态。构建 SHA、`foundationdb-init` 首次/重复/冷停冷启和 Backend 停机恢复属于人工集成门禁。最终实际执行结果与任何环境限制应记录在 `DELIVERY_REPORT.md`，不能用本矩阵中的“预期”、历史数字或 Chrome 结果代替 Edge 当前证据。
