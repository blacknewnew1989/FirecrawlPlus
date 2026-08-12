# 09 — 正式交付阻断缺陷修复 PRD

## 1. 文档信息

| 项目 | 内容 |
|---|---|
| 产品 | Local Web Data Console / Crawler Console |
| 文档状态 | 已实施并正式验收（GO） |
| 基线 | `main@ddaf851` |
| 建议修复版本 | `0.1.1-rc1` |
| Firecrawl 固定版本 | `v2.11.162` / `7666c1f9ae8720a6bba271e0f60b6a217f8a5210` |
| 编制日期 | 2026-08-12 |
| 触发原因 | 正式环境交付验收结论为 NO-GO |

本 PRD 只处理正式验收发现的缺陷和发布证据缺口，不新增产品功能。

## 2. 背景

修复基线的核心主流程已经可以运行：Backend 测试 99/99、Frontend 测试 17/17、系统 Chrome E2E 6/6，真实 Scrape、Map 和限制为 10 页的 Crawl 均可完成，Docker 冷停冷启也能恢复。以下数字只描述 `main@ddaf851` 的历史基线，不是修复后的最终证据。

但正式验收仍发现以下问题：

1. Firecrawl `HttpClient` 默认跟随重定向，可绕过 Crawl 分页 `next` 的同源校验。
2. 系统 DNS 解析没有被应用级 DNS 安全超时约束。
3. 正式运行的本地 `.env` 仍使用开发占位数据库口令。
4. 重复启动后 `foundationdb-init` 以退出码 1 结束。
5. 部分框架和代理错误不符合统一 JSON 错误契约。
6. Firecrawl 镜像内构建 SHA 为 `unknown`。
7. Crawl 轮询错误没有完整展示错误标题和 Trace ID，且缺少三次失败后暂停的组件级测试。
8. 原生 Microsoft Edge 尚未实测；前端主包仍有大包警告。

因此，已有通过项只能证明主流程基本可用，不能替代本 PRD 的安全、部署和发布门禁。

## 3. 目标

### 3.1 P0 目标：关闭发布阻断项

1. Firecrawl 的所有请求默认不自动跟随 HTTP 重定向。
2. 系统 DNS 与 DoH 共享一个有界的安全解析时限，并在无法确认公网地址时失败关闭。
3. 启动脚本拒绝弱口令和占位口令，且永不输出实际口令。
4. 首次启动、重复启动、冷停冷启时，所有必需服务健康，所有一次性初始化容器退出码为 0。

### 3.2 P1 目标：补齐正式交付一致性

1. 所有 `/api` 失败，包括 404、405、415 和 Backend 不可用时的网关错误，均返回统一 JSON。
2. Firecrawl 运行镜像可以追溯到固定 Git commit，不再显示 `unknown`。
3. Crawl 轮询错误展示可读标题、消息和 Trace ID，并有完整定时器行为测试。
4. Chrome 与原生 Edge 当前稳定版均完成同一套正式浏览器验收。

### 3.3 成功标准

- P0 和 P1 条目全部完成，不允许以“已知问题”或“后续优化”豁免。
- 修复后的完整 API E2E 连续运行 3 次全部通过。
- Docker 完整 `down → up` 后再次运行 API E2E 和浏览器 E2E，结果仍通过。
- 默认正式配置中不存在占位口令、非零退出的一次性容器或未知构建 SHA。
- 工作区干净，文档、契约、测试矩阵与实际行为一致。

## 4. 范围与优先级

