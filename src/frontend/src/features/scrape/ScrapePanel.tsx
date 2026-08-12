import {
  CopyOutlined,
  DownloadOutlined,
  FileMarkdownOutlined,
  StopOutlined,
} from '@ant-design/icons'
import {
  Alert,
  Button,
  Card,
  Checkbox,
  Collapse,
  Descriptions,
  Empty,
  Form,
  Input,
  InputNumber,
  List,
  Skeleton,
  Space,
  Statistic,
  Switch,
  Tabs,
  Tag,
  Typography,
  message,
} from 'antd'
import { useEffect, useMemo, useRef, useState } from 'react'
import { scrapePage, toUserFacingError, type UserFacingError } from '../../api/client'
import type { PageDocument, ScrapeFormat } from '../../api/types'
import { MarkdownView } from '../../components/MarkdownView'
import { PlainTextPreview } from '../../components/PlainTextPreview'
import { RequestErrorAlert } from '../../components/RequestErrorAlert'
import type { AddHistory, RefillRequest } from '../../uiTypes'
import { copyText } from '../../utils/clipboard'
import { downloadJson, downloadText, sanitizeFilename } from '../../utils/download'
import { safeExternalUrl, validateHttpUrl } from '../../utils/validation'

interface ScrapeFormValues {
  url: string
  formats: ScrapeFormat[]
  onlyMainContent: boolean
  timeoutMs: number
  maxAgeMs: number
}

interface ScrapePanelProps {
  refill?: RefillRequest
  onAddHistory: AddHistory
}

function resultName(result: PageDocument) {
  if (result.metadata.title) return sanitizeFilename(result.metadata.title)
  try {
    return sanitizeFilename(new URL(result.metadata.sourceUrl).hostname)
  } catch {
    return 'scrape-result'
  }
}

