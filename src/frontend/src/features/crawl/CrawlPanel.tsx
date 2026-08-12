import {
  CopyOutlined,
  DownloadOutlined,
  EyeOutlined,
  ReloadOutlined,
  SendOutlined,
} from '@ant-design/icons'
import {
  Alert,
  Button,
  Card,
  Collapse,
  Descriptions,
  Drawer,
  Empty,
  Form,
  Input,
  InputNumber,
  Progress,
  Skeleton,
  Space,
  Statistic,
  Switch,
  Table,
  Tag,
  Tooltip,
  Typography,
  message,
  type TableProps,
} from 'antd'
import { useCallback, useEffect, useRef, useState } from 'react'
import {
  getCrawlStatus,
  startCrawl,
  toUserFacingError,
  type UserFacingError,
} from '../../api/client'
import type { CrawlStatus, CrawlStatusData, PageDocument } from '../../api/types'
import { MarkdownView } from '../../components/MarkdownView'
import { RequestErrorAlert } from '../../components/RequestErrorAlert'
import type {
  AddHistory,
  RefillRequest,
  UpdateCrawlHistory,
} from '../../uiTypes'
import { copyText } from '../../utils/clipboard'
import { crawlProgress, isTerminalCrawlStatus } from '../../utils/crawl'
import { downloadJson } from '../../utils/download'
import {
  safeExternalUrl,
  splitPathRules,
  validateHttpUrl,
  validatePathRules,
} from '../../utils/validation'

interface CrawlFormValues {
  url: string
  limit: number
  maxDiscoveryDepth: number
  maxConcurrency: number
  includePaths?: string
  excludePaths?: string
  onlyMainContent: boolean
}

interface CrawlPanelProps {
  refill?: RefillRequest
  onAddHistory: AddHistory
  onUpdateHistory: UpdateCrawlHistory
}

const statusPresentation: Record<
  CrawlStatus,
  { label: string; color: string; progress: 'normal' | 'success' | 'exception' | 'active' }
> = {
  queued: { label: '排队中', color: 'default', progress: 'normal' },
  scraping: { label: '抓取中', color: 'processing', progress: 'active' },
  completed: { label: '已完成', color: 'success', progress: 'success' },
  failed: { label: '失败', color: 'error', progress: 'exception' },
  cancelled: { label: '已取消', color: 'warning', progress: 'normal' },
}

function createPendingStatus(id: string): CrawlStatusData {
  return {
    id,
    status: 'queued',
    total: 0,
    completed: 0,
    next: null,
    pages: [],
  }
}

