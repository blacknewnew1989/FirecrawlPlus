import {
  ApiOutlined,
  CloudServerOutlined,
  ReloadOutlined,
  RocketOutlined,
} from '@ant-design/icons'
import { Button, Space, Tag, Tooltip, Typography } from 'antd'
import { useCallback, useEffect, useRef, useState } from 'react'
import { getHealth, toUserFacingError } from '../api/client'
import type { HealthData } from '../api/types'

const TARGET_FIRECRAWL_VERSION = 'v2.11.162'

function checkedAtLabel(value?: string) {
  if (!value) return '尚未检查'
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '检查时间未知' : date.toLocaleString('zh-CN')
}

export function StatusHeader() {
  const [health, setHealth] = useState<HealthData>()
  const [checking, setChecking] = useState(false)
  const [errorMessage, setErrorMessage] = useState<string>()
  const controllerRef = useRef<AbortController | null>(null)

  const checkHealth = useCallback(async () => {
    controllerRef.current?.abort()
    const controller = new AbortController()
    controllerRef.current = controller
    setChecking(true)
    setErrorMessage(undefined)
    try {
      setHealth(await getHealth(controller.signal))
    } catch (error) {
      if (controller.signal.aborted) return
      setHealth(undefined)
      setErrorMessage(toUserFacingError(error).message)
    } finally {
      if (controllerRef.current === controller) {
        setChecking(false)
        controllerRef.current = null
      }
    }
  }, [])

  useEffect(() => {
    void checkHealth()
    return () => controllerRef.current?.abort()
  }, [checkHealth])

  return (
    <header className="hero-header">
      <div className="brand-block">
        <div className="brand-icon" aria-hidden="true">
          <RocketOutlined />
        </div>
        <div>
          <Typography.Title level={2}>Local Web Data Console</Typography.Title>
          <Typography.Text type="secondary">
            Powered by Firecrawl {TARGET_FIRECRAWL_VERSION}
          </Typography.Text>
        </div>
      </div>

      <div className="status-block">
        <Space size={[8, 8]} wrap>
          <Tag icon={<CloudServerOutlined />} color="success">
            Web UI 可用
          </Tag>
          <Tooltip title={errorMessage}>
            <Tag icon={<ApiOutlined />} color={health ? 'success' : checking ? 'processing' : 'error'}>
              Backend {health ? '可用' : checking ? '检查中' : '不可用'}
            </Tag>
          </Tooltip>
          <Tag
            color={
              health?.firecrawl === 'ok'
                ? 'success'
                : checking
                  ? 'processing'
                  : 'error'
            }
          >
            Firecrawl {health?.firecrawl === 'ok' ? '可用' : checking ? '检查中' : '不可用'}
          </Tag>
          <Button
            icon={<ReloadOutlined spin={checking} />}
            loading={checking}
            onClick={() => void checkHealth()}
          >
            重新检查
          </Button>
        </Space>
        <Typography.Text type="secondary" className="check-time">
          目标版本 {health?.firecrawlVersion || TARGET_FIRECRAWL_VERSION} · 最近检查：
          {checkedAtLabel(health?.checkedAt)}
        </Typography.Text>
      </div>
    </header>
  )
}
