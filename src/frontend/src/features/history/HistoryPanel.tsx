import { DeleteOutlined, RedoOutlined } from '@ant-design/icons'
import { Button, Card, Empty, Popconfirm, Space, Table, Tag, Tooltip, type TableProps } from 'antd'
import type { HistoryRecord } from '../../utils/history'

interface HistoryPanelProps {
  records: HistoryRecord[]
  onRefill: (record: HistoryRecord) => void
  onDelete: (id: string) => void
  onClear: () => void
}

const typeLabels: Record<HistoryRecord['type'], string> = {
  scrape: '单页抓取',
  map: '站点 Map',
  crawl: '整站抓取',
}

export function HistoryPanel({ records, onRefill, onDelete, onClear }: HistoryPanelProps) {
  const columns: TableProps<HistoryRecord>['columns'] = [
    {
      title: '类型',
      dataIndex: 'type',
      width: 120,
      render: (type: HistoryRecord['type']) => <Tag color={type === 'scrape' ? 'blue' : type === 'map' ? 'cyan' : 'purple'}>{typeLabels[type]}</Tag>,
    },
    {
      title: 'URL',
      dataIndex: 'url',
      ellipsis: { showTitle: false },
      render: (url: string) => <Tooltip title={url}><span>{url}</span></Tooltip>,
    },
    {
      title: '状态',
      dataIndex: 'status',
      width: 90,
      render: (status: HistoryRecord['status']) => <Tag color={status === 'success' ? 'success' : 'error'}>{status === 'success' ? '成功' : '失败'}</Tag>,
    },
    {
      title: 'Job ID',
      dataIndex: 'jobId',
      width: 180,
      ellipsis: true,
      render: (jobId?: string) => jobId || '—',
    },
    {
      title: '时间',
      dataIndex: 'createdAt',
      width: 190,
      render: (value: string) => new Date(value).toLocaleString('zh-CN'),
    },
    {
      title: '操作',
      key: 'actions',
      width: 190,
      fixed: 'right',
      render: (_, record) => (
        <Space>
          <Button type="link" size="small" icon={<RedoOutlined />} onClick={() => onRefill(record)}>重新填入</Button>
          <Popconfirm title="删除这条记录？" okText="删除" cancelText="取消" onConfirm={() => onDelete(record.id)}>
            <Button danger type="link" size="small" icon={<DeleteOutlined />}>删除</Button>
          </Popconfirm>
        </Space>
      ),
    },
  ]

  return (
    <Card
      className="result-card"
      title="最近记录"
      extra={
        <Popconfirm
          title="清空全部最近记录？"
          description="清空后无法恢复。"
          okText="清空"
          cancelText="取消"
          onConfirm={onClear}
          disabled={!records.length}
        >
          <Button danger icon={<DeleteOutlined />} disabled={!records.length}>清空全部</Button>
        </Popconfirm>
      }
    >
      {records.length ? (
        <Table<HistoryRecord>
          rowKey="id"
          columns={columns}
          dataSource={records}
          pagination={{ pageSize: 10, hideOnSinglePage: true }}
          scroll={{ x: 1000 }}
        />
      ) : <Empty description="还没有最近记录。成功或失败的操作摘要会保存在当前浏览器中。" />}
    </Card>
  )
}