| ID | 优先级 | 缺陷 | 发布要求 |
|---|---|---|---|
| BF-001 | P0 | Firecrawl 自动重定向绕过分页同源校验 | 必须修复 |
| BF-002 | P0 | 系统 DNS 不受安全解析超时约束 | 必须修复 |
| BF-003 | P0 | `.env` 使用占位数据库口令 | 必须修复 |
| BF-004 | P0 | `foundationdb-init` 重复启动退出 1 | 必须修复 |
| BF-005 | P1 | `/api` 框架/代理错误不是统一 JSON | 必须修复 |
| BF-006 | P1 | Firecrawl 构建 SHA 为 `unknown` | 必须修复 |
| BF-007 | P1 | Crawl 轮询错误信息和自动暂停测试不完整 | 必须修复 |
| BF-008 | P1 | 原生 Edge 正式测试缺失 | 必须补测 |
| BF-009 | P2 | 前端单个 JS 包超过 Vite 建议值 | 可在 P0/P1 后处理 |
| BF-010 | P2 | OpenAPI 仍有 3 个非阻断 lint warning | 可在 P0/P1 后处理 |

## 5. 明确不做

本修复版本不得引入：

- 登录、用户、角色、RBAC、JWT、OAuth、SSO 或 API Key 管理。
- 应用数据库、Repository Pattern、CQRS、消息总线或新微服务。
- Firecrawl 升级、切换到浮动 `main/latest` 或修改 `.vendor/firecrawl` 上游源码。
- 私网抓取开关、内网白名单或放宽 SSRF 防护。
- 新的抓取类型、批量抓取、定时任务、计费或多租户。
- 为了绕过测试而降低 Crawl 页数、接受失败终态或改用 mock 作为发布证据。

## 6. 详细需求

### 6.1 BF-001：禁止 Firecrawl 自动重定向

#### 问题

当前 typed `HttpClient` 使用默认处理器。即使 Crawl `next` 已校验 scheme、host、port、path、skip 和 limit，同源地址仍可返回 3xx，把后端带到未经校验的其他源。

#### 需求

1. Firecrawl typed `HttpClient` 必须显式设置 `AllowAutoRedirect=false`。
2. 本修复版本对 Firecrawl Scrape、Map、Crawl 创建和 Crawl 状态请求一律不跟随 3xx。
3. 任意 300～399 响应必须转换为：
   - HTTP 502；
   - `success=false`；
   - `error.code=UPSTREAM_INVALID_RESPONSE`；
   - 有可读中文消息和非空 Trace ID；
   - 不向浏览器暴露上游 `Location`、正文或堆栈。
4. 日志只记录操作名、状态码和 Trace ID，不记录响应正文、密钥或完整查询参数。

#### 必测用例

- 已校验的同源 Crawl `next` 返回 302 到跨域服务：API 返回 502，跨域服务收到 0 个请求。
- 302 到同源其他路径：仍拒绝，不隐式放宽路径规则。
- 301、302、303、307、308 均拒绝。
- 正常 200 分页继续聚合，连续 skip、limit、重复 next 和 500 页上限测试保持通过。

### 6.2 BF-002：系统 DNS 全链路有界并失败关闭

#### 问题

当前代码在创建 5 秒 linked timeout 之前等待系统 DNS。系统解析卡住时，用户配置的抓取超时无法约束 URL 安全校验阶段。

#### 需求

1. 在调用系统 DNS 前创建 linked cancellation token。
2. 系统 DNS、Fake-IP 判断和必要的 A/AAAA DoH 复核共享同一个总时限，默认不超过 5 秒。
3. 客户端主动取消时继续传播原始取消，不改写为安全错误。
4. DNS 安全时限耗尽但客户端未取消时，必须失败关闭：
   - HTTP 403；
   - `error.code=URL_NOT_ALLOWED`；
   - 消息说明“无法在安全时限内确认该域名解析到公网地址”；
   - 不调用 Firecrawl。
5. Socket、格式、DoH 非 2xx、无效 JSON、超大 DoH 响应仍保持失败关闭。

#### 必测用例

- 注入永不主动完成的系统 resolver，API 在允许误差内结束，不等待到 Nginx 320 秒。
- 系统 DNS 快速返回 Fake-IP、DoH 挂起时按同一个总时限结束。
- 系统 DNS 返回公网地址时不调用 DoH。
- 系统 DNS 返回私网、回环、链路本地、保留地址或云元数据地址时仍拒绝。
- 超时和拒绝响应均为统一 JSON，Firecrawl stub 请求数为 0。

