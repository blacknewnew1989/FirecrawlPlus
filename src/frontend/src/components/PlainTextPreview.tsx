import { Alert } from 'antd'

export const MAX_PLAIN_TEXT_PREVIEW_LENGTH = 200_000

interface PlainTextPreviewProps {
  text: string
}

export function PlainTextPreview({ text }: PlainTextPreviewProps) {
  const truncated = text.length > MAX_PLAIN_TEXT_PREVIEW_LENGTH
  const preview = truncated ? text.slice(0, MAX_PLAIN_TEXT_PREVIEW_LENGTH) : text

  return (
    <div className="plain-text-preview">
      {truncated ? (
        <Alert
          className="preview-alert"
          type="info"
          showIcon
          message="内容较长，预览仅显示前 200,000 个字符；复制和下载仍保留完整内容。"
        />
      ) : null}
      <pre className="raw-output">{preview}</pre>
    </div>
  )
}
