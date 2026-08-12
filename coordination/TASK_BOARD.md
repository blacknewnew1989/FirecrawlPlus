# TASK BOARD

由 A0 持续更新。子代理不要直接修改。

## Phase 0 — Baseline

- [x] 阅读全部开发包。
- [x] 验证 OpenAPI。
- [x] 创建目标目录。
- [x] 创建首个 Git 提交。
- [x] 派发 A1～A4。

## A1 — Infrastructure

- [x] Firecrawl bootstrap。
- [x] Compose override 和共享网络。
- [x] App Compose。
- [x] up/down/logs/smoke scripts。
- [x] `.env.example`。
- [x] handoff。

## A2 — Backend

- [x] .NET solution。
- [x] URL safety validator。
- [x] Firecrawl client。
- [x] Health/Scrape/Map/Crawl endpoints。
- [x] 统一错误。
- [x] Backend tests。
- [x] handoff。

## A3 — Frontend

- [x] React/Vite/TS scaffold。
- [x] Status header。
- [x] Scrape UI。
- [x] Map UI。
- [x] Crawl UI/polling。
- [x] localStorage history。
- [x] safe Markdown/download。
- [x] Frontend tests/build。
- [x] handoff。

## A4 — QA & Docs

- [x] Test matrix。
- [x] API/E2E tests。
- [x] README。
- [x] User guide/troubleshooting。
- [x] handoff。

## Integration

- [x] Merge A1。
- [x] Merge A2。
- [x] Merge A3。
- [x] Merge A4。
- [x] Resolve API and network integration。
- [x] Run all builds/tests。
- [x] Run Docker smoke test。
- [x] Manual UI acceptance。
- [x] Create DELIVERY_REPORT.md。
- [x] Final commit。

## PRD final audit — 2026-08-12

- [x] Re-run strict Scrape/Map/Crawl acceptance with public targets and Crawl `limit=10`。
- [x] Remove the upstream Firecrawl API host port and add a browser-blocking loopback debug proxy。
- [x] Re-run Backend Release build and 99 tests。
- [x] Bound large Markdown/HTML previews while preserving complete exports。
- [x] Re-run the rebuilt Frontend, system Chrome security/768px checks, and Firecrawl-stop UI scenario。
- [x] Refresh PRD traceability and delivery evidence。
- [x] Create the final hardening commit。

## Formal delivery bug-fix release — 2026-08-12

- [x] 根据正式环境 NO-GO 结论编制 `docs/09_BUG_FIX_PRD.md`。
- [x] BF-001：禁止 Firecrawl 自动重定向并补绕过回归测试。
- [x] BF-002：为系统 DNS 和 DoH 增加统一安全超时。
- [x] BF-003：拒绝占位和弱数据库口令。
- [x] BF-004：使 FoundationDB 初始化幂等并检查一次性容器退出码。
- [x] BF-005～BF-008：统一错误、补构建 SHA、完善 Crawl 轮询、完成原生 Edge 验收。
- [x] BF-009～BF-010：拆分前端大包并把 OpenAPI lint 收口到 0 warning。
- [x] 执行连续三轮正式 API E2E、Chrome/Edge 全套和冷启动后复验。
- [x] 更新 OpenAPI、测试矩阵、可追溯矩阵和 Delivery Report；正式结论为 GO。

## Wikipedia DNS compatibility fix — 2026-08-12

- [x] 用原始繁体中文 URL 在真实 UI、BFF 和 Firecrawl 链路复现失败。
- [x] 证明中文路径编码正确，根因是 Firecrawl 容器收到污染 DNS 答案。
- [x] 新增不修改上游源码、无宿主机端口的 DoH DNS bridge。
- [x] 保持代理为空与私网防护开启，重建并验证两个抓取容器只使用 bridge。
- [x] 原始 URL 的 `/api/scrape` 返回 200、145528 字符 Markdown 和 410 条链接。
- [x] 完成真实页面回归、Backend 119/119、Frontend 24/24、构建、smoke 与 API E2E，并刷新 Delivery Report 证据。