### 6.3 BF-003：拒绝占位和弱数据库口令

#### 需求

1. `.env.example` 只能保留说明性占位值，不提交任何真实口令。
2. `up.sh` 遇到以下情况必须直接失败，不得只警告：
   - 空值；
   - `postgres`；
   - 当前示例占位值；
   - 长度少于 24 个字符。
3. 错误信息只说明字段不合格和修改位置，不回显实际值。
4. 本地 `.env` 权限应为仅当前用户可读写；脚本发现更宽权限时给出明确错误或安全收紧。
5. README 提供生成长随机值的方式，并提醒 `.env` 不得提交。
6. 正式验收前必须更新当前本地 `.env`；验证输出只能报告“非占位/长度合格”，不得打印内容。

#### 必测用例

- 缺少 `.env` 时，脚本可以创建模板，但必须停下并要求先设置口令。
- 四类弱值均非零退出。
- 合格值可继续启动，日志中不存在该值。
- `git ls-files .env` 无输出，常见密钥模式扫描无真实凭据。

### 6.4 BF-004：FoundationDB 初始化幂等

#### 约束

不得修改 `.vendor/firecrawl/docker-compose.yaml`。修复必须放在 `infra/firecrawl.override.yml` 和项目脚本中。

#### 需求

1. 通过 Compose override 覆盖 `foundationdb-init` 的一次性命令，使以下两种情况都退出 0：
   - 首次成功创建数据库；
   - 数据库已经存在。
2. 只接受已确认的“数据库已存在”结果，其他错误继续非零退出，不得使用无条件 `|| true`。
3. `up.sh` 必须等待一次性容器结束并检查退出码；退出码非 0 时整体启动失败并给出诊断命令。
4. 不删除 FoundationDB volume，不修改上游源码。

#### 必测用例

- 无旧 volume 的首次启动：`foundationdb-init` 为 `Exited (0)`。
- 保留 volume 后再次执行 `up.sh`：仍为 `Exited (0)`。
- `down.sh` 保留 volume，随后 `up.sh`：仍为 `Exited (0)`。
- 模拟非“已存在”的初始化错误：`up.sh` 非零退出。
- 其他必需容器保持 healthy/running，真实 Crawl 仍完成 10/10。

### 6.5 BF-005：统一所有 `/api` 错误

#### 需求

1. Backend 对 `/api` 未知路由、错误方法和不支持的 Content-Type 返回统一 JSON。
2. 新增并写入 OpenAPI 的错误码：
   - `NOT_FOUND`；
   - `METHOD_NOT_ALLOWED`；
   - `UNSUPPORTED_MEDIA_TYPE`；
   - `BACKEND_UNAVAILABLE`。
3. Nginx 必须拦截 Backend 连接失败产生的 502/503/504，并返回同一 envelope；`traceId` 可使用 Nginx request ID。
4. 所有错误响应设置正确的 `application/json`，不返回默认 HTML，不泄露内部地址或堆栈。
5. 前端把 `BACKEND_UNAVAILABLE` 显示为明确的 Backend 不可用提示。

#### 必测用例

| 请求 | 期望 |
|---|---|
| `GET /api/not-found` | 404 + `NOT_FOUND` JSON |
| `GET /api/scrape` | 405 + `METHOD_NOT_ALLOWED` JSON |
| `POST text/plain /api/scrape` | 415 + `UNSUPPORTED_MEDIA_TYPE` JSON |
| Backend 停止后 `GET /api/health` | 502/503/504 + `BACKEND_UNAVAILABLE` JSON |
| 超过 64 KiB 的分块请求 | 413 + `VALIDATION_ERROR` JSON |

### 6.6 BF-006：Firecrawl 构建来源可追溯

#### 需求

