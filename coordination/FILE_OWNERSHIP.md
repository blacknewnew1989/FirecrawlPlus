# 文件所有权

| 路径 | 所有者 | 说明 |
|---|---|---|
| `AGENTS.md` | A0 | 全局指令 |
| `contracts/**` | A0 | 共享接口契约 |
| `coordination/**` | A0 | 任务板和决策 |
| 根 `README_FIRST.md`、`START_PROMPT.txt` | A0 | 开发包文件 |
| 根 `README.md` | A0 最终所有；A4 可起草 | 需与实际实现一致 |
| `infra/**` | A1 | Docker/Compose |
| `scripts/**` | A1；A4 可提交测试建议 | 运行脚本 |
| `.env.example` | A1，A0 最终审核 | 配置 |
| `src/backend/**` | A2 | Backend |
| `tests/backend/**` | A2 | Backend tests |
| `src/frontend/**` | A3 | Frontend |
| `tests/frontend/**` | A3 | Frontend tests |
| `tests/e2e/**` | A4 | E2E/acceptance |
| `docs/user-guide/**` | A4 | 用户文档 |
| `handoffs/A*.md` | 对应代理 | 交接记录 |
| `DELIVERY_REPORT.md` | A0 | 最终报告 |

## 冲突规则

1. 需要修改非所属文件时，不直接编辑，在 handoff 写明补丁建议。
2. 只有 A0 修改 OpenAPI。
3. A0 集成时可修复任意文件，但应尽量让原所有者先修复大问题。
4. 不允许子代理通过重格式化整个仓库制造无关冲突。
