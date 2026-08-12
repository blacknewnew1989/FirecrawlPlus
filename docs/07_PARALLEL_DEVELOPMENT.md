# 07 — 主代理与子代理并行开发方案

## 1. 代理结构

```text
A0 主代理 / 总集成
├── A1 基础设施与 Firecrawl 部署
├── A2 .NET Backend / BFF
├── A3 React Frontend
└── A4 测试、验收与用户文档
```

推荐模型分配：

| 代理 | 建议等级 | 原因 |
|---|---|---|
| A0 | Sol 高 / 最强 coding 模型 high | 架构冻结、冲突解决、真实集成 |
| A1 | Sol 中 | Docker、脚本、网络和诊断 |
| A2 | Sol 中或高 | URL 安全、上游适配和 API |
| A3 | Terra 高或同等级前端模型 | UI、交互、状态管理 |
| A4 | Terra 中 | 测试、smoke、README 与验收 |

最高不超过 Sol 高。A0 不应把所有编码都自己完成；它的重点是契约、拆分、集成和修复。

## 2. Phase 0：A0 冻结基线

A0 首先完成：

- 初始化 Git。
- 创建目标目录。
- 将开发包文档保留在仓库中。
- 检查 OpenAPI。
- 建立 `.gitignore`。
- 创建最小根 `README.md` 占位，但不写假完成状态。
- 创建首个提交：`chore: bootstrap crawler console`。

随后立即派发 A1～A4。

## 3. 并行工作方式

优先使用独立 worktree：

```text
worktrees/a1-infra
worktrees/a2-backend
worktrees/a3-frontend
worktrees/a4-qa-docs
```

建议分支：

```text
agent/a1-infra
agent/a2-backend
agent/a3-frontend
agent/a4-qa-docs
```

如果 Codex 内置多代理自动管理 worktree，则使用内置能力，不需要重复手工建立。

## 4. 并行依赖控制

### A1

完全依赖文档和环境契约，可立即开始。

### A2

以 `contracts/openapi.yaml` 为准，不等待前端。

### A3

以 OpenAPI 和 `response_examples.json` 为准，先用 mock 数据开发，不等待 Backend 完成。

### A4

先编写测试矩阵、Stub、smoke 脚本框架和 README 结构；在 A1～A3 集成后补齐真实命令并执行。

## 5. 冲突控制

- 子代理不得修改根 `AGENTS.md`、`contracts/openapi.yaml`、`coordination/**`。
- A1 不修改 Backend/Frontend 源码。
- A2 不修改前端和部署脚本。
- A3 不修改后端和部署脚本。
- A4 不大幅重写生产代码；发现问题写入 handoff，由 A0 或对应代理修复。
- 共享变更只由 A0 处理。

## 6. 子代理完成时必须提供

每个子代理创建自己的 handoff 文件：

```text
handoffs/A1.md
handoffs/A2.md
handoffs/A3.md
handoffs/A4.md
```

内容使用 `coordination/HANDOFF_TEMPLATE.md`，必须包含：

- 改了什么。
- 实际运行了哪些命令。
- 测试结果。
- 未解决问题。
- 需要 A0 处理的共享变更。
- 推荐合并顺序或注意事项。

## 7. 集成顺序

A0 建议按以下顺序合并：

1. A1 Infrastructure。
2. A2 Backend。
3. A3 Frontend。
4. A4 Tests/Docs。

原因：先建立运行底座和网络，再接 API，再接 UI，最后让测试和文档与最终代码对齐。

## 8. A0 集成后的工作

- 修正 Compose service 名称、端口和网络别名。
- 确认前端 `/api` 与后端路径一致。
- 确认后端 Firecrawl Base URL 一致。
- 运行全部构建测试。
- 启动 Firecrawl 和应用。
- 做真实 Scrape/Map/Crawl。
- 只修复 P0 阻断问题；不在最后阶段新增 P1 功能。
- 生成 `DELIVERY_REPORT.md`。

## 9. 自主决策规则

代理遇到以下情况无需询问：

- 组件命名。
- 文件组织小调整。
- 同等依赖选择。
- UI 间距和细节。
- 轻微字段兼容。

必须记录但继续开发：

- OpenAPI 需要修正。
- Firecrawl 实际响应与文档不同。
- 某个目标站点不支持 Crawl。
- 某个依赖版本不兼容。

只有遇到无法继续编码的硬阻断才报告；仍应先完成不受影响的部分。