1. `bootstrap-firecrawl.sh` 继续校验固定 tag 和 commit。
2. `up.sh` 从实际 checkout 读取 commit，并通过 Compose build args 传给上游 Dockerfile 的 `GIT_SHA`。
3. 不允许人工维护第二个可能漂移的 SHA；运行时值必须来自已验证 checkout。
4. 构建后：
   - `/app/BUILD_SHA` 等于固定 commit；
   - `FIRECRAWL_BUILD_SHA` 等于同一 commit；
   - `.vendor/firecrawl` 工作树干净。
5. `DELIVERY_REPORT.md` 记录 tag、commit、镜像 ID 和验证命令，但不写秘密环境变量。

### 6.7 BF-007：Crawl 轮询错误完整可诊断

#### 需求

1. Crawl 状态查询失败时必须显示：
   - `UserFacingError.title`；
   - 可读消息；
   - Trace ID（存在时可复制）；
   - 当前重试次数。
2. 连续 3 次查询失败后停止自动轮询，只保留“继续查询”入口。
3. 点击“继续查询”后错误计数清零，并立即进行一次查询。
4. 查询成功后清空旧错误和失败计数。
5. completed/failed/cancelled 三个终态不得继续创建定时器。

#### 必测用例

- 使用 fake timers 精确验证三次失败后没有新的定时器或网络请求。
- 点击继续后立即查询并恢复轮询。
- 第一次或第二次失败后成功，计数清零。
- 错误标题、消息、Trace ID 和继续按钮均在组件测试中断言。

### 6.8 BF-008：补齐原生 Edge 验收

#### 需求

1. 在安装了 Microsoft Edge 当前稳定版的环境运行项目现有完整浏览器套件。
2. 使用 `PW_CHANNEL=msedge`，不得用 Chrome 结果替代或只以“同为 Chromium”放行。
3. Edge 必须覆盖真实 Scrape、安全 Markdown、超长内容下载、768/1024 布局、localStorage 和 3002 浏览器阻断。
4. 若正式验收环境没有 Edge，发布状态保持“验证未完成”，不得写成已通过。

### 6.9 BF-009：前端包体优化（P2）

在不影响 P0/P1 的前提下，按 Tab 对 Scrape、Map、Crawl、History 进行懒加载，或采用明确的 vendor chunk 策略。目标是生产构建中不存在超过 500 KiB 的单个 JS chunk。不得为了包体积移除安全渲染、错误处理或下载能力。

### 6.10 BF-010：OpenAPI lint 收口（P2）

补充 `info.license`，并根据实际行为为两个 Health 接口声明合理的错误响应。要求 Redocly lint 为 0 error，且不新增 warning；若仍保留 warning，必须逐条记录原因。

## 7. API 与数据契约变更

成功响应结构、请求路径和请求字段保持不变。

统一错误结构继续使用：

```json
{
  "success": false,
  "error": {
    "code": "BACKEND_UNAVAILABLE",
    "message": "Backend 当前不可用，请检查服务状态后重试。",
    "details": null,
    "traceId": "request-or-trace-id"
  }
}
```

需要同步更新：

- `contracts/openapi.yaml`；
- Backend 错误码；
- Frontend `ApiErrorCode` 和错误标题映射；
- `docs/03_API_AND_DATA_CONTRACT.md`；
- `docs/user-guide/TEST_MATRIX.md`。

## 8. 实施拆分与文件所有权

| 负责人 | 范围 | 主要文件 |
|---|---|---|
| A1 | BF-003、BF-004、BF-006、Nginx 代理错误 | `infra/**`、`scripts/**`、`.env.example` |
| A2 | BF-001、BF-002、Backend 统一错误 | `src/backend/**`、`tests/backend/**` |
| A3 | BF-005 前端映射、BF-007、BF-009 | `src/frontend/**` |
| A4 | 正式 API/UI E2E、Edge、测试矩阵和用户文档 | `tests/e2e/**`、`docs/user-guide/**` |
| A0 | OpenAPI、共享文档、集成、正式发布判定 | `contracts/**`、根目录、最终集成 |

