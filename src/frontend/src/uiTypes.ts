import type { HistoryRecord } from './utils/history'

export interface RefillRequest {
  token: number
  record: HistoryRecord
}

export type AddHistory = (
  record: Omit<HistoryRecord, 'id' | 'createdAt'>,
) => void

export type UpdateCrawlHistory = (
  jobId: string,
  status: HistoryRecord['status'],
) => void
