# A4 — 测试、验收与用户文档代理

## 你的文件范围

可以修改：

- `tests/e2e/**`
- 根 `README.md` 的用户使用和测试章节；若 A0 已锁定，先在 handoff 提交建议。
- `docs/user-guide/**`
- `handoffs/A4.md`

可以提出但不要直接大改：

- Backend/Frontend/Infra 生产代码。

不得修改：

- `contracts/openapi.yaml`
- `coordination/**`

## 目标

在其他代理并行开发时先准备验收框架，集成后执行真实测试，确保交付不是“看起来能运行”。

## 必须完成

1. API smoke 测试脚本或测试集合。
2. 最小 E2E：页面可打开、Scrape 提交、结果出现；环境不适合浏览器 E2E 时，至少保留可执行的 API E2E。
3. 完整根 README：安装、启动、停止、日志、故障排查、无认证风险说明。
4. 测试矩阵。
5. 检查页面不存在登录或权限入口。
6. 检查 README 没有宣传默认自托管不支持的能力。

## 验收重点

- 真正请求 Firecrawl，而不是 mock。
- Firecrawl 停止时错误清晰。
- private URL 被拒绝。
- Crawl limit 一定被传入。
- 外站 HTML 不会执行。
- 最近记录不保存大型正文。

## 输出

填写 `handoffs/A4.md`：

- 通过项。
- 失败项。
- 复现命令。
- 建议由哪个代理修复。
- 文档与实际是否一致。
