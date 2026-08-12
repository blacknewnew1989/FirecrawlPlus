import type { CrawlStatus } from '../api/types'

export const TERMINAL_CRAWL_STATUSES: ReadonlySet<CrawlStatus> = new Set([
  'completed',
  'failed',
  'cancelled',
])

export function isTerminalCrawlStatus(status?: CrawlStatus): boolean {
  return status !== undefined && TERMINAL_CRAWL_STATUSES.has(status)
}

export function crawlProgress(completed: number, total: number): number {
  if (total <= 0) return 0
  return Math.min(100, Math.max(0, Math.round((completed / total) * 100)))
}
