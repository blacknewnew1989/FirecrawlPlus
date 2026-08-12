# 03 — API 与数据契约

`contracts/openapi.yaml` 是机器可读的唯一接口契约。本文件解释实现规则。

## 1. 通用原则

- API 前缀：`/api`。
- Content-Type：`application/json`。
- 本版本无 Authorization Header、API Key、Cookie 登录态。
- 成功响应保持 `success: true`。
- 失败响应保持 `success: false` 和统一 `error` 对象。
- Backend 将 Firecrawl 的 `sourceURL` 等字段标准化为 camelCase。
- Firecrawl 客户端不自动跟随任何 3xx；重定向按无效上游响应处理。
- 系统 DNS、Fake-IP 判定和必要的 DoH 复核共享同一个安全解析时限；无法及时确认公网地址时失败关闭。

## 2. 健康检查

### `GET /api/health`

返回：

```json
{
  "success": true,
  "data": {
    "api": "ok",
    "firecrawl": "ok",
    "firecrawlVersion": "v2.11.162",
    "checkedAt": "2026-08-12T00:00:00Z"
  }
}
```

Firecrawl 不可用时，HTTP 仍可返回 200，让页面展示“Backend 正常、Firecrawl 异常”；`firecrawl` 为 `unavailable`。只有 Backend 自身无法处理时才返回 5xx。

## 3. Scrape

### `POST /api/scrape`

默认请求：

```json
{
  "url": "https://example.com",
  "formats": ["markdown", "links"],
  "onlyMainContent": true,
  "timeoutMs": 60000,
  "maxAgeMs": 300000
}
```

Backend 映射到 Firecrawl：

```json
{
  "url": "https://example.com",
  "formats": ["markdown", "links"],
  "onlyMainContent": true,
  "timeout": 60000,
  "maxAge": 300000
}
```

标准化响应：

```json
{
  "success": true,
  "data": {
    "markdown": "# Example Domain",
    "html": null,
    "links": ["https://www.iana.org/domains/example"],
    "metadata": {
      "title": "Example Domain",
      "description": null,
      "sourceUrl": "https://example.com",
      "statusCode": 200,
      "language": "en"
    }
  }
}
```

## 4. Map

### `POST /api/map`

```json
{
  "url": "https://docs.example.com",
  "search": "api",
  "limit": 500
}
```

响应：

```json
{
  "success": true,
  "data": {
    "links": [
      {
        "url": "https://docs.example.com/api",
        "title": "API",
        "description": "API documentation"
      }
    ],
    "count": 1
  }
}
```

如果上游只返回 URL 字符串，Backend 必须兼容并生成 `{url,title:null,description:null}`。

## 5. Crawl

### `POST /api/crawls`

```json
{
  "url": "https://docs.example.com",
  "limit": 50,
  "maxDiscoveryDepth": 2,
  "maxConcurrency": 2,
  "includePaths": ["^/docs/"],
  "excludePaths": ["/login", "/search"],
  "onlyMainContent": true
}
```

Backend 映射到 Firecrawl `/v2/crawl`，必须始终显式传入 `limit`，禁止使用上游大范围默认值。

响应：

```json
{
  "success": true,
  "data": {
    "id": "job-id",
    "statusUrl": "/api/crawls/job-id"
  }
}
```

### `GET /api/crawls/{id}`

标准化响应：

```json
{
  "success": true,
  "data": {
    "id": "job-id",
    "status": "scraping",
    "total": 50,
    "completed": 17,
    "next": null,
    "pages": []
  }
}
```

完成后 `pages`：

```json
[
  {
    "markdown": "# Page",
    "links": [],
    "metadata": {
      "title": "Page",
      "sourceUrl": "https://docs.example.com/page",
      "statusCode": 200
    }
  }
]
```

前端轮询规则：

- 默认 2 秒一次。
- `completed`、`failed`、`cancelled` 后停止。
- 浏览器标签页隐藏时可降频到 5 秒。
- 连续网络错误三次后停止自动轮询并提供“继续查询”。

## 6. 输入限制

- URL 最大 2048 字符。
- `formats` 最多 3 个，限定 markdown/html/links。
- timeout：5000～60000ms。
- maxAge：0～604800000ms。
- Map limit：1～5000。
- Crawl limit：1～500。
- Crawl depth：0～5。
- Crawl concurrency：1～5。
- include/exclude 各最多 20 条，每条最多 200 字符。
- Crawl ID 只允许字母、数字、连字符和下划线，最大 128 字符。

## 7. 错误结构

```json
{
  "success": false,
  "error": {
    "code": "URL_NOT_ALLOWED",
    "message": "该地址指向本机或私有网络，当前配置不允许抓取。",
    "details": null,
    "traceId": "00-abcd..."
  }
}
```

固定错误码：

- `VALIDATION_ERROR`
- `INVALID_URL`
- `URL_NOT_ALLOWED`
- `FIRECRAWL_UNAVAILABLE`
- `FIRECRAWL_REJECTED`
- `TARGET_FETCH_FAILED`
- `REQUEST_TIMEOUT`
- `CRAWL_NOT_FOUND`
- `UPSTREAM_INVALID_RESPONSE`
- `NOT_FOUND`
- `METHOD_NOT_ALLOWED`
- `UNSUPPORTED_MEDIA_TYPE`
- `BACKEND_UNAVAILABLE`
- `INTERNAL_ERROR`

不得将 Firecrawl 的完整内部堆栈放进 `details`。

## 8. HTTP 状态码

- 200：查询成功或 health 返回服务状态。
- 202：可选；创建 Crawl 也可统一返回 200。为了前端简单，P0 建议返回 200。
- 400：请求字段错误。
- 403：URL 被安全规则拒绝；这里不是用户权限拒绝。
- 404：Crawl job 或 `/api` 路由不存在。
- 405：API 路由不支持该 HTTP 方法。
- 413：请求体超过应用的 64 KiB 上限，返回统一 JSON 错误结构。
- 415：JSON API 收到非 `application/json` 请求体。
- 502：Firecrawl 返回无效或目标抓取失败；Backend 停机时 Nginx 也可用该状态返回 `BACKEND_UNAVAILABLE`。
- 503：Firecrawl 无法连接；Backend 停机时 Nginx 也可用该状态返回 `BACKEND_UNAVAILABLE`。
- 504：Firecrawl 请求超时；Backend 网关超时时 Nginx 返回 `BACKEND_UNAVAILABLE`。
- 500：未预期错误。

所有 `/api` 错误均使用同一 JSON envelope 和非空 Trace ID。Backend 未运行时由 Nginx 生成 `BACKEND_UNAVAILABLE`；不得返回默认 HTML、内部主机名或堆栈。

## 9. 兼容策略

Firecrawl 上游响应可能在不同字段中使用 `sourceURL`、`sourceUrl` 或 URL 字符串。适配器层应做兼容读取，标准响应永远使用 `sourceUrl`。

不得把上游原始 JSON 直接透传给前端。