集成顺序：

1. A0 先更新错误契约草案和测试期望。
2. 集成 A2 安全修复及 Backend 测试。
3. 集成 A1 部署、口令、初始化和 SHA 修复。
4. 集成 A3 前端错误与轮询修复。
5. 集成 A4 正式 E2E 和文档。
6. A0 执行全部发布门禁并更新交付报告。

## 9. 正式测试与发布门禁

### 9.1 证据规则

- `smoke-test.sh` 只用于快速诊断，不计入正式放行证据。
- 不接受测试报告中的历史数字、旧容器状态或文档中的“已验收”作为当前证据。
- 每个命令必须在目标 commit、目标 `.env` 和目标 Docker 栈上重新执行。
- 失败后重试成功时，必须保留首次失败原因和恢复依据；不得只保留最后一次绿色结果。

### 9.2 源码门禁

```bash
dotnet restore src/backend/CrawlerConsole.sln --locked-mode
dotnet build src/backend/CrawlerConsole.sln --configuration Release --no-restore
dotnet test src/backend/CrawlerConsole.sln --configuration Release --no-build
dotnet format src/backend/CrawlerConsole.sln --verify-no-changes

npm --prefix src/frontend ci
npm --prefix src/frontend run lint
npm --prefix src/frontend run test -- --run
npm --prefix src/frontend run build

npm --prefix tests/e2e ci
```

要求：全部退出 0；Backend 0 warning/0 error；依赖漏洞扫描无 high/critical，正式交付目标为 0 已知漏洞。

### 9.3 安全门禁

- BF-001 跨域 302 复现用例修复后必须证明攻击服务收到 0 个请求。
- BF-002 悬挂系统 DNS 和悬挂 DoH 均在总时限内失败关闭。
- 私网、回环、元数据、保留地址、IPv6 特殊地址继续拒绝。
- 64 KiB 普通和无 Content-Length 分块请求继续返回统一 413。
- 外站 HTML/Script 不执行，Markdown 外部图片不发起请求。
- 从独立 origin 对 `127.0.0.1:3002` 的 fetch、no-cors、预检、表单、beacon、img 和 script 攻击全部被代理拒绝。
- `.env` 未跟踪，日志和 Git 中没有真实凭据。

### 9.4 Docker 与恢复门禁

1. 执行完整 `./scripts/down.sh`，确认 8088 和 3002 关闭，volume 与 `.vendor/firecrawl` 保留。
2. 执行完整 `./scripts/up.sh`，不得使用 `--no-build` 代替。
3. 所有必需常驻服务 healthy/running；所有必需一次性服务 `Exited (0)`。
4. 单独停止 Firecrawl API：页面显示 Firecrawl 不可用；恢复后重新可用。
5. 单独停止 Backend：页面显示 Backend 不可用；恢复后重新可用。
6. 保持调试代理运行并 Recreate Firecrawl API，确认动态 DNS 后仍能访问 readiness。
7. 验证 Firecrawl tag、commit、镜像 SHA 和运行时 build SHA 一致。

### 9.5 正式业务 E2E

```bash
for run_number in 1 2 3; do
  ./tests/e2e/api-e2e.sh
done
```

每轮都必须：

- 真实 Scrape 返回非空 Markdown；
- 真实 Map 返回非空标准化 URL；
- Crawl 显式 `limit=10`，最终 completed 且返回 1～10 页；
- 私网拒绝、参数上限和统一错误结构通过；
- 不设置 `E2E_REQUIRE_CRAWL_COMPLETED=false`。

### 9.6 正式浏览器 E2E

```bash
PW_CHANNEL=chrome npm --prefix tests/e2e test
PW_CHANNEL=msedge npm --prefix tests/e2e test
```

Chrome 与 Edge 都必须全绿。另需真实页面完成 Map、Crawl 10/10、结果抽屉、剪贴板、MD/JSON 下载内容校验、历史刷新/回填/单删/清空。

