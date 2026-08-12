# E2E 验收测试

这些测试面向已启动的完整 Docker 栈，默认地址为 `http://127.0.0.1:8088`。脚本不会启动、停止、重建或清理服务；需要改变容器状态的门禁必须由 A0 在明确的发布窗口执行。

## 前置检查

```bash
bash -n tests/e2e/*.sh
npm --prefix tests/e2e ci
npm --prefix tests/e2e run test -- --list
```

除 `curl`、`jq` 和系统 `mktemp` 外，API/稳定性脚本不引入额外运行依赖；`api-e2e.sh` 还使用系统 `dd` 构造无 `Content-Length` 的分块超限请求。

## API 与 Crawl E2E

```bash
./tests/e2e/api-e2e.sh
```

脚本验证 UI 入口、Health、私网 URL、Crawl 参数上限、404、405、415、分块 413，以及真实 Scrape、Map 和 Crawl。每个 API 响应都会校验状态、JSON Content-Type 和契约字段；错误响应还会检查 Trace ID 与内部地址/HTML/堆栈泄漏。Crawl 显式使用 `limit=10`，持续轮询到明确终态；正式门禁要求 `completed`、1～10 页且至少一页 Markdown 非空。

Scrape 默认使用 `https://example.com`，Map/Crawl 默认使用 `https://docs.firecrawl.dev`。仅用于诊断目标站异常时可运行：

```bash
E2E_REQUIRE_CRAWL_COMPLETED=false ./tests/e2e/api-e2e.sh
```

这个降级模式不能作为 BF-007 或正式发布的 Crawl 成功证据。正式发布需按 PRD 连续执行三轮，且不能设置该变量。

## Backend 停机网关 E2E

确认 Frontend/Nginx 仍在运行、只停止 Backend 后执行：

```bash
./tests/e2e/gateway-error-e2e.sh
```

脚本先确认 UI 仍为 2xx，再验证 Health、未知路由和 Scrape 都返回 502/503/504、`application/json`、`BACKEND_UNAVAILABLE` 和非空 Trace ID，并拒绝 HTML 与内部诊断泄漏。脚本本身不会停止或恢复 Backend；A0 验收后必须恢复 Backend 并重新确认 `/api/health`。

## 有界并发稳定性

```bash
./tests/e2e/stability-e2e.sh
```

脚本并发执行 100 个 `/api/health/live`、50 个回环/云元数据拒绝请求和 10 个真实 Scrape。三批分别要求：全部 2xx 且 liveness 正确；全部 403 `URL_NOT_ALLOWED`；全部 2xx 且 Markdown 非空。每个请求和整批都有时间上限，失败会返回非零，但不会触碰共享栈。可覆盖：

```bash
E2E_BASE_URL=http://127.0.0.1:8088 \
E2E_SCRAPE_URL=https://example.com \
E2E_STABILITY_SCRAPE_TIMEOUT_SECONDS=120 \
./tests/e2e/stability-e2e.sh
```

## Chrome 与原生 Edge

```bash
PW_CHANNEL=chrome npm --prefix tests/e2e run test
PW_CHANNEL=msedge npm --prefix tests/e2e run test
```

两个命令必须运行同一套用例，不能用 Playwright Chromium 或 Chrome 结果代替原生 Edge。套件覆盖：

- 真实 Scrape、Map、Crawl 10 页上限与终态轮询；
- MD/JSON 下载内容、剪贴板、结果抽屉与最近记录刷新/回填/单删/清空；
- Markdown/HTML 安全、超长内容全量下载、768/1024 布局和 localStorage 摘要；
- Backend 不可用错误映射和浏览器对 `127.0.0.1:3002` 的读取阻断。

正式环境未安装 Microsoft Edge 或 Edge 命令失败时，BF-008 状态必须保留“验证未完成”，不得把同为 Chromium 内核写成已通过。

测试地址和目标可通过 `E2E_BASE_URL`、`E2E_SCRAPE_URL`、`E2E_MAP_URL`、`E2E_CRAWL_URL` 覆盖。失败证据保存在 `tests/e2e/test-results/`，该目录不应提交。

## Docker、构建 SHA 与初始化人工门禁

以下操作不由 E2E 脚本自动改变环境，A0 应在发布窗口验证并保存当前证据：

1. 首次启动、保留 volume 的重复 `up.sh`、`down.sh` 后再启动，`foundationdb-init` 均为 `Exited (0)`。
2. `.vendor/firecrawl` 为干净的固定 tag/commit；运行容器 `/app/BUILD_SHA` 和 `FIRECRAWL_BUILD_SHA` 均等于该 commit。
3. Backend 停机时运行网关脚本，恢复后重跑 API 和浏览器套件。
4. Chrome 与原生 Edge 当前稳定版分别全量运行；记录版本、命令、结果和失败恢复依据。