export function CrawlPanel({
  refill,
  onAddHistory,
  onUpdateHistory,
}: CrawlPanelProps) {
  const [form] = Form.useForm<CrawlFormValues>()
  const [messageApi, contextHolder] = message.useMessage()
  const [jobId, setJobId] = useState<string>()
  const [status, setStatus] = useState<CrawlStatusData>()
  const [selectedPage, setSelectedPage] = useState<PageDocument>()
  const [requestError, setRequestError] = useState<UserFacingError>()
  const [startLoading, setStartLoading] = useState(false)
  const [refreshing, setRefreshing] = useState(false)
  const [pollingPaused, setPollingPaused] = useState(false)
  const [pollErrorCount, setPollErrorCount] = useState(0)
  const [lastUpdated, setLastUpdated] = useState<Date>()
  const pollErrorCountRef = useRef(0)
  const pollInFlightRef = useRef(false)
  const pollControllerRef = useRef<AbortController | null>(null)
  const startControllerRef = useRef<AbortController | null>(null)

  const pollOnce = useCallback(async (id: string, manual = false) => {
    if (pollInFlightRef.current) return true
    pollInFlightRef.current = true
    const controller = new AbortController()
    pollControllerRef.current = controller
    if (manual) setRefreshing(true)
    let shouldContinue: boolean

    try {
      const nextStatus = await getCrawlStatus(id, controller.signal)
      if (controller.signal.aborted) return false
      setStatus(nextStatus)
      setLastUpdated(new Date())
      setRequestError(undefined)
      pollErrorCountRef.current = 0
      setPollErrorCount(0)
      shouldContinue = !isTerminalCrawlStatus(nextStatus.status)
      if (!shouldContinue) setPollingPaused(false)
    } catch (error) {
      if (controller.signal.aborted) return false
      const nextErrorCount = pollErrorCountRef.current + 1
      pollErrorCountRef.current = nextErrorCount
      setPollErrorCount(nextErrorCount)
      setRequestError(toUserFacingError(error))
      shouldContinue = nextErrorCount < 3
      if (!shouldContinue) setPollingPaused(true)
    } finally {
      if (pollControllerRef.current === controller) pollControllerRef.current = null
      pollInFlightRef.current = false
      if (manual) setRefreshing(false)
    }

    return shouldContinue
  }, [])

  useEffect(() => {
    if (!jobId || isTerminalCrawlStatus(status?.status) || pollingPaused) return

    let cancelled = false
    let timer: number | undefined
    const schedule = () => {
      const interval = document.hidden ? 5_000 : 2_000
      timer = window.setTimeout(async () => {
        if (cancelled) return
        const shouldContinue = await pollOnce(jobId)
        if (!cancelled && shouldContinue) schedule()
      }, interval)
    }

    schedule()
    return () => {
      cancelled = true
      if (timer !== undefined) window.clearTimeout(timer)
    }
  }, [jobId, pollOnce, pollingPaused, status?.status])

  useEffect(() => {
    if (refill?.record.type !== 'crawl') return
    form.setFieldsValue({ url: refill.record.url })
    if (refill.record.jobId) {
      pollControllerRef.current?.abort()
      pollErrorCountRef.current = 0
      setPollErrorCount(0)
      setPollingPaused(false)
      setRequestError(undefined)
      setJobId(refill.record.jobId)
      setStatus(createPendingStatus(refill.record.jobId))
      setLastUpdated(undefined)
      void pollOnce(refill.record.jobId, true)
    }
  }, [form, pollOnce, refill])

  useEffect(
    () => () => {
      pollControllerRef.current?.abort()
      startControllerRef.current?.abort()
    },
    [],
  )

  useEffect(() => {
    if (!jobId || !status || !isTerminalCrawlStatus(status.status)) return
    onUpdateHistory(
      jobId,
      status.status === 'completed' ? 'success' : 'failure',
    )
  }, [jobId, onUpdateHistory, status])

  const submit = async (values: CrawlFormValues) => {
    pollControllerRef.current?.abort()
    startControllerRef.current?.abort()
    const controller = new AbortController()
    startControllerRef.current = controller
    const url = values.url.trim()
    setStartLoading(true)
    setJobId(undefined)
    setStatus(undefined)
    setRequestError(undefined)
    setSelectedPage(undefined)
    setPollingPaused(false)
    setPollErrorCount(0)
    setLastUpdated(undefined)
    pollErrorCountRef.current = 0

    try {
      const started = await startCrawl(
        {
          url,
          limit: values.limit,
          maxDiscoveryDepth: values.maxDiscoveryDepth,
          maxConcurrency: values.maxConcurrency,
          includePaths: splitPathRules(values.includePaths),
          excludePaths: splitPathRules(values.excludePaths),
          onlyMainContent: values.onlyMainContent,
        },
        controller.signal,
      )
      setJobId(started.id)
      setStatus(createPendingStatus(started.id))
      setLastUpdated(new Date())
      onAddHistory({ type: 'crawl', url, status: 'success', jobId: started.id })
      messageApi.success('Crawl 任务已创建')
      void pollOnce(started.id, true)
    } catch (error) {
      if (!controller.signal.aborted) {
        setRequestError(toUserFacingError(error))
        onAddHistory({ type: 'crawl', url, status: 'failure' })
      }
    } finally {
      if (startControllerRef.current === controller) {
        startControllerRef.current = null
        setStartLoading(false)
      }
    }
  }

  const continuePolling = () => {
    if (!jobId) return
    pollErrorCountRef.current = 0
    setPollErrorCount(0)
    setRequestError(undefined)
    setPollingPaused(false)
    void pollOnce(jobId, true)
  }

  const pageColumns: TableProps<PageDocument>['columns'] = [
    {
      title: '标题',
      dataIndex: ['metadata', 'title'],
      width: 240,
      ellipsis: true,
      render: (value?: string | null) => value || '未命名页面',
    },
    {
      title: 'URL',
      dataIndex: ['metadata', 'sourceUrl'],
      ellipsis: { showTitle: false },
      render: (url: string) => {
        const href = safeExternalUrl(url)
        return <Tooltip title={url}>{href ? <a href={href} target="_blank" rel="noopener noreferrer">{url}</a> : <span>{url}</span>}</Tooltip>
      },
    },
    {
      title: 'HTTP',
      dataIndex: ['metadata', 'statusCode'],
      width: 90,
      render: (value?: number | null) => value ?? '—',
    },
    {
      title: 'Markdown 字符',
      dataIndex: 'markdown',
      width: 140,
      render: (value?: string | null) => value?.length ?? 0,
    },
    {
      title: '操作',
      key: 'action',
      width: 100,
      fixed: 'right',
      render: (_, page) => <Button type="link" icon={<EyeOutlined />} onClick={() => setSelectedPage(page)}>查看</Button>,
    },
  ]

  const presentation = status ? statusPresentation[status.status] : undefined
  const percentage = status ? crawlProgress(status.completed, status.total) : 0

  return (
    <div className="panel-stack">
      {contextHolder}
      <Card className="form-card" title="抓取小型站点" extra={<Space><Tag color="purple">Crawl</Tag><Tag>建议先用 10 页测试</Tag></Space>}>
        <Form
          name="crawl-form"
          form={form}
          layout="vertical"
          initialValues={{
            url: 'https://example.com',
            limit: 50,
            maxDiscoveryDepth: 2,
            maxConcurrency: 2,
            includePaths: '',
            excludePaths: '',
            onlyMainContent: true,
          }}
          onFinish={(values) => void submit(values)}
        >
          <div className="primary-form-row">
            <Form.Item
              className="grow-field"
              label="根 URL"
              name="url"
              validateTrigger="onBlur"
              rules={[{ validator: (_, value: string) => {
                const problem = validateHttpUrl(value ?? '')
                return problem ? Promise.reject(new Error(problem)) : Promise.resolve()
              } }]}
            >
              <Input size="large" allowClear placeholder="https://docs.example.com" />
            </Form.Item>
            <Form.Item label=" ">
              <Button size="large" type="primary" htmlType="submit" loading={startLoading} icon={<SendOutlined />}>
                创建 Crawl 任务
              </Button>
            </Form.Item>
          </div>
          <div className="number-grid three-columns">
            <Form.Item label="最大页数" name="limit" rules={[{ required: true }]}>
              <InputNumber min={1} max={500} style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item label="最大深度" name="maxDiscoveryDepth" rules={[{ required: true }]}>
              <InputNumber min={0} max={5} style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item label="最大并发" name="maxConcurrency" rules={[{ required: true }]}>
              <InputNumber min={1} max={5} style={{ width: '100%' }} />
            </Form.Item>
          </div>
          <Form.Item label="每页只保留正文" name="onlyMainContent" valuePropName="checked">
            <Switch />
          </Form.Item>
          <Collapse
            ghost
            items={[{
              key: 'advanced',
              label: '路径规则（高级设置）',
              children: (
                <div className="number-grid two-columns">
                  <Form.Item
                    label="Include Paths（每行一条）"
                    name="includePaths"
                    rules={[{ validator: (_, value?: string) => {
                      const problem = validatePathRules(value)
                      return problem ? Promise.reject(new Error(problem)) : Promise.resolve()
                    } }]}
                  >
                    <Input.TextArea rows={5} placeholder={'^/docs/\n^/guides/'} />
                  </Form.Item>
                  <Form.Item
                    label="Exclude Paths（每行一条）"
                    name="excludePaths"
                    rules={[{ validator: (_, value?: string) => {
                      const problem = validatePathRules(value)
                      return problem ? Promise.reject(new Error(problem)) : Promise.resolve()
                    } }]}
                  >
                    <Input.TextArea rows={5} placeholder={'/login\n/search'} />
                  </Form.Item>
                </div>
              ),
            }]}
          />
        </Form>
      </Card>

      {startLoading ? <Card className="result-card"><Skeleton active paragraph={{ rows: 6 }} /></Card> : null}
      {!startLoading && requestError && !jobId ? <RequestErrorAlert error={requestError} onRetry={() => form.submit()} /> : null}
      {!startLoading && !jobId && !requestError ? <Card className="empty-card"><Empty description="创建任务后，这里会每 2 秒更新抓取进度。" /></Card> : null}

      {jobId && status ? (
        <Card
          className="result-card"
          title={<Space><span>Crawl 任务</span>{presentation ? <Tag color={presentation.color}>{presentation.label}</Tag> : null}</Space>}
          extra={
            <Space wrap>
              <Button icon={<ReloadOutlined spin={refreshing} />} loading={refreshing} onClick={() => void pollOnce(jobId, true)}>立即刷新</Button>
              <Button icon={<DownloadOutlined />} onClick={() => downloadJson(`crawl-${jobId}.json`, { success: true, data: status })}>下载 JSON</Button>
            </Space>
          }
        >
          <div className="job-summary">
            <Descriptions size="small" column={{ xs: 1, sm: 2, md: 3 }}>
              <Descriptions.Item label="Job ID">
                <Typography.Text copyable={{ text: jobId }}>{jobId}</Typography.Text>
              </Descriptions.Item>
              <Descriptions.Item label="已完成">{status.completed} / {status.total || '未知'}</Descriptions.Item>
              <Descriptions.Item label="最近更新">{lastUpdated ? lastUpdated.toLocaleString('zh-CN') : '等待首次查询'}</Descriptions.Item>
            </Descriptions>
            {status.total > 0 ? (
              <Progress percent={percentage} status={presentation?.progress} />
            ) : (
              <Typography.Text type="secondary">等待 Firecrawl 返回任务总数…</Typography.Text>
            )}
          </div>

          {requestError ? (
            <Alert
              className="inline-alert"
              type={pollingPaused ? 'warning' : 'error'}
              showIcon
              message={requestError.title}
              description={
                <Space direction="vertical" size={8}>
                  <span>{requestError.message}</span>
                  <Typography.Text type="secondary">
                    重试次数：{pollErrorCount}/3
                    {pollingPaused ? '，自动查询已暂停。' : '，正在自动重试。'}
                  </Typography.Text>
                  {requestError.traceId ? (
                    <Typography.Text type="secondary" copyable>
                      Trace ID：{requestError.traceId}
                    </Typography.Text>
                  ) : null}
                  {pollingPaused ? <Button size="small" onClick={continuePolling}>继续查询</Button> : null}
                </Space>
              }
            />
          ) : null}
          {status.status === 'failed' ? <Alert className="inline-alert" type="error" showIcon message="Crawl 任务失败" description={status.error || 'Firecrawl 未提供更多错误信息。'} /> : null}
          {status.status === 'cancelled' ? <Alert className="inline-alert" type="warning" showIcon message="Crawl 任务已取消" /> : null}

          <div className="summary-grid crawl-statistics">
            <Statistic title="已完成页面" value={status.completed} />
            <Statistic title="任务总数" value={status.total || '—'} />
            <Statistic title="当前进度" value={status.total > 0 ? percentage : '—'} suffix={status.total > 0 ? '%' : undefined} />
          </div>

          {status.pages.length ? (
            <Table<PageDocument>
              rowKey={(page, index) => `${page.metadata.sourceUrl}-${index ?? 0}`}
              columns={pageColumns}
              dataSource={status.pages}
              pagination={{ defaultPageSize: 10, showSizeChanger: true }}
              scroll={{ x: 900 }}
            />
          ) : status.status === 'completed' ? (
            <Empty description="任务已完成，但没有返回页面内容。" />
          ) : (
            <Typography.Text type="secondary">页面结果会在 Firecrawl 返回后显示。</Typography.Text>
          )}
        </Card>
      ) : null}

      <Drawer
        title={selectedPage?.metadata.title || '页面 Markdown'}
        width="min(860px, 94vw)"
        open={Boolean(selectedPage)}
        onClose={() => setSelectedPage(undefined)}
        extra={
          selectedPage?.markdown ? (
            <Button icon={<CopyOutlined />} onClick={() => {
              void copyText(selectedPage.markdown ?? '').then(() => messageApi.success('Markdown 已复制')).catch(() => messageApi.error('复制失败'))
            }}>复制</Button>
          ) : null
        }
      >
        {selectedPage?.markdown ? <MarkdownView markdown={selectedPage.markdown} /> : <Empty description="此页面没有 Markdown" />}
      </Drawer>
    </div>
  )
}