### 9.7 并发与稳定性

- 10 个并发真实 Scrape 全部为 2xx，不允许假成功或空 Markdown。
- 100 个并发 `/api/health/live` 全部成功。
- 连续 50 个私网/元数据拒绝请求均在有界时间内返回 403。
- 验收窗口出现外部 TLS/DNS 故障时，记录为环境异常；环境恢复后仍必须重新执行完整三轮 E2E。

## 10. 发布与回滚

### 发布前

- P0/P1 全部关闭。
- OpenAPI、README、测试矩阵、PRD Traceability 和 Delivery Report 已同步。
- 当前 `.env` 使用合格口令且未被 Git 跟踪。
- 当前工作区干净，目标 commit 已记录。

### 发布后

- 保持 8088 只部署在本机或可信局域网，不直接暴露公网。
- 首次检查 `/api/health`、真实 Scrape、Map 和 Crawl。
- 保存构建 SHA、镜像 ID、命令结果摘要和失败恢复记录。

### 回滚原则

- 不得通过重新开启自动重定向、延长到无界 DNS、恢复占位口令或忽略非零初始化退出码来回滚。
- 若修复版本无法启动，可回滚应用镜像，但只能在隔离环境临时运行；正式发布状态恢复为 NO-GO。
- 回滚不得删除 Docker volumes、最近记录或 `.vendor/firecrawl`，除非另行获得明确授权。

## 11. 完成定义

只有同时满足以下条件才可把正式验收从 NO-GO 改为 GO：

- BF-001～BF-008 全部完成并有当前测试证据。
- 自动重定向绕过和悬挂 DNS 用例均由失败变为通过。
- 当前 `.env` 口令合格且未泄露。
- 冷启动和重复启动后没有非零退出的必需容器。
- Firecrawl build SHA 与固定 checkout commit 完全一致。
- `/api` 的 404、405、413、415 和网关故障均为统一 JSON。
- Chrome 与原生 Edge 正式套件全部通过。
- 连续 3 轮真实 API E2E 全部通过，冷启动后再通过 1 轮。
- 交付报告不引用 smoke 作为正式通过依据。
- Git 工作区干净，无未提交修复或生成物。

## 12. 实施与正式验收结果

2026-08-12 已按本 PRD 完成 BF-001～BF-010。正式结论由 **NO-GO 改为 GO**，详细命令结果与故障恢复证据见 [`DELIVERY_REPORT.md`](../DELIVERY_REPORT.md)。

| 门禁 | 最终结果 |
|---|---|
| Backend | locked restore、Release build 0 warning/0 error、119/119、format 全部通过 |
| Frontend | npm ci、lint、24/24、production build、audit 0 vulnerability；最大 chunk 345.82 kB |
| OpenAPI | Redocly 0 error / 0 warning |
| 环境与来源 | 当前 `.env` 合格、0600、未跟踪；Firecrawl checkout/BUILD_SHA/runtime SHA 全部一致 |
| 初始化 | 首次、重复、冷停冷启均 `foundationdb-init Exited (0)`；非零夹具被拒绝 |
| 正式 API E2E | 冷启动后额外一轮通过；最终连续 3/3 轮通过，每轮 Crawl completed 10/10 |
| 稳定性 | 100/100 live、50/50 私网/元数据拒绝、10/10 并发真实 Scrape |
| 故障恢复 | Firecrawl 停止/恢复与 Backend 停止/恢复均返回预期统一 JSON 并恢复健康 |
| 真实浏览器 | Chrome 151.0.7922.137：8/8；原生 Edge 151.0.4129.78：8/8 |
| 页面实看 | 首页打开即用，四个功能入口和三项健康状态可见，无登录入口，0 条页面 warning/error |

Smoke 只保留为快速诊断证据；正式 GO 依据是源码门禁、冷启动复验、连续三轮真实 API E2E、稳定性、故障注入以及 Chrome/原生 Edge 全套结果。
