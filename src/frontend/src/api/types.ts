export type ApiErrorCode =
  | 'VALIDATION_ERROR'
  | 'INVALID_URL'
  | 'URL_NOT_ALLOWED'
  | 'NOT_FOUND'
  | 'METHOD_NOT_ALLOWED'
  | 'UNSUPPORTED_MEDIA_TYPE'
  | 'BACKEND_UNAVAILABLE'
  | 'FIRECRAWL_UNAVAILABLE'
  | 'FIRECRAWL_REJECTED'
  | 'TARGET_FETCH_FAILED'
  | 'REQUEST_TIMEOUT'
  | 'CRAWL_NOT_FOUND'
  | 'UPSTREAM_INVALID_RESPONSE'
  | 'INTERNAL_ERROR'

export interface ApiErrorPayload {
  code: ApiErrorCode
  message: string
  details?: object | unknown[] | string | null
  traceId: string
}

export interface HealthData {
  api: 'ok'
  firecrawl: 'ok' | 'unavailable'
  firecrawlVersion: string
  checkedAt: string
}

export interface PageMetadata {
  title?: string | null
  description?: string | null
  sourceUrl: string
  statusCode?: number | null
  language?: string | null
}

export interface PageDocument {
  markdown?: string | null
  html?: string | null
  links: string[]
  metadata: PageMetadata
}

export type ScrapeFormat = 'markdown' | 'html' | 'links'

export interface ScrapeRequest {
  url: string
  formats: ScrapeFormat[]
  onlyMainContent: boolean
  timeoutMs: number
  maxAgeMs: number
}

export interface MapRequest {
  url: string
  search?: string | null
  limit: number
}

export interface MapLink {
  url: string
  title?: string | null
  description?: string | null
}

export interface MapData {
  links: MapLink[]
  count: number
}

export interface CrawlStartRequest {
  url: string
  limit: number
  maxDiscoveryDepth: number
  maxConcurrency: number
  includePaths: string[]
  excludePaths: string[]
  onlyMainContent: boolean
}

export interface CrawlStartData {
  id: string
  statusUrl: string
}

export type CrawlStatus =
  | 'queued'
  | 'scraping'
  | 'completed'
  | 'failed'
  | 'cancelled'

export interface CrawlStatusData {
  id: string
  status: CrawlStatus
  total: number
  completed: number
  next?: string | null
  error?: string | null
  pages: PageDocument[]
}
