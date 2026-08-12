# DELIVERY REPORT

交付日期：2026-08-12

项目目录：`/Users/luobotou/Desktop/bachong`

修复基线：`main@ddaf85147bd7`

修复规范：[`docs/09_BUG_FIX_PRD.md`](docs/09_BUG_FIX_PRD.md)

修复实现提交：`a37bb4d019aedb186113c7b44413319649f811b6`

## 1. 正式结论

**GO。** `docs/09_BUG_FIX_PRD.md` 的 BF-001～BF-010 已实现并通过当前代码、Docker、真实 Firecrawl、系统 Google Chrome、原生 Microsoft Edge 和应用内页面实看验收。此前 NO-GO 的四个 P0 阻断项及四个 P1 证据缺口均已关闭，两个 P2 项也已完成。

该结论只适用于本机或可信局域网部署。项目没有登录、认证、授权或租户隔离，`8088` 不得直接暴露到公网。

## 2. 缺陷收口

| 缺陷 | 实施结果 | 当前证据 |
|---|---|---|
| BF-001 自动重定向 | Firecrawl typed client 显式 `AllowAutoRedirect=false`；任意 300～399 在读取正文前转为统一 502 | Backend 覆盖 300/301/302/303/307/308/399、同源其他路径、跨源 0 请求，以及 Scrape/Map/Crawl create/status |
| BF-002 DNS 总时限 | 系统 resolver、Fake-IP 判定和 DoH 共享 linked 总截止时间；超时失败关闭且不调用 Firecrawl | 不合作 resolver、Fake-IP + 挂起 DoH、客户端取消、公网免 DoH测试均通过 |
| BF-003 弱口令 | 新增环境校验器；拒绝空值、`postgres`、示例值和少于 24 字符；`.env` 自动收紧为 0600且不回显值 | 环境安全自测通过；当前 `.env` 合格、0600、未被 Git 跟踪 |
| BF-004 初始化退出码 | FoundationDB 首次创建和明确“已存在”均为 0；其他错误保持非零；`up.sh` 精确等待并检查一次性容器 | 首次、保留 volume 重复、冷停冷启均为 `Exited (0)`；非零夹具被拒绝 |
| BF-005 统一错误 | `/api` 的 404/405/413/415 及 Nginx 自身上游故障返回统一 JSON；Backend 自生成的 JSON 502/503/504 原样透传 | Backend/API E2E、隔离 Nginx 回归及真实 Backend 停机/恢复门禁通过 |
| BF-006 构建来源 | 从已验证、干净的 Firecrawl checkout 注入 SHA，启动后核对镜像文件和环境变量 | checkout、`/app/BUILD_SHA`、`FIRECRAWL_BUILD_SHA` 均为 `7666c1f9ae8720a6bba271e0f60b6a217f8a5210` |
| BF-007 Crawl 诊断 | 显示错误标题、消息、Trace ID 和失败次数；连续三次失败暂停；继续后立即查询；终态不再计时 | Vitest fake timers + 真实 API/Chrome/Edge Crawl 终态通过 |
| BF-008 原生 Edge | Chrome 与 Edge 使用同一套 8 条完整 Playwright 用例 | Chrome 151.0.7922.137：8/8；Edge 151.0.4129.78：8/8 |
| BF-009 前端包体 | 按功能懒加载并拆分稳定 vendor chunk | 生产构建最大单个 JS chunk 345.82 kB，无 Vite 大包警告 |
| BF-010 OpenAPI lint | 补 license 和健康/网关错误响应 | Redocly：0 error / 0 warning |

## 3. 源码与依赖门禁

### Backend

- .NET SDK 8.0.423 locked restore：通过。
- Release build：0 warning / 0 error。
- tests/backend：119/119 通过，0 failed / 0 skipped。
- `dotnet format --verify-no-changes`：通过。
- NuGet 直接与传递依赖漏洞检查：0 个已知漏洞。

### Frontend

- `npm ci`、ESLint、production build：通过。
- Vitest：24/24 通过。
- npm audit：0 vulnerability。
- 最大生产 JS chunk：345.82 kB；其余功能和 vendor 均已拆包。

### 契约、配置与脚本

- `contracts/openapi.yaml`：合法 OpenAPI 3.1，Redocly 0 error / 0 warning。
- App Compose 与 Firecrawl + override 合并配置：通过。
- 全部 Bash 脚本语法、`git diff --check`：通过。
- 环境安全、FoundationDB wait、Nginx gateway 三个自测脚本：通过。
- E2E `npm ci` / audit：通过，0 vulnerability；Chrome/Edge 均枚举 8 tests / 3 files。
- `.vendor/firecrawl`：精确 tag `v2.11.162`，commit `7666c1f9ae8720a6bba271e0f60b6a217f8a5210`，工作树干净，未修改上游源码。

## 4. Docker 与真实业务验收

### 启动、恢复与来源

- 完整冷停后，`8088` 与 `3002` 均关闭，Firecrawl checkout 和持久 volume 保留；随后 `./scripts/up.sh` 冷启动成功。
- FoundationDB 首次、保留 volume 重复及冷启动均为 `Exited (0)`。
- 当前 Firecrawl image ID：`sha256:935f309e12d514580515455b7f3c209c163bb400c6fc0e2b5c6cc8c349b51b07`。
- 当前 `/api/health`：Backend `ok`、Firecrawl `ok`、版本 `v2.11.162`。
- 保持调试代理与 Playwright 容器不变、只重建 Firecrawl API 后，API 容器 ID 变化，readiness 和完整健康检查恢复；证明没有缓存旧容器地址。

