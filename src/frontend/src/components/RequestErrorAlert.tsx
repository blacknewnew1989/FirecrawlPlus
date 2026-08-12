import { Alert, Button, Space, Typography } from 'antd'
import type { UserFacingError } from '../api/client'

interface RequestErrorAlertProps {
  error: UserFacingError
  onRetry?: () => void
}

export function RequestErrorAlert({ error, onRetry }: RequestErrorAlertProps) {
  return (
    <Alert
      type="error"
      showIcon
      message={error.title}
      description={
        <Space direction="vertical" size={8}>
          <span>{error.message}</span>
          {error.traceId ? (
            <Typography.Text type="secondary" copyable>
              Trace ID：{error.traceId}
            </Typography.Text>
          ) : null}
          {onRetry ? (
            <Button size="small" onClick={onRetry}>
              重新尝试
            </Button>
          ) : null}
        </Space>
      }
    />
  )
}
