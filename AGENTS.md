# AGENTS.md — 全局开发指令

## 一、任务定义

本仓库要开发一个可本地部署的 Firecrawl 网页数据控制台。Codex 的交付必须是可以运行的代码，而不是新的 PRD、原型图或只有接口空壳的项目。

优先级：

```text
可启动 > 核心流程可用 > 接口稳定 > 错误可理解 > 页面完成度 > 扩展能力
```

## 二、A0 主代理职责

A0 是唯一总负责人，必须：

1. 先阅读所有开发包文件。
2. 检查 `contracts/openapi.yaml` 是否自洽，只修正阻断实现的问题。
3. 创建目标仓库骨架并提交首个基线提交。
4. 并行派发 A1～A4；优先使用 Codex 多代理和独立 worktree。
5. 维护 `coordination/TASK_BOARD.md` 和 `coordination/DECISION_LOG.md`。
6. 控制共享文件，避免子代理互相覆盖。
7. 按规定顺序集成子代理结果。
8. 实际执行构建、测试、Docker 启动和真实抓取 smoke test。
9. 修复集成问题并生成 `DELIVERY_REPORT.md`。

若当前 Codex 入口无法自动创建子代理，A0 仍须把 A1～A4 拆成四个互不冲突的独立任务，供并行会话或 worktree 执行；不得因此退回成一个巨大串行任务。

## 三、技术约束

### 固定技术方案

- Backend：`.NET 8`、ASP.NET Core Minimal API、typed `HttpClient`、内置日志与异常处理。
- Frontend：React、TypeScript、Vite、Ant Design；尽量少依赖。
- Firecrawl：精确固定 `v2.11.162`，通过脚本克隆到 `.vendor/firecrawl`。
- UI 端口：`8088`。
- Firecrawl 本机调试端口：`127.0.0.1:3002`。
- 前端同源请求 `/api`，Nginx 代理到 Backend。
- Backend 通过共享 Docker Network 访问 `http://firecrawl-api:3002`。
- MVP 不建设应用数据库；最近记录由前端 `localStorage` 保存。

### 明确不实现

不得添加：

- 登录、注册、用户、角色、RBAC、权限中间件、菜单权限、数据权限。
- API Key 发放或管理页面。
- JWT、OAuth、OIDC、SSO、验证码。
- 应用数据库、Repository Pattern、Unit of Work。
- CQRS、MediatR、消息总线、微服务拆分。
- Kubernetes、Helm、Terraform。
- 多租户、计费、配额套餐、审批流。
- 为“将来可能需要”而提前建设的抽象层。

### 必须实现的最小运行边界

这不是权限系统，不得删除：

- URL scheme 校验。
- 对回环、私网、链路本地、保留地址和云元数据地址的拒绝。
- 请求体大小、URL 长度、抓取页数、深度、并发和超时上限。
- Markdown 安全渲染；禁止直接执行外站 HTML/Script。
- Firecrawl API 不能直接供浏览器调用。

## 四、开发规则

1. 优先简单、直接、可读的代码。
2. 不得修改 `.vendor/firecrawl` 中的上游源码；只允许 Compose override 和环境配置。
3. 不得使用浮动的 Firecrawl `main` 或 `latest` 作为唯一版本依据。
4. 所有前端调用必须符合 `contracts/openapi.yaml`。
5. Backend 返回统一错误结构，不把异常堆栈直接返回给浏览器。
6. 非阻断歧义由代理自行选择最简单方案，记录到决策日志，不等待用户确认。
7. 不以“需要进一步设计”为理由停止编码。
8. 不创建空实现、TODO 接口或假成功响应。
9. 不声称测试通过，除非实际执行并保存命令结果摘要。
10. 所有脚本使用 `set -Eeuo pipefail`，错误时给出清晰提示。
11. `.env`、密码、密钥不得提交；只提交 `.env.example`。
12. 依赖版本生成 lockfile，避免无锁安装。

## 五、文件所有权

详见 `coordination/FILE_OWNERSHIP.md`。核心规则：

- A0：共享契约、根目录、最终集成。
- A1：`infra/**`、`scripts/**`、部署相关文件。
- A2：`src/backend/**`、后端测试。
- A3：`src/frontend/**`、前端测试。
- A4：`tests/e2e/**`、用户文档、验收脚本审查。

子代理不得修改不属于自己的文件。需要修改共享契约时，只在 handoff 中提出，由 A0 统一处理。

## 六、最低测试命令

最终仓库至少必须支持：

```bash
dotnet test
npm --prefix src/frontend ci
npm --prefix src/frontend run build
./scripts/bootstrap-firecrawl.sh
./scripts/up.sh
./scripts/smoke-test.sh
```

A0 可根据实际目录调整命令，但必须在根 `README.md` 中给出一套真实可执行的命令。

## 七、完成定义

只有同时满足以下条件才算完成：

- 前后端和 Firecrawl 均可启动。
- `/api/health` 可反映 Firecrawl 可用性。
- 单页抓取真实返回 Markdown。
- Map 真实返回 URL 列表。
- Crawl 可创建任务并轮询到完成或明确失败。
- 页面无登录入口，打开即用。
- 结果可复制并下载 Markdown/JSON。
- 前端不会直接渲染未清洗的外站 HTML。
- 核心测试通过。
- `README.md`、`.env.example`、部署脚本和 `DELIVERY_REPORT.md` 完整。
