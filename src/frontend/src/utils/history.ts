export const HISTORY_STORAGE_KEY = 'crawler-console.recent-records.v1'
export const MAX_HISTORY_RECORDS = 30
const MAX_HISTORY_STORAGE_LENGTH = 256_000

export type HistoryType = 'scrape' | 'map' | 'crawl'
export type HistoryStatus = 'success' | 'failure'

export interface HistoryRecord {
  id: string
  type: HistoryType
  url: string
  createdAt: string
  status: HistoryStatus
  jobId?: string
}

function normalizeHistoryRecord(value: unknown): HistoryRecord | undefined {
  if (!value || typeof value !== 'object') return undefined
  const item = value as Partial<HistoryRecord>
  if (typeof item.id !== 'string' || item.id.length === 0 || item.id.length > 128) return undefined
  if (item.type !== 'scrape' && item.type !== 'map' && item.type !== 'crawl') return undefined
  if (typeof item.url !== 'string' || item.url.length === 0 || item.url.length > 2_048) return undefined
  if (typeof item.createdAt !== 'string' || Number.isNaN(Date.parse(item.createdAt))) return undefined
  if (item.status !== 'success' && item.status !== 'failure') return undefined
  if (item.jobId !== undefined && (
    typeof item.jobId !== 'string' || item.jobId.length === 0 || item.jobId.length > 128
  )) return undefined

  return {
    id: item.id,
    type: item.type,
    url: item.url,
    createdAt: item.createdAt,
    status: item.status,
    ...(item.jobId ? { jobId: item.jobId } : {}),
  }
}

export function loadHistory(storage?: Storage): HistoryRecord[] {
  try {
    const target = storage ?? window.localStorage
    const raw = target.getItem(HISTORY_STORAGE_KEY)
    if (!raw) return []
    if (raw.length > MAX_HISTORY_STORAGE_LENGTH) {
      target.removeItem(HISTORY_STORAGE_KEY)
      return []
    }
    const parsed: unknown = JSON.parse(raw)
    if (!Array.isArray(parsed)) return []
    return parsed
      .map(normalizeHistoryRecord)
      .filter((record): record is HistoryRecord => record !== undefined)
      .slice(0, MAX_HISTORY_RECORDS)
  } catch {
    try {
      const target = storage ?? window.localStorage
      target.removeItem(HISTORY_STORAGE_KEY)
    } catch {
      // Storage can be unavailable in privacy-restricted browser contexts.
    }
    return []
  }
}

export function saveHistory(
  records: HistoryRecord[],
  storage?: Storage,
) {
  const target = storage ?? window.localStorage
  target.setItem(
    HISTORY_STORAGE_KEY,
    JSON.stringify(records.slice(0, MAX_HISTORY_RECORDS)),
  )
}

export function addHistoryRecord(
  records: HistoryRecord[],
  record: HistoryRecord,
): HistoryRecord[] {
  return [record, ...records.filter((item) => item.id !== record.id)].slice(
    0,
    MAX_HISTORY_RECORDS,
  )
}

export function updateCrawlHistoryStatus(
  records: HistoryRecord[],
  jobId: string,
  status: HistoryStatus,
): HistoryRecord[] {
  return records.map((record) =>
    record.type === 'crawl' && record.jobId === jobId
      ? { ...record, status }
      : record,
  )
}

export function createHistoryRecord(
  input: Omit<HistoryRecord, 'id' | 'createdAt'>,
): HistoryRecord {
  const id =
    typeof crypto !== 'undefined' && 'randomUUID' in crypto
      ? crypto.randomUUID()
      : `${Date.now()}-${Math.random().toString(16).slice(2)}`

  return {
    ...input,
    id,
    createdAt: new Date().toISOString(),
  }
}
