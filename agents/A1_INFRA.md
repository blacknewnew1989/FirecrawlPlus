# A1 — 基础设施与 Firecrawl 部署代理

## 你的文件范围

可以修改：

- `infra/**`
- `scripts/**`
- 根 `.env.example`
- 根 `.gitignore` 中仅与部署相关的条目；若冲突，在 handoff 请求 A0 修改。
- `handoffs/A1.md`

不得修改：

- `src/backend/**`
- `src/frontend/**`
- `contracts/openapi.yaml`
- `coordination/**`

## 目标

提供真正可执行的 Firecrawl v2.11.162 + 应用 Docker 部署底座。

## 必须实现

1. `scripts/bootstrap-firecrawl.sh`
2. `scripts/up.sh`
3. `scripts/down.sh`
4. `scripts/logs.sh`
5. `scripts/smoke-test.sh` 的基础版本；API 细节若依赖后端，可按 OpenAPI 实现。
6. `infra/firecrawl.override.yml`
7. `infra/docker-compose.app.yml`
8. Backend 和 Frontend 容器所需网络、healthcheck 和环境变量。
9. `.env.example`。

## Firecrawl 要求

- 克隆官方仓库。
- 精确检出 `v2.11.162`。
- 放到 `.vendor/firecrawl`。
- 不修改上游源码。
- 使用外部网络 `crawler-console-net`。
- Firecrawl `api` 网络别名为 `firecrawl-api`。
- 宿主机 3002 只绑定 `127.0.0.1`。
- `USE_DB_AUTHENTICATION=false`。

## 脚本质量

- `set -Eeuo pipefail`。
- 无论从哪个当前目录执行，都能定位仓库根目录。
- 命令缺失时给出安装提示。
- 不覆盖已有 `.env`。
- 重复执行保持幂等。
- 超时后输出相关容器状态和日志提示。

## 验证

至少执行：

```bash
bash -n scripts/*.sh
docker compose -f infra/docker-compose.app.yml config
./scripts/bootstrap-firecrawl.sh
```

环境允许时启动 Firecrawl readiness。完成后填写 `handoffs/A1.md`。
