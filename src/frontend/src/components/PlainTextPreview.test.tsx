import { renderToStaticMarkup } from 'react-dom/server'
import {
  MAX_PLAIN_TEXT_PREVIEW_LENGTH,
  PlainTextPreview,
} from './PlainTextPreview'

function renderPreview(text: string) {
  document.body.innerHTML = renderToStaticMarkup(<PlainTextPreview text={text} />)
  return {
    notice: document.querySelector('.preview-alert'),
    output: document.querySelector('.raw-output'),
  }
}

describe('PlainTextPreview', () => {
  it('renders small content without changing it or showing a truncation notice', () => {
    const text = '短内容 <script>不会执行</script>\n第二行'
    const { notice, output } = renderPreview(text)

    expect(notice).toBeNull()
    expect(output?.textContent).toBe(text)
    expect(output?.querySelector('script')).toBeNull()
  })

  it('renders only the first 200,000 characters and explains that full exports remain available', () => {
    const visible = `开${'a'.repeat(MAX_PLAIN_TEXT_PREVIEW_LENGTH - 1)}`
    const hidden = '这部分不应进入页面'
    const { notice, output } = renderPreview(`${visible}${hidden}`)

    expect(output?.textContent).toBe(visible)
    expect(output?.textContent).not.toContain(hidden)
    expect(notice?.textContent).toContain('预览仅显示前 200,000 个字符')
    expect(notice?.textContent).toContain('复制和下载仍保留完整内容')
  })
})
