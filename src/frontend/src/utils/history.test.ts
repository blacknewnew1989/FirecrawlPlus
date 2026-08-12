import {
  addHistoryRecord,
  HISTORY_STORAGE_KEY,
  loadHistory,
  MAX_HISTORY_RECORDS,
  updateCrawlHistoryStatus,
  type HistoryRecord,
} from './history'

function record(index: number): HistoryRecord {
  return {
    id: String(index),
    type: 'scrape',
    url: `https://example.com/${index}`,
    createdAt: new Date(2026, 0, index + 1).toISOString(),
    status: 'success',
  }
}

describe('history storage', () => {
  let storage: Storage

  beforeEach(() => {
    const values = new Map<string, string>()
    storage = {
      get length() {
        return values.size
      },
      clear: () => values.clear(),
      getItem: (key) => values.get(key) ?? null,
      key: (index) => Array.from(values.keys())[index] ?? null,
      removeItem: (key) => values.delete(key),
      setItem: (key, value) => values.set(key, value),
    }
  })

  it('recovers from damaged JSON', () => {
    storage.setItem(HISTORY_STORAGE_KEY, '{not-json')
    expect(loadHistory(storage)).toEqual([])
    expect(storage.getItem(HISTORY_STORAGE_KEY)).toBeNull()
  })

  it('drops oversized or extra localStorage payloads instead of keeping page data', () => {
    storage.setItem(HISTORY_STORAGE_KEY, 'x'.repeat(256_001))
    expect(loadHistory(storage)).toEqual([])
    expect(storage.getItem(HISTORY_STORAGE_KEY)).toBeNull()

    storage.setItem(HISTORY_STORAGE_KEY, JSON.stringify([{
      ...record(1),
      markdown: 'must not survive normalization',
      html: '<p>must not survive normalization</p>',
    }]))
    expect(loadHistory(storage)).toEqual([record(1)])
  })

  it('keeps at most 30 recent records', () => {
    let records: HistoryRecord[] = []
    for (let index = 0; index < 35; index += 1) {
      records = addHistoryRecord(records, record(index))
    }
    expect(records).toHaveLength(MAX_HISTORY_RECORDS)
    expect(records[0]?.id).toBe('34')
    expect(records.at(-1)?.id).toBe('5')
  })

  it('updates a crawl record when the job reaches a failed terminal state', () => {
    const records: HistoryRecord[] = [
      {
        id: 'crawl-record',
        type: 'crawl',
        url: 'https://example.com',
        createdAt: new Date(2026, 0, 1).toISOString(),
        status: 'success',
        jobId: 'job-123',
      },
    ]

    expect(updateCrawlHistoryStatus(records, 'job-123', 'failure')[0]?.status).toBe(
      'failure',
    )
  })
})
