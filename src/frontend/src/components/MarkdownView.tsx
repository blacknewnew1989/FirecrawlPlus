import { Alert } from 'antd'
import ReactMarkdown from 'react-markdown'
import rehypeSanitize from 'rehype-sanitize'

const MAX_PREVIEW_LENGTH = 200_000

interface MarkdownViewProps {
  markdown: string
}

export function MarkdownView({ markdown }: MarkdownViewProps) {
  const truncated = markdown.length > MAX_PREVIEW_LENGTH
  const preview = truncated ? markdown.slice(0, MAX_PREVIEW_LENGTH) : markdown

  return (
    <div className="markdown-preview">
      {truncated ? (
        <Alert
          className="preview-alert"
          type="info"
          showIcon
          message="内容较长，预览仅显示前 200,000 个字符；复制和下载仍保留完整内容。"
        />
      ) : null}
      <ReactMarkdown
        rehypePlugins={[rehypeSanitize]}
        components={{
          a: ({ children, href, ...props }) => (
            <a
              {...props}
              href={href}
              target="_blank"
              rel="noopener noreferrer"
            >
              {children}
            </a>
          ),
          img: ({ alt }) => (
            <span className="blocked-markdown-image" role="note">
              {alt ? `外部图片已阻止：${alt}` : '外部图片已阻止'}
            </span>
          ),
        }}
      >
        {preview}
      </ReactMarkdown>
    </div>
  )
}
