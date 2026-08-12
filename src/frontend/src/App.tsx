import {
  ClockCircleOutlined,
  CompassOutlined,
  FileSearchOutlined,
  RadarChartOutlined,
} from '@ant-design/icons'
import { Badge, Card, ConfigProvider, Skeleton, Tabs, Typography, theme } from 'antd'
import { lazy, Suspense, useCallback, useState } from 'react'
import { StatusHeader } from './components/StatusHeader'
import type { RefillRequest } from './uiTypes'
import {
  addHistoryRecord,
  createHistoryRecord,
  HISTORY_STORAGE_KEY,
  loadHistory,
  saveHistory,
  updateCrawlHistoryStatus,
  type HistoryRecord,
  type HistoryType,
} from './utils/history'

type ActiveTab = HistoryType | 'history'

const ScrapePanel = lazy(() =>
  import('./features/scrape/ScrapePanel').then((module) => ({
    default: module.ScrapePanel,
  })),
)
const MapPanel = lazy(() =>
  import('./features/map/MapPanel').then((module) => ({
    default: module.MapPanel,
  })),
)
const CrawlPanel = lazy(() =>
  import('./features/crawl/CrawlPanel').then((module) => ({
    default: module.CrawlPanel,
  })),
)
const HistoryPanel = lazy(() =>
  import('./features/history/HistoryPanel').then((module) => ({
    default: module.HistoryPanel,
  })),
)

function panelFallback() {
  return (
    <Card className="result-card">
      <Skeleton active paragraph={{ rows: 5 }} />
    </Card>
  )
}

export default function App() {
  const [activeTab, setActiveTab] = useState<ActiveTab>('scrape')
  const [records, setRecords] = useState<HistoryRecord[]>(() => loadHistory())
  const [refill, setRefill] = useState<RefillRequest>()

  const addRecord = useCallback(
    (input: Omit<HistoryRecord, 'id' | 'createdAt'>) => {
      setRecords((current) => {
        const next = addHistoryRecord(current, createHistoryRecord(input))
        try {
          saveHistory(next)
        } catch {
          // The workflow still succeeds if the browser blocks localStorage.
        }
        return next
      })
    },
    [],
  )

  const deleteRecord = (id: string) => {
    setRecords((current) => {
      const next = current.filter((record) => record.id !== id)
      try {
        saveHistory(next)
      } catch {
        // Keep the in-memory list usable when storage is unavailable.
      }
      return next
    })
  }

  const updateCrawlRecord = useCallback(
    (jobId: string, status: HistoryRecord['status']) => {
      setRecords((current) => {
        const next = updateCrawlHistoryStatus(current, jobId, status)
        try {
          saveHistory(next)
        } catch {
          // Keep the in-memory terminal state when storage is unavailable.
        }
        return next
      })
    },
    [],
  )

  const clearRecords = () => {
    setRecords([])
    try {
      window.localStorage.removeItem(HISTORY_STORAGE_KEY)
    } catch {
      // Keep the screen usable when storage is unavailable.
    }
  }

  const refillRecord = (record: HistoryRecord) => {
    setRefill((current) => ({ token: (current?.token ?? 0) + 1, record }))
    setActiveTab(record.type)
  }

  const tabItems = [
    {
      key: 'scrape',
      label: <span><FileSearchOutlined /> 单页抓取</span>,
      children: (
        <Suspense fallback={panelFallback()}>
          <ScrapePanel refill={refill} onAddHistory={addRecord} />
        </Suspense>
      ),
    },
    {
      key: 'map',
      label: <span><CompassOutlined /> 站点 Map</span>,
      children: (
        <Suspense fallback={panelFallback()}>
          <MapPanel refill={refill} onAddHistory={addRecord} />
        </Suspense>
      ),
    },
    {
      key: 'crawl',
      label: <span><RadarChartOutlined /> 整站抓取</span>,
      children: (
        <Suspense fallback={panelFallback()}>
          <CrawlPanel
            refill={refill}
            onAddHistory={addRecord}
            onUpdateHistory={updateCrawlRecord}
          />
        </Suspense>
      ),
    },
    {
      key: 'history',
      label: (
        <span>
          <ClockCircleOutlined /> 最近记录 <Badge size="small" count={records.length} showZero />
        </span>
      ),
      children: (
        <Suspense fallback={panelFallback()}>
          <HistoryPanel
            records={records}
            onRefill={refillRecord}
            onDelete={deleteRecord}
            onClear={clearRecords}
          />
        </Suspense>
      ),
    },
  ]

  return (
    <ConfigProvider
      theme={{
        algorithm: theme.darkAlgorithm,
        token: {
          colorPrimary: '#5ad8ff',
          colorInfo: '#5ad8ff',
          borderRadius: 12,
          fontFamily: "Inter, -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif",
        },
        components: {
          Card: { colorBgContainer: 'rgba(13, 26, 45, 0.86)' },
          Tabs: { itemSelectedColor: '#7de3ff', inkBarColor: '#5ad8ff' },
        },
      }}
    >
      <div className="app-background">
        <div className="app-shell">
          <StatusHeader />
          <Card className="workspace-card">
            <Tabs
              activeKey={activeTab}
              onChange={(key) => setActiveTab(key as ActiveTab)}
              items={tabItems}
              size="large"
            />
          </Card>
          <footer>
            <Typography.Text type="secondary">
              数据仅保存在当前页面与浏览器摘要记录中 · 所有抓取请求均经由本地 Backend
            </Typography.Text>
          </footer>
        </div>
      </div>
    </ConfigProvider>
  )
}
