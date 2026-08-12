# Firecrawl Local Console — Codex 开发包

版本：`DevPack 1.0`  
目标底座：`Firecrawl v2.11.162`  
目标形态：本地部署的网页数据控制台，输入 URL 后可直接获得 Markdown、HTML、链接、站点 URL 列表和整站抓取结果。

## 1. 使用方法

1. 新建一个空 Git 仓库。
2. 将本开发包全部内容解压到仓库根目录。
3. 在 Codex 中打开该仓库。
4. 将 `START_PROMPT.txt` 的内容作为第一次指令发送给 Codex。
5. 由 A0 主代理读取全部文档，创建项目骨架，并并行派发 A1～A4 子代理。
6. 最终以 `./scripts/up.sh` 能启动完整系统、`./scripts/smoke-test.sh` 通过为交付标准。

不要先让 Codex重新写一份方案。这个开发包已经完成需求、接口、架构和分工设计，Codex 应直接进入编码。

## 2. 最终要做出的产品

浏览器打开：

```text
http://localhost:8088
```

页面包含：

- 单页抓取：输入 URL，返回标题、Markdown、HTML、链接和元数据。
- 站点地图：获取站点 URL 列表并支持搜索、复制和导出。
- 整站抓取：设置页数、深度和路径规则，查看任务进度和结果。
- 最近记录：保存在浏览器 `localStorage`，不建设用户系统或应用数据库。
- 系统状态：显示前端、BFF 和 Firecrawl 是否可用。

## 3. 本版本的明确约束

### 明确不做

- 登录、注册、退出。
- 用户、部门、租户、角色、RBAC、菜单权限、数据权限。
- 应用 API Key 管理、令牌发放、审批或授权流程。
- 验证码、短信、邮件、SSO。
- 业务数据库、用户历史数据库、后台管理中心。
- Kubernetes、服务网格、事件总线、DDD、CQRS、插件平台。
- 对 Firecrawl 源码进行长期 Fork。
- 默认自托管 Firecrawl 不支持的 Agent、Interact、高级反爬、截图和页面动作。

### 必须保留的最小边界

这些不是权限管理，而是防止本机被错误请求拖垮：

- URL 仅允许 `http` 和 `https`。
- 默认拒绝 `localhost`、回环地址、私网 IP、链路本地地址和云元数据地址。
- 限制单页超时、整站页数、深度和并发。
- 不允许前端传入任意代理、Cookie、Authorization Header 或 Webhook。
- Firecrawl API 不直接暴露给浏览器，前端只访问本项目 BFF。

## 4. 技术栈

- 前端：React + TypeScript + Vite + Ant Design。
- 后端：ASP.NET Core 8 Minimal API。
- 爬虫底座：Firecrawl `v2.11.162`，Docker Compose 自托管。
- 反向代理：前端容器内 Nginx，同源转发 `/api`。
- 状态保存：浏览器 `localStorage`，MVP 不增加应用数据库。
- 部署：Ubuntu 优先，Docker Engine + Docker Compose v2。

## 5. 文档优先级

出现冲突时按以下顺序执行：

1. `AGENTS.md`
2. `docs/01_PRD.md`
3. `contracts/openapi.yaml`
4. `docs/02_ARCHITECTURE.md`
5. `docs/03_API_AND_DATA_CONTRACT.md`
6. `docs/04_UI_UX_SPEC.md`
7. 其他文档

A0 可以修正文档中的明显技术错误，但必须写入 `coordination/DECISION_LOG.md`，不得默默改变产品范围。

## 6. 开发包目录

```text
.
├── AGENTS.md
├── START_PROMPT.txt
├── README_FIRST.md
├── docs/
│   ├── 01_PRD.md
│   ├── 02_ARCHITECTURE.md
│   ├── 03_API_AND_DATA_CONTRACT.md
│   ├── 04_UI_UX_SPEC.md
│   ├── 05_DEPLOYMENT.md
│   ├── 06_TEST_AND_ACCEPTANCE.md
│   ├── 07_PARALLEL_DEVELOPMENT.md
│   └── 08_NON_GOALS_AND_GUARDRAILS.md
├── agents/
│   ├── A0_MASTER.md
│   ├── A1_INFRA.md
│   ├── A2_BACKEND.md
│   ├── A3_FRONTEND.md
│   └── A4_QA_DOCS.md
├── contracts/
│   ├── openapi.yaml
│   ├── env.example
│   ├── firecrawl_requests.http
│   ├── response_examples.json
│   └── TARGET_REPO_TREE.txt
└── coordination/
    ├── TASK_BOARD.md
    ├── FILE_OWNERSHIP.md
    ├── HANDOFF_TEMPLATE.md
    └── DECISION_LOG.md
```

## 7. 最终验收的一句话标准

在一台安装了 Docker Compose v2 的 Ubuntu 主机上，执行：

```bash
cp .env.example .env
./scripts/up.sh
./scripts/smoke-test.sh
```

随后访问 `http://localhost:8088`，无需登录即可完成一次单页抓取、一次站点 Map 和一次最多 10 页的 Crawl，并能复制或下载结果。
