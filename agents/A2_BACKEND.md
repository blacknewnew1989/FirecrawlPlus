# A2 — .NET Backend/BFF 代理

## 你的文件范围

可以修改：

- `src/backend/**`
- `tests/backend/**` 或 Backend solution 内测试项目
- `handoffs/A2.md`

不得修改：

- `src/frontend/**`
- `infra/**`
- `scripts/**`
- `contracts/openapi.yaml`
- `coordination/**`

## 技术要求

- .NET 8。
- ASP.NET Core Minimal API。
- typed HttpClient。
- 不使用数据库。
- 不使用认证授权中间件。
- 不使用 MediatR、CQRS、Repository。

## 必须实现的 Endpoint

- `GET /api/health`
- `GET /api/health/live`，仅检查 Backend 自身，供容器 healthcheck。
- `POST /api/scrape`
- `POST /api/map`
- `POST /api/crawls`
- `GET /api/crawls/{id}`

严格符合 `contracts/openapi.yaml`。

## 核心实现

- `IFirecrawlClient` 与实现。
- Firecrawl DTO 和标准 DTO 分离。
- URL 安全校验，可注入 DNS resolver。
- 参数校验。
- 统一错误结构和 trace ID。
- CancellationToken 贯穿。
- 不记录网页正文和敏感请求 Header。
- Swagger/OpenAPI 可用于本地开发，但不添加登录。

## 上游兼容

兼容：

- `sourceURL`/`sourceUrl`。
- Map 返回字符串或对象。
- 缺少可选 metadata。
- 上游非 JSON、超时、连接失败。

## 测试

至少覆盖文档 `06_TEST_AND_ACCEPTANCE.md` 中的 Backend 必测项。

执行：

```bash
dotnet restore
dotnet build
dotnet test
```

完成后填写 `handoffs/A2.md`，明确任何需要 A0 调整的契约问题。
