import type {
  ApiErrorCode,
  ApiErrorPayload,
  CrawlStartData,
  CrawlStartRequest,
  CrawlStatusData,
  HealthData,
  MapData,
  MapRequest,
  PageDocument,
  ScrapeRequest,
} from './types'

interface SuccessEnvelope<T> {
  success: true
  data: T
}

interface ErrorEnvelope {
  success: false
  error: ApiErrorPayload
}

export interface UserFacingError {
  title: string
  message: string
  traceId?: string
}

export class ApiClientError extends Error {
  readonly code: ApiErrorCode
  readonly traceId: string
  readonly status: number
  readonly details: ApiErrorPayload['details']

  constructor(payload: ApiErrorPayload, status: number) {
    super(payload.message)
    this.name = 'ApiClientError'
    this.code = payload.code
    this.traceId = payload.traceId
    this.status = status
    this.details = payload.details
  }
}

const errorTitles: Record<ApiErrorCode, string> = {
  VALIDATION_ERROR: '请求参数有误',
  INVALID_URL: '网址格式不正确',
  URL_NOT_ALLOWED: '该网址不可抓取',
  NOT_FOUND: '接口不存在',
  METHOD_NOT_ALLOWED: '请求方式不受支持',
  UNSUPPORTED_MEDIA_TYPE: '请求内容类型不受支持',
  BACKEND_UNAVAILABLE: 'Backend 当前不可用',
  FIRECRAWL_UNAVAILABLE: 'Firecrawl 无法连接',
  FIRECRAWL_REJECTED: 'Firecrawl 拒绝了请求',
  TARGET_FETCH_FAILED: '目标网页抓取失败',
  REQUEST_TIMEOUT: '请求已超时',
  CRAWL_NOT_FOUND: '未找到抓取任务',
  UPSTREAM_INVALID_RESPONSE: 'Firecrawl 返回异常',
  INTERNAL_ERROR: '服务处理失败',
}

async function request<T>(
  path: `/api/${string}`,
  options: RequestInit = {},
): Promise<T> {
  const response = await fetch(path, {
    ...options,
    headers: {
      Accept: 'application/json',
      ...(options.body ? { 'Content-Type': 'application/json' } : {}),
      ...options.headers,
    },
  })

  let envelope: SuccessEnvelope<T> | ErrorEnvelope | undefined
  try {
    envelope = (await response.json()) as SuccessEnvelope<T> | ErrorEnvelope
  } catch {
    if (response.status >= 500) {
      throw new TypeError(
        `Backend 或反向代理返回了无法解析的 HTTP ${response.status} 响应。`,
      )
    }
    throw new Error('服务返回了无法解析的数据。')
  }

  if (!response.ok || !envelope.success) {
    if (!envelope.success && envelope.error) {
      throw new ApiClientError(envelope.error, response.status)
    }
    throw new Error(`请求失败（HTTP ${response.status}）。`)
  }

  return envelope.data
}

export function getHealth(signal?: AbortSignal) {
  return request<HealthData>('/api/health', { signal })
}

export function scrapePage(payload: ScrapeRequest, signal?: AbortSignal) {
  return request<PageDocument>('/api/scrape', {
    method: 'POST',
    body: JSON.stringify(payload),
    signal,
  })
}

export function mapWebsite(payload: MapRequest, signal?: AbortSignal) {
  return request<MapData>('/api/map', {
    method: 'POST',
    body: JSON.stringify(payload),
    signal,
  })
}

export function startCrawl(payload: CrawlStartRequest, signal?: AbortSignal) {
  return request<CrawlStartData>('/api/crawls', {
    method: 'POST',
    body: JSON.stringify(payload),
    signal,
  })
}

export function getCrawlStatus(id: string, signal?: AbortSignal) {
  return request<CrawlStatusData>(`/api/crawls/${encodeURIComponent(id)}`, {
    signal,
  })
}

export function toUserFacingError(error: unknown): UserFacingError {
  if (error instanceof ApiClientError) {
    return {
      title: errorTitles[error.code],
      message: error.message,
      traceId: error.traceId,
    }
  }

  if (error instanceof DOMException && error.name === 'AbortError') {
    return {
      title: '已取消等待',
      message: '本次前端等待已取消，服务端任务不会因此自动取消。',
    }
  }

  if (error instanceof TypeError) {
    return {
      title: 'Backend 无法连接',
      message: 'Backend 未启动或网络连接中断，请确认服务状态后重试。',
    }
  }

  return {
    title: '请求失败',
    message: error instanceof Error ? error.message : '发生了未知错误，请重试。',
  }
}
