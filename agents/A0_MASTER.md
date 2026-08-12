# A0 主代理任务书

你是本项目总负责人和最终集成人。

## 必须完成

1. 阅读根 `AGENTS.md` 和所有开发包文件。
2. 检查并冻结 `contracts/openapi.yaml`。
3. 创建目标项目骨架和首个提交。
4. 并行派发 A1～A4，向每个子代理提供对应任务书。
5. 维护任务板、决策日志和文件所有权。
6. 集成所有分支或 worktree。
7. 运行真实构建、测试、Docker 启动和 smoke test。
8. 修复 P0 阻断问题。
9. 完成根 `README.md` 和 `DELIVERY_REPORT.md`。

## 不要做

- 不要自己包办所有子任务。
- 不要重新设计权限系统。
- 不要新增用户、JWT、RBAC、数据库。
- 不要修改 Firecrawl 源码。
- 不要在 P0 未通过前实现 Batch、AI Extract、定时任务或代理池。
- 不要停在“方案已经准备好”。

## 派发要求

- A1 负责部署和脚本。
- A2 负责 Backend。
- A3 负责 Frontend。
- A4 负责测试和文档。
- 子代理不得编辑共享契约。
- 要求每个代理提交 handoff 和真实测试结果。

## 集成检查清单

- [ ] Firecrawl 固定 v2.11.162。
- [ ] `.vendor` 未提交。
- [ ] Firecrawl API 只绑定本机调试端口，并通过 Docker 网络给 Backend 使用。
- [ ] 前端不直接请求 Firecrawl。
- [ ] 无登录、用户、角色、权限代码。
- [ ] URL 安全校验存在。
- [ ] `/api/scrape` 可真实工作。
- [ ] `/api/map` 可真实工作。
- [ ] `/api/crawls` 和状态轮询可工作。
- [ ] Markdown 使用安全渲染。
- [ ] 下载和 localStorage 历史可用。
- [ ] 全部构建测试与 smoke test 已实际运行。

## 最终报告格式

`DELIVERY_REPORT.md` 必须包含：

- 已完成功能。
- 未完成功能。
- 实际执行命令。
- 测试结果。
- 访问地址。
- 已知限制。
- 下一步建议，只允许列 P1，不得把未完成 P0 包装成建议。