### 正式真实 E2E

- 冷启动后额外 API E2E：通过，真实 Crawl 10/10。
- 最终严格 smoke：Scrape 成功；Map 返回 20 条；Crawl completed 10/10。该结果只作为快速诊断证据。
- 随后连续三轮正式 `api-e2e.sh`：3/3 全部通过；每轮真实 Scrape Markdown 非空、Map 返回 10 条、Crawl completed 10/10，且未启用降级模式。
- 三轮同时覆盖回环/元数据拒绝、参数上限、404/405/415、普通与分块 413、统一 JSON Content-Type、Trace ID 以及内部信息/HTML/堆栈不泄漏。
- 有界稳定性：100/100 liveness、50/50 私网/元数据拒绝、10/10 并发真实 Scrape 全部通过；三批分别用时约 0、0、4 秒。

### 故障注入与恢复

- 停止 Firecrawl API：Backend 保持可用，`/api/health` 报告 Firecrawl unavailable，抓取返回统一 `503/FIRECRAWL_UNAVAILABLE`；恢复后健康和抓取重新通过。
- 停止 Backend：UI 保持 2xx，Health、未知路由和 Scrape 从首请求起均返回 `503/BACKEND_UNAVAILABLE` JSON 和非空 request ID；恢复 Backend 后健康检查通过。
- 隔离网关覆盖首个/第二个连接失败、连接重置、空响应、非法响应头、read timeout；全部规范化为 JSON。Backend 自己的 JSON 502/503/504 状态和正文均未被改写。

## 5. 真实浏览器与页面验收

- 系统 Google Chrome 151.0.7922.137：8/8 通过，约 1.1 分钟。
- 原生 Microsoft Edge 151.0.4129.78：同一套 8/8 通过，约 1.3 分钟。
- 覆盖真实 Scrape、Map、Crawl 10 页终态、结果抽屉、Markdown 复制、MD/JSON 下载内容、历史刷新/回填/单删/清空。
- 覆盖恶意 Markdown/HTML 不执行、远程 Markdown 图片不请求、超长内容只预览 200,000 字符但导出保留全量、1024/768px 可用性、页面不能读取 `3002`。
- 应用内浏览器实看：标题和四个功能入口完整；Web UI、Backend、Firecrawl 均显示可用；版本为 `v2.11.162`；无登录入口；页面控制台 0 条 warning/error。

## 6. 本地凭据处理说明

- 当前 `.env` 使用新的合格随机值，权限为 0600，未被 Git 跟踪，校验过程不输出值。
- 验收期间一次只读 Compose 诊断曾把**轮换前**的本地数据库口令展开到诊断输出。该值从未提交；发现后已立即轮换 `.env` 并同步现有本地 Postgres 凭据。当前口令未在输出、源码或提交中出现。
- `.env.example` 只保留会被启动脚本拒绝的说明性占位值；真实口令不得提交。

## 7. 保留边界

- 本项目没有认证；仅允许本机或可信局域网使用，不得公开暴露 `8088`。
- 最近记录只保存在当前浏览器 localStorage，且只存摘要；不跨设备同步。
- 目标站 robots、反爬、TLS、DNS 或页面兼容性仍可能导致单次抓取失败。
- Fake-IP 环境只在系统答案全部属于 `198.18.0.0/15` 时使用配置的 DoH 复核；无法确认公网地址时继续失败关闭。
- `127.0.0.1:3002` 是受保护的 CLI 调试代理，不是浏览器 API；前端仍只访问同源 `/api`。

## 8. 运行入口

- 控制台：<http://localhost:8088>
- 启动：`./scripts/up.sh`
- 真实冒烟：`./scripts/smoke-test.sh`
- 日志：`./scripts/logs.sh`
- 停止并保留 volumes：`./scripts/down.sh`
- PRD 可追溯矩阵：[`docs/PRD_TRACEABILITY.md`](docs/PRD_TRACEABILITY.md)
- 测试矩阵：[`docs/user-guide/TEST_MATRIX.md`](docs/user-guide/TEST_MATRIX.md)

交付时完整栈保持运行，`http://localhost:8088` 可直接打开。

## 9. 运行后兼容性修复（2026-08-12）

- 复现地址：`https://zh.wikipedia.org/wiki/中國共產黨中央委員會政治局常務委員會`。
- 根因：Firecrawl 两个抓取容器的普通 DNS 被改写到非 Wikimedia 地址；不是前端中文输入、JSON 序列化、BFF URL 校验或 Firecrawl 版本问题。
- 修复：Compose override 新增固定 digest、无宿主机端口的 DNS-over-HTTPS bridge；`api` 和 `playwright-service` 仅使用该 bridge，私网/保留地址拒绝保持开启。
- 隔离证明：验收时两个 Firecrawl 容器的 `PROXY_SERVER` 均为空，实际 DNS 均仅为 `172.30.53.53`，并解析到 DoH 返回的 Wikimedia 公网地址。
- 当前真实 API 结果：HTTP 200，标题为“中国共产党中央委员会政治局常务委员会 - 维基百科，自由的百科全书”，Markdown 145528 字符，链接 410 条。
- 当前真实页面结果：同一原始 URL 显示 HTTP 200、Markdown 146726 字符、416 条链接，并可预览、复制和下载。
- 回归结果：Backend 119/119、Frontend 24/24、生产构建和 lint 通过；完整 smoke 的 Scrape/Map/Crawl 10/10 通过，正式 API E2E 8/8 通过。
