# 08 — 非目标、减法原则与必要边界

## 1. 本项目为何不做权限管理

本版本定位为本地或可信局域网工具。增加用户、角色、JWT、菜单权限和数据权限会显著扩大范围，但不会改善最核心的“输入 URL 并获取数据”体验。

因此明确：

- 页面打开即用。
- Backend 不检查用户身份。
- Firecrawl 自托管使用 `USE_DB_AUTHENTICATION=false`。
- 不建设 API Key 管理。
- 不建设管理后台。

## 2. 不要把必要运行边界误认为权限系统

以下必须保留：

- 拒绝访问本机、数据库、Redis、Docker 内部地址和云元数据地址。
- 限制 Crawl 页数和并发。
- 限制请求超时和输入大小。
- 不允许浏览器传任意 Cookie/Header/Proxy/Webhook。
- 不执行外站 HTML/JavaScript。

这些限制防止误操作和 SSRF，不涉及“谁有权限使用”。

## 3. 禁止过度设计

不要创建：

- `Domain`、`Application`、`Infrastructure` 四层模板，只为几个代理接口增加大量样板。
- 通用工作流引擎。
- 自研任务队列。
- 自研爬虫插件体系。
- 抽象 Repository，即使没有数据库。
- 大量接口只为“以后可换实现”。
- 单独的配置中心。
- 事件溯源。
- 多环境发布流水线。
- 完整审计中心。

## 4. 快速落地的取舍

- 最近记录：localStorage，而不是数据库。
- Crawl 任务：使用 Firecrawl job，而不是本项目队列。
- 状态更新：HTTP polling，而不是 WebSocket。
- UI：一个 SPA，而不是多页面后台。
- 部署：Bash + Docker Compose，而不是 K8s。
- API：Minimal API，而不是复杂分层框架。
- 错误处理：统一结构，但不建设错误码平台。

## 5. P0 变更控制

在 P0 完成前，任何新增功能必须回答：

> 不做它是否会导致 Scrape、Map、Crawl、部署或页面基本使用失败？

若答案是否定的，放入 P1，不要实现。

## 6. 对上游能力的诚实边界

默认自托管 Firecrawl 不是 Firecrawl Cloud 的全部能力。页面和 README 不得宣传已经支持：

- 高级反爬和自动验证码。
- 稳定抓取所有 Cloudflare 网站。
- Browser/Interact/Agent。
- 截图和复杂 actions。
- 登录态自动化。

本项目只保证把默认自托管 Scrape、Map、Crawl 能力做成易用页面。