export function ScrapePanel({ refill, onAddHistory }: ScrapePanelProps) {
  const [form] = Form.useForm<ScrapeFormValues>()
  const [messageApi, contextHolder] = message.useMessage()
  const [result, setResult] = useState<PageDocument>()
  const [error, setError] = useState<UserFacingError>()
  const [loading, setLoading] = useState(false)
  const controllerRef = useRef<AbortController | null>(null)

  useEffect(() => {
    if (refill?.record.type === 'scrape') {
      form.setFieldsValue({ url: refill.record.url })
    }
  }, [form, refill])

  useEffect(() => () => controllerRef.current?.abort(), [])

  const submit = async (values: ScrapeFormValues) => {
    const url = values.url.trim()
    const controller = new AbortController()
    controllerRef.current = controller
    setLoading(true)
    setResult(undefined)
    setError(undefined)

    try {
      const data = await scrapePage({ ...values, url }, controller.signal)
      setResult(data)
      onAddHistory({ type: 'scrape', url, status: 'success' })
      messageApi.success('抓取完成')
    } catch (requestError) {
      const displayError = toUserFacingError(requestError)
      setError(displayError)
      if (!controller.signal.aborted) {
        onAddHistory({ type: 'scrape', url, status: 'failure' })
      }
    } finally {
      if (controllerRef.current === controller) {
        controllerRef.current = null
        setLoading(false)
      }
    }
  }

  const markdown = result?.markdown ?? ''
  const html = result?.html ?? ''
  const links = useMemo(() => result?.links ?? [], [result])
  const filename = result ? resultName(result) : 'scrape-result'

  const resultTabs = useMemo(
    () =>
      result
        ? [
            {
              key: 'preview',
              label: '预览',
              children: markdown ? <MarkdownView markdown={markdown} /> : <Empty description="响应中没有 Markdown" />,
            },
            {
              key: 'markdown',
              label: 'Markdown',
              children: markdown ? <PlainTextPreview text={markdown} /> : <Empty description="未请求或未返回 Markdown" />,
            },
            {
              key: 'html',
              label: 'HTML',
              children: (
                <div className="panel-stack">
                  <Alert type="info" showIcon message="HTML 仅作为纯文本显示，不会在页面中执行。" />
                  {html ? <PlainTextPreview text={html} /> : <Empty description="未请求或未返回 HTML" />}
                </div>
              ),
            },
            {
              key: 'links',
              label: `链接 (${links.length})`,
              children: links.length ? (
                <List
                  size="small"
                  dataSource={links}
                  renderItem={(url) => {
                    const href = safeExternalUrl(url)
                    return (
                      <List.Item>
                        {href ? <a href={href} target="_blank" rel="noopener noreferrer">{url}</a> : <span>{url}</span>}
                      </List.Item>
                    )
                  }}
                />
              ) : <Empty description="没有返回链接" />,
            },
            {
              key: 'metadata',
              label: 'Metadata',
              children: (
                <Descriptions bordered size="small" column={{ xs: 1, sm: 1, md: 2 }}>
                  <Descriptions.Item label="标题">{result.metadata.title || '—'}</Descriptions.Item>
                  <Descriptions.Item label="HTTP 状态">{result.metadata.statusCode ?? '—'}</Descriptions.Item>
                  <Descriptions.Item label="语言">{result.metadata.language || '—'}</Descriptions.Item>
                  <Descriptions.Item label="来源 URL">{result.metadata.sourceUrl}</Descriptions.Item>
                  <Descriptions.Item label="描述" span={2}>{result.metadata.description || '—'}</Descriptions.Item>
                </Descriptions>
              ),
            },
          ]
        : [],
    [html, links, markdown, result],
  )

  return (
    <div className="panel-stack">
      {contextHolder}
      <Card className="form-card" title="抓取单个网页" extra={<Tag color="blue">Scrape</Tag>}>
        <Form
          name="scrape-form"
          form={form}
          layout="vertical"
          initialValues={{
            url: 'https://example.com',
            formats: ['markdown', 'links'],
            onlyMainContent: true,
            timeoutMs: 60_000,
            maxAgeMs: 300_000,
          }}
          onFinish={(values) => void submit(values)}
        >
          <div className="primary-form-row">
            <Form.Item
              label="网页 URL"
              name="url"
              className="grow-field"
              validateTrigger="onBlur"
              rules={[{ validator: (_, value: string) => {
                const problem = validateHttpUrl(value ?? '')
                return problem ? Promise.reject(new Error(problem)) : Promise.resolve()
              } }]}
            >
              <Input size="large" placeholder="https://example.com/article" allowClear />
            </Form.Item>
            <Form.Item label=" ">
              <Space>
                <Button type="primary" size="large" htmlType="submit" loading={loading} icon={<FileMarkdownOutlined />}>
                  开始抓取
                </Button>
                {loading ? (
                  <Button size="large" icon={<StopOutlined />} onClick={() => controllerRef.current?.abort()}>
                    取消等待
                  </Button>
                ) : null}
              </Space>
            </Form.Item>
          </div>
          <div className="secondary-form-row">
            <Form.Item
              label="输出格式"
              name="formats"
              rules={[{ required: true, message: '至少选择一种输出格式。' }]}
            >
              <Checkbox.Group
                options={[
                  { label: 'Markdown', value: 'markdown' },
                  { label: 'HTML', value: 'html' },
                  { label: 'Links', value: 'links' },
                ]}
              />
            </Form.Item>
            <Form.Item label="只保留正文" name="onlyMainContent" valuePropName="checked">
              <Switch />
            </Form.Item>
          </div>
          <Collapse
            ghost
            items={[{
              key: 'advanced',
              label: '高级设置',
              children: (
                <div className="number-grid two-columns">
                  <Form.Item label="超时（毫秒）" name="timeoutMs" rules={[{ required: true }]}>
                    <InputNumber min={5_000} max={60_000} step={5_000} style={{ width: '100%' }} />
                  </Form.Item>
                  <Form.Item label="缓存时长（毫秒）" name="maxAgeMs" rules={[{ required: true }]}>
                    <InputNumber min={0} max={604_800_000} step={60_000} style={{ width: '100%' }} />
                  </Form.Item>
                </div>
              ),
            }]}
          />
        </Form>
      </Card>

      {loading ? (
        <Card className="result-card">
          <Skeleton active paragraph={{ rows: 7 }} />
          <Typography.Text type="secondary">正在访问目标网页并转换内容…</Typography.Text>
        </Card>
      ) : null}
      {!loading && error ? <RequestErrorAlert error={error} onRetry={() => form.submit()} /> : null}
      {!loading && !error && !result ? (
        <Card className="empty-card"><Empty description="输入公开网页地址后开始抓取，结果会显示在这里。" /></Card>
      ) : null}
      {!loading && result ? (
        <Card
          className="result-card"
          title={result.metadata.title || '抓取结果'}
          extra={
            <Space wrap>
              <Button icon={<CopyOutlined />} disabled={!markdown} onClick={() => {
                void copyText(markdown).then(() => messageApi.success('Markdown 已复制')).catch((copyError: unknown) => messageApi.error(copyError instanceof Error ? copyError.message : '复制失败'))
              }}>复制 Markdown</Button>
              <Button icon={<DownloadOutlined />} disabled={!markdown} onClick={() => downloadText(`${filename}.md`, markdown, 'text/markdown')}>下载 MD</Button>
              <Button icon={<DownloadOutlined />} onClick={() => downloadJson(`${filename}.json`, { success: true, data: result })}>下载 JSON</Button>
            </Space>
          }
        >
          <div className="summary-grid">
            <Statistic title="HTTP 状态" value={result.metadata.statusCode ?? '—'} />
            <Statistic title="Markdown 字符" value={markdown.length} />
            <Statistic title="链接数" value={links.length} />
          </div>
          <Tabs items={resultTabs} />
        </Card>
      ) : null}
    </div>
  )
}
