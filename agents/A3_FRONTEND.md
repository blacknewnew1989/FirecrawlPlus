# A3 — React Frontend 代理

## 你的文件范围

可以修改：

- `src/frontend/**`
- `tests/frontend/**`，若测试放在前端目录也可
- `handoffs/A3.md`

不得修改：

- `src/backend/**`
- `infra/**`
- `scripts/**`
- `contracts/openapi.yaml`
- `coordination/**`

## 技术要求

- React + TypeScript + Vite。
- Ant Design。
- 中文界面。
- API 基础路径 `/api`。
- 不做登录、用户菜单、权限路由。
- 不使用 Redux，除非有明确且实际的必要性。

## 必须实现

- 顶部系统状态。
- 单页 Scrape 表单和结果。
- Map 表单和 URL 表格。
- Crawl 表单、任务轮询、进度和结果。
- 最近记录 localStorage。
- Markdown 安全预览。
- HTML 只作为文本查看。
- 复制和下载。
- loading/empty/error/success 状态。
- ErrorBoundary。

## 开发并行策略

Backend 尚未完成时，使用 `contracts/response_examples.json` 和本地 mock。最终 API client 必须只依赖 `contracts/openapi.yaml`，不硬编码 Firecrawl 原始字段。

## 视觉要求

- 现代工具感，不做老式左侧菜单后台。
- 数据区域醒目。
- 桌面端优先。
- 1024px 宽度可完整使用。
- 适度动画，不影响性能。

## 测试

至少执行：

```bash
npm ci
npm run lint
npm run test -- --run
npm run build
```

若初始化时尚无 lockfile，可先 `npm install` 生成并提交 lockfile，此后使用 `npm ci`。

完成后填写 `handoffs/A3.md`。
