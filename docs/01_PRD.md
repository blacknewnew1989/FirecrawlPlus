# 01 — 产品需求文档（PRD）

## 1. 产品名称

暂定名：**Local Web Data Console**  
内部简称：**Crawler Console**

## 2. 背景与问题

需要一个本地网页数据工具，让使用者不必写爬虫代码，也不必直接理解 Firecrawl API，只需在浏览器输入网址即可：

- 获取适合阅读或交给大模型使用的 Markdown。
- 获取网页 HTML、链接和基础元数据。
- 发现网站中的 URL。
- 发起小规模整站抓取并查看结果。

Firecrawl 作为底层抓取引擎。本项目只提供一个轻量、易用、稳定的页面和 BFF，不重复实现浏览器抓取、任务队列或网页解析引擎。

## 3. 目标

### P0 目标

1. Docker 一键启动。
2. 无需登录，打开页面即可使用。
3. 单页 Scrape、站点 Map、整站 Crawl 三条主流程均可真实运行。
4. 前端只连接本项目 BFF，不直接暴露 Firecrawl API。
5. 能复制、查看和下载抓取结果。
6. 错误信息能说明是输入问题、Firecrawl 不可用、目标站点失败还是超时。

### 成功标准

- 新环境按 README 执行部署命令后，不需要改代码即可运行。
- 使用 `https://example.com` 能抓取到非空 Markdown。
- 使用一个公开文档站点能返回 Map URL 列表。
- 发起限制为 10 页的 Crawl 能展示任务状态，并在成功后展示页面结果。
- 刷新浏览器后仍能看到最近使用记录。

## 4. 用户与使用场景

本版本面向可信本地或局域网使用者，不做账号隔离。

典型场景：

- 将文章转换为 Markdown 后复制给 AI。
- 快速查看某个 URL 是否能被抓取。
- 获取网站中与某个关键词相关的 URL。
- 抓取一个小型文档站或新闻栏目。
- 下载 JSON，交给后续系统处理。

## 5. 核心功能

### 5.1 系统状态

页面顶部显示：

- Web UI：可用。
- Backend：可用/不可用。
- Firecrawl：可用/不可用。
- Firecrawl 目标版本：`v2.11.162`。
- 最近一次检查时间。

点击“重新检查”立即刷新。

### 5.2 单页抓取 Scrape

输入：

- URL，必填。
- 输出格式：Markdown 默认，可选 HTML、Links。
- 仅保留正文：默认开启。
- 缓存时长：默认 5 分钟；高级设置。
- 超时：默认 60 秒；高级设置。

操作：

- “开始抓取”。
- 请求中按钮进入 loading，避免重复提交。
- 可取消前端等待，但不建设后台取消系统。

输出：

- 成功/失败状态。
- 标题、描述、来源 URL、HTTP 状态、语言等元数据。
- Markdown 预览。
- Markdown 原文。
- HTML 原文只以代码文本显示，不直接注入 DOM。
- 链接列表。
- 一键复制 Markdown。
- 下载 `.md`。
- 下载完整标准化 JSON。

### 5.3 站点 Map

输入：

- 根 URL。
- 搜索关键词，可空。
- 最大结果数，默认 500，最大 5000。

输出：

- URL 总数。
- 表格列：标题、URL、描述。
- 表格内本地过滤。
- 复制全部 URL。
- 下载 CSV 或 JSON；P0 至少实现 JSON，CSV 可在实现简单时一并完成。

### 5.4 整站 Crawl

输入：

- 根 URL。
- 最大页数：默认 50，范围 1～500。
- 最大深度：默认 2，范围 0～5。
- 最大并发：默认 2，范围 1～5。
- Include Paths：可选，每行一条。
- Exclude Paths：可选，每行一条。
- 每页只保留正文：默认开启。

流程：

1. 创建 Crawl 任务。
2. BFF 返回标准化 job ID。
3. 前端每 2 秒查询一次状态。
4. 状态显示：queued/scraping/completed/failed/cancelled。
5. 展示 completed、total 和当前进度百分比。
6. 完成后显示结果列表。
7. 失败后显示 Firecrawl 返回的可读错误。

输出：

- 每页标题、URL、HTTP 状态、Markdown 长度。
- 点击后查看该页 Markdown。
- 下载本次 Crawl 的标准化 JSON。

P0 不做 Crawl 任务跨设备历史、不建设任务数据库，也不做 WebSocket。

### 5.5 最近记录

保存在浏览器 `localStorage`：

- 最多 30 条。
- 类型：scrape/map/crawl。
- URL。
- 创建时间。
- 成功或失败状态。
- Crawl job ID（如果有）。
- 仅保存摘要，不在 localStorage 保存大型完整 HTML 或 Markdown。

支持：

- 点击记录重新填充表单。
- 单条删除。
- 清空全部。

### 5.6 错误处理

页面必须区分：

- URL 格式错误。
- URL 指向本机或私网地址。
- Firecrawl 未启动。
- Firecrawl 返回目标网页失败。
- 请求超时。
- Crawl 任务失败。
- Backend 未启动。

不得只显示 `Request failed` 或原始堆栈。

## 6. 页面信息架构

单页应用，不需要路由也可完成。建议使用顶部状态栏和四个主 Tab：

1. 单页抓取
2. 站点 Map
3. 整站抓取
4. 最近记录

不出现登录页、用户菜单、管理员菜单或权限提示。

## 7. 非功能要求

### 可用性

- 中文界面。
- 表单保留上一次输入。
- 关键操作具备 loading、成功和失败状态。
- 大段 Markdown 使用虚拟化不是 P0；先保证稳定滚动。

### 兼容性

- Chrome、Edge 当前稳定版本。
- 桌面优先，宽度 1024px 以上体验完整。
- 768px 仍应可用，不要求手机端深度优化。

### 性能与资源

- 前端不加载整个 Firecrawl 原始内部日志。
- Crawl 最大页数默认 50、上限 500。
- 单页请求超时最大 60 秒。
- 页面不得因为大型 Markdown 阻塞整个 UI；可对预览做长度提示，但下载保留完整数据。

### 可维护性

- BFF 对 Firecrawl 响应做标准化，前端不依赖上游字段大小写。
- Firecrawl 版本和项目代码解耦，不修改上游源码。
- 所有配置来自环境变量。

## 8. 版本范围

### P0：必须完成

- 系统状态。
- Scrape。
- Map。
- Crawl 创建与轮询。
- Markdown 安全预览。
- 复制与 JSON/Markdown 下载。
- localStorage 最近记录。
- Docker 部署和 smoke test。

### P1：P0 完成后才考虑

- Batch Scrape。
- JSON Schema 结构化提取。
- 结果本地全文搜索。
- Crawl 取消。
- Firecrawl 队列持久化与备份脚本。
- 导出 CSV。

### P2：本开发包不实施

- 账号、权限、多租户。
- 云端 Firecrawl 回退。
- 代理池管理。
- 定时任务。
- 高级反爬和验证码处理。
- 浏览器交互与登录态自动化。

## 9. 交付物

- 可运行源代码。
- `README.md`。
- `.env.example`。
- Dockerfile 和 Compose 文件。
- Firecrawl bootstrap/up/down/logs/smoke-test 脚本。
- OpenAPI 文档。
- 自动化测试。
- `DELIVERY_REPORT.md`，写明实际运行过的命令和结果。
