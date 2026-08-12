import { crawlProgress, isTerminalCrawlStatus } from './crawl'

describe('crawl polling helpers', () => {
  it.each(['completed', 'failed', 'cancelled'] as const)('treats %s as terminal', (status) => {
    expect(isTerminalCrawlStatus(status)).toBe(true)
  })

  it.each(['queued', 'scraping'] as const)('keeps polling for %s', (status) => {
    expect(isTerminalCrawlStatus(status)).toBe(false)
  })

  it('clamps progress to a valid percentage', () => {
    expect(crawlProgress(3, 10)).toBe(30)
    expect(crawlProgress(12, 10)).toBe(100)
    expect(crawlProgress(1, 0)).toBe(0)
  })
})
