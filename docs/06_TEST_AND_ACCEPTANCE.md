# 06 — 测试与验收

## 1. 测试策略

目标是用最少但有效的测试防止核心流程失效，不建设庞大测试平台。

测试分四层：

1. Backend 单元测试。
2. Backend API 集成测试，Firecrawl 使用 Stub。
3. Frontend 构建和少量关键逻辑测试。
4. Docker 真实 smoke test。

## 2. Backend 必测

### URL 安全

至少覆盖：

- 合法公网 HTTPS 域名通过。
- `localhost` 拒绝。
- `127.0.0.1` 拒绝。
- `::1` 拒绝。
- `10.0.0.1` 拒绝。
- `172.16.0.1` 拒绝。
- `192.168.1.1` 拒绝。
- `169.254.169.254` 拒绝。
- `file:///etc/passwd` 拒绝。
- URL 内用户名密码拒绝。
- 超长 URL 拒绝。

DNS 测试必须可注入 resolver，避免单元测试依赖公网 DNS。

### 参数校验

- Crawl limit 0 和 501 拒绝。
- depth 6 拒绝。
- concurrency 6 拒绝。
- timeout 超范围拒绝。
- formats 非法值拒绝。

### Firecrawl 适配

- `sourceURL` 标准化为 `sourceUrl`。
- Map 字符串列表与对象列表都能解析。
- 上游非 JSON 返回 `UPSTREAM_INVALID_RESPONSE`。
- Firecrawl 不可连接返回 503。
- 上游超时返回 504。

## 3. Frontend 必测

可使用 Vitest；只测关键逻辑：

- localStorage 损坏时恢复。
- 最近记录最多 30 条。
- 下载文件名清理。
- Crawl 终态时停止轮询。
- API 错误能转为用户可读文案。

不要求为每个 Ant Design 组件写快照测试。

## 4. API 集成测试

使用 `WebApplicationFactory` 和 fake `IFirecrawlClient` 或 Stub HTTP Server，验证：

- `/api/health`
- `/api/scrape`
- `/api/map`
- `/api/crawls`
- `/api/crawls/{id}`
- 统一错误结构。

## 5. 真实 Smoke Test

必须在 Docker 环境执行，并在 `DELIVERY_REPORT.md` 记录：

```bash
./scripts/up.sh
./scripts/smoke-test.sh
```

Scrape 验收：

- `success=true`。
- `data.markdown` 非空。
- `metadata.statusCode` 存在或目标确实未提供。

Map 验收：

- HTTP 成功。
- 默认使用公开文档站 `https://docs.firecrawl.dev`。
- 返回非空 `links` 数组，`count > 0` 且与数组长度一致。

Crawl 验收：

- 默认使用 `https://docs.firecrawl.dev`，显式发送 `limit=10`。
- 成功获得 job ID。
- 状态轮询响应结构正确。
- 最终为 `completed`，`completed` 为 1～10，并返回非空页面结果。
- 对特定目标站的可移植性诊断可显式设置 `E2E_REQUIRE_CRAWL_COMPLETED=false`，但该降级结果不能作为 PRD 成功标准的完成证据。

### Firecrawl 调试端口安全验收

- 合并 Compose 配置中上游 `api` 没有宿主机发布端口，只有 `firecrawl-debug-proxy` 发布 `127.0.0.1:3002`。
- 不带 `X-Crawler-Console-Debug: 1` 请求 `3002` 返回 403；带标头的本机 readiness CLI 请求成功。
- 错误 Host、带 `Origin` 的 POST、CORS `OPTIONS` 预检都返回 403，响应不含 `Access-Control-Allow-*`。
- 用真实 Chrome 从非同源页面尝试 `fetch`/`no-cors`/表单或 beacon，不能让 Firecrawl 执行请求。
- 保持调试代理 Running、实际 Recreate `api` 后再次执行 `up.sh`，确认 Docker DNS 动态重解析生效，readiness 和全栈启动通过。
- 保护代理上线后重跑完整 Health、Scrape、Map、Crawl 和 UI 回归，确认 BFF 内网主链路未受影响。

最终栈已直接通过上述安全门禁及连续启动场景；修复后严格 smoke 为 Map 20、Crawl 10/10，API E2E 为 Map 10、Crawl 10/10。

## 6. UI 人工验收

A0 在交付前检查：

- 页面打开无登录步骤。
- Firecrawl 停止时，状态栏明确显示不可用。
- 单页抓取成功时可切换预览/原文/链接。
- Markdown 复制成功提示。
- 下载的 MD 和 JSON 能打开。
- Map 表格可过滤。
- Crawl 可显示进度和结果。
- 刷新后最近记录仍在。
- 外站 HTML 未被执行。
- 1024px 宽度无关键内容遮挡。
- 768px 宽度仍可完成三条主流程，可以使用表格内横向滚动。

最终栈已用系统 Google Chrome 151.0.7922.137 和原生 Microsoft Edge 151.0.4129.78 分别完成同一套自动化 8/8。覆盖真实 Map/Crawl/复制/导出/历史工作流、超长内容全量下载、768px 可用性和页面直连 `3002` 失败；不以 Chromium 或 Chrome 结果替代原生 Edge 证据。应用内页面实看同时确认首页四个功能入口、三项健康状态和无登录入口真实可见，页面控制台无 warning/error。

## 7. 构建验收

至少执行：

```bash
dotnet restore
dotnet build --no-restore
dotnet test --no-build
npm --prefix src/frontend ci
npm --prefix src/frontend run lint
npm --prefix src/frontend run test -- --run
npm --prefix src/frontend run build
docker compose --project-directory "$PWD" --env-file .env.example -f infra/docker-compose.app.yml config
PORT=127.0.0.1:3002 FIRECRAWL_HOST_PORT=127.0.0.1:3002 INTERNAL_PORT=3002 \
docker compose \
  --project-directory "$PWD/.vendor/firecrawl" \
  --env-file "$PWD/.env.example" \
  -f "$PWD/.vendor/firecrawl/docker-compose.yaml" \
  -f "$PWD/infra/firecrawl.override.yml" \
  config
```

命令可根据生成项目微调，但不能省略前后端构建和真实 smoke test。

## 8. 不需要的质量门禁

- 不要求覆盖率达到固定百分比。
- 不建设 SonarQube。
- 不设置多级审批。
- 不要求 GitHub Actions 才能本地运行。
- 不因非关键 lint 警告阻断首次可用版本，但最终应消除明显错误。
