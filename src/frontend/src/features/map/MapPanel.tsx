import { CopyOutlined, DownloadOutlined, GlobalOutlined, SearchOutlined } from '@ant-design/icons'
import {
  Button,
  Card,
  Empty,
  Form,
  Input,
  InputNumber,
  Skeleton,
  Space,
  Statistic,
  Table,
  Tag,
  Tooltip,
  message,
  type TableProps,
} from 'antd'
import { useEffect, useMemo, useState } from 'react'
import { mapWebsite, toUserFacingError, type UserFacingError } from '../../api/client'
import type { MapData, MapLink } from '../../api/types'
import { RequestErrorAlert } from '../../components/RequestErrorAlert'
import type { AddHistory, RefillRequest } from '../../uiTypes'
import { copyText } from '../../utils/clipboard'
import { downloadJson } from '../../utils/download'
import { safeExternalUrl, validateHttpUrl } from '../../utils/validation'

interface MapFormValues {
  url: string
  search?: string
  limit: number
}

interface MapPanelProps {
  refill?: RefillRequest
  onAddHistory: AddHistory
}

export function MapPanel({ refill, onAddHistory }: MapPanelProps) {
  const [form] = Form.useForm<MapFormValues>()
  const [messageApi, contextHolder] = message.useMessage()
  const [result, setResult] = useState<MapData>()
  const [error, setError] = useState<UserFacingError>()
  const [loading, setLoading] = useState(false)
  const [filter, setFilter] = useState('')

  useEffect(() => {
    if (refill?.record.type === 'map') form.setFieldsValue({ url: refill.record.url })
  }, [form, refill])

  const submit = async (values: MapFormValues) => {
    const url = values.url.trim()
    setLoading(true)
    setResult(undefined)
    setError(undefined)
    setFilter('')
    try {
      const data = await mapWebsite({
        url,
        search: values.search?.trim() || null,
        limit: values.limit,
      })
      setResult(data)
      onAddHistory({ type: 'map', url, status: 'success' })
      messageApi.success(`发现 ${data.count} 个 URL`)
    } catch (requestError) {
      setError(toUserFacingError(requestError))
      onAddHistory({ type: 'map', url, status: 'failure' })
    } finally {
      setLoading(false)
    }
  }

  const filteredLinks = useMemo(() => {
    const keyword = filter.trim().toLocaleLowerCase()
    if (!keyword) return result?.links ?? []
    return (result?.links ?? []).filter((link) =>
      [link.title, link.url, link.description].some((value) =>
        value?.toLocaleLowerCase().includes(keyword),
      ),
    )
  }, [filter, result])

  const columns: TableProps<MapLink>['columns'] = [
    { title: '标题', dataIndex: 'title', width: 220, render: (value: string | null) => value || '—' },
    {
      title: 'URL',
      dataIndex: 'url',
      width: 420,
      ellipsis: { showTitle: false },
      render: (url: string) => {
        const href = safeExternalUrl(url)
        return (
          <Tooltip title={url}>
            {href ? <a href={href} target="_blank" rel="noopener noreferrer">{url}</a> : <span>{url}</span>}
          </Tooltip>
        )
      },
    },
    { title: '描述', dataIndex: 'description', ellipsis: true, render: (value: string | null) => value || '—' },
    {
      title: '操作',
      key: 'actions',
      width: 90,
      fixed: 'right',
      render: (_, link) => (
        <Button type="link" size="small" icon={<CopyOutlined />} onClick={() => {
          void copyText(link.url).then(() => messageApi.success('URL 已复制')).catch(() => messageApi.error('复制失败'))
        }}>复制</Button>
      ),
    },
  ]

  return (
    <div className="panel-stack">
      {contextHolder}
      <Card className="form-card" title="发现站点 URL" extra={<Tag color="cyan">Map</Tag>}>
        <Form
          name="map-form"
          form={form}
          layout="vertical"
          initialValues={{ url: 'https://example.com', search: '', limit: 500 }}
          onFinish={(values) => void submit(values)}
        >
          <div className="map-form-grid">
            <Form.Item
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
            <Form.Item label="搜索关键词" name="search">
              <Input size="large" allowClear placeholder="可选，例如 api" maxLength={200} />
            </Form.Item>
            <Form.Item label="最大结果数" name="limit" rules={[{ required: true }]}>
              <InputNumber size="large" min={1} max={5000} style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item label=" ">
              <Button block size="large" type="primary" htmlType="submit" loading={loading} icon={<GlobalOutlined />}>
                获取 URL
              </Button>
            </Form.Item>
          </div>
        </Form>
      </Card>

      {loading ? <Card className="result-card"><Skeleton active paragraph={{ rows: 8 }} /></Card> : null}
      {!loading && error ? <RequestErrorAlert error={error} onRetry={() => form.submit()} /> : null}
      {!loading && !error && !result ? <Card className="empty-card"><Empty description="输入站点根地址后获取 URL 列表。" /></Card> : null}
      {!loading && result ? (
        <Card
          className="result-card"
          title={<Space><span>站点 URL</span><Tag>{filteredLinks.length} / {result.count}</Tag></Space>}
          extra={
            <Space wrap>
              <Button icon={<CopyOutlined />} disabled={!result.links.length} onClick={() => {
                void copyText(result.links.map((item) => item.url).join('\n')).then(() => messageApi.success('全部 URL 已复制')).catch(() => messageApi.error('复制失败'))
              }}>复制全部</Button>
              <Button icon={<DownloadOutlined />} onClick={() => downloadJson('site-map.json', { success: true, data: result })}>下载 JSON</Button>
            </Space>
          }
        >
          <div className="table-toolbar">
            <Statistic title="返回总数" value={result.count} />
            <Input
              allowClear
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
              prefix={<SearchOutlined />}
              placeholder="在标题、URL、描述中筛选"
            />
          </div>
          <Table<MapLink>
            rowKey={(record, index) => `${record.url}-${index ?? 0}`}
            columns={columns}
            dataSource={filteredLinks}
            pagination={{ defaultPageSize: 20, showSizeChanger: true, showTotal: (total) => `共 ${total} 条` }}
            scroll={{ x: 1000 }}
          />
        </Card>
      ) : null}
    </div>
  )
}
