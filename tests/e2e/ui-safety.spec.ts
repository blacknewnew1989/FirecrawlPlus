import { readFile } from 'node:fs/promises'
import { expect, test, type Page } from '@playwright/test'

const healthyResponse = {
  success: true,
  data: {
    api: 'ok',
    firecrawl: 'ok',
    firecrawlVersion: 'v2.11.162',
    checkedAt: new Date().toISOString(),
  },
}

async function stubHealthyStatus(page: Page) {
  await page.route('**/api/health', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(healthyResponse),
    })
  })
}

async function expectNoDocumentOverflow(page: Page) {
  await expect.poll(() => page.evaluate(() => (
    document.documentElement.scrollWidth <= window.innerWidth
      && document.body.scrollWidth <= window.innerWidth
  ))).toBe(true)
}

test('Markdown 与 HTML 恶意夹具不会在页面中执行', async ({ page }) => {
  const marker = 'crawler-console-xss-marker'
  const trackingUrl = 'http://127.0.0.1:39999/markdown-image-probe'
  const malicious = `<img src="x" onerror="window.__crawlerConsoleXss='${marker}'"><script>window.__crawlerConsoleXss='${marker}'</script>`
  let trackingRequestCount = 0

  page.on('request', (request) => {
    if (request.url() === trackingUrl) trackingRequestCount += 1
  })

  await page.setViewportSize({ width: 1024, height: 800 })

  await stubHealthyStatus(page)
  await page.route('**/api/scrape', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        success: true,
        data: {
          markdown: `# 安全预览\n\n${malicious}\n\n![tracking](${trackingUrl})`,
          html: malicious,
          links: [],
          metadata: {
            title: '安全夹具',
            description: null,
            sourceUrl: 'https://example.com/',
            statusCode: 200,
            language: 'zh',
          },
        },
      }),
    })
  })

  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Local Web Data Console' })).toBeVisible()
  const bodyText = await page.locator('body').innerText()
  expect(bodyText).not.toMatch(/登录|注册|用户管理|角色管理|权限管理|API Key 管理/)
  expect(await page.evaluate(
    () => document.documentElement.scrollWidth > window.innerWidth,
  )).toBe(false)

  await page.getByRole('button', { name: '开始抓取' }).click()
  await expect(page.getByRole('button', { name: '复制 Markdown' })).toBeVisible()

  expect(await page.locator('img[src="x"]').count()).toBe(0)
  await expect(page.getByText('外部图片已阻止：tracking')).toBeVisible()
  expect(await page.locator(`img[src="${trackingUrl}"]`).count()).toBe(0)
  expect(trackingRequestCount).toBe(0)
  expect(await page.evaluate(() => (window as typeof window & {
    __crawlerConsoleXss?: string
  }).__crawlerConsoleXss)).toBeUndefined()

  await page.getByRole('tab', { name: 'HTML', exact: true }).click()
  await expect(page.getByText('HTML 仅作为纯文本显示，不会在页面中执行。')).toBeVisible()
  await expect(page.locator('pre.raw-output')).toContainText(marker)
  expect(await page.locator('img[src="x"]').count()).toBe(0)
  expect(trackingRequestCount).toBe(0)
  expect(await page.evaluate(() => (window as typeof window & {
    __crawlerConsoleXss?: string
  }).__crawlerConsoleXss)).toBeUndefined()
})

test('超长 Markdown 与 HTML 只渲染前 200,000 个字符', async ({ page }) => {
  const previewLength = 200_000
  const markdownTailMarker = 'MARKDOWN_TAIL_MUST_NOT_RENDER'
  const htmlTailMarker = 'HTML_TAIL_MUST_NOT_RENDER'
  const markdown = `${'M'.repeat(previewLength)}${markdownTailMarker}`
  const html = `${'H'.repeat(previewLength)}${htmlTailMarker}`

  await stubHealthyStatus(page)
  await page.route('**/api/scrape', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        success: true,
        data: {
          markdown,
          html,
          links: [],
          metadata: {
            title: '超长内容夹具',
            description: null,
            sourceUrl: 'https://example.com/',
            statusCode: 200,
            language: 'zh',
          },
        },
      }),
    })
  })

  await page.goto('/')
  await page.getByRole('button', { name: '开始抓取' }).click()
  await expect(page.getByRole('button', { name: '复制 Markdown' })).toBeVisible()

  await expect(page.locator('.markdown-preview .preview-alert')).toContainText(
    '预览仅显示前 200,000 个字符',
  )
  const renderedMarkdown = await page.locator('.markdown-preview > p').textContent()
  expect(renderedMarkdown).toHaveLength(previewLength)
  expect(renderedMarkdown).not.toContain(markdownTailMarker)
  await expect(page.locator('body')).not.toContainText(markdownTailMarker)

  const markdownDownloadPromise = page.waitForEvent('download')
  await page.getByRole('button', { name: '下载 MD' }).click()
  const markdownDownload = await markdownDownloadPromise
  const markdownDownloadPath = await markdownDownload.path()
  expect(markdownDownloadPath).not.toBeNull()
  expect(await readFile(markdownDownloadPath!, 'utf8')).toBe(markdown)

  await page.getByRole('tab', { name: 'HTML', exact: true }).click()
  await expect(page.locator('.plain-text-preview .preview-alert')).toContainText(
    '预览仅显示前 200,000 个字符',
  )
  const renderedHtml = await page.locator('pre.raw-output').textContent()
  expect(renderedHtml).toHaveLength(previewLength)
  expect(renderedHtml).not.toContain(htmlTailMarker)
  await expect(page.locator('body')).not.toContainText(htmlTailMarker)

  await page.getByRole('tab', { name: /站点 Map/ }).click()
  await expect(page.getByRole('button', { name: '获取 URL' })).toBeEnabled()
  await page.getByRole('tab', { name: /单页抓取/ }).click()
  await expect(page.getByRole('button', { name: '复制 Markdown' })).toBeEnabled()
})

test('768px 下无整页溢出且切换功能后保留三类 URL', async ({ page }) => {
  const urls = {
    scrape: 'https://scrape-retain.example/article',
    map: 'https://map-retain.example/docs',
    crawl: 'https://crawl-retain.example/site',
  }

  await stubHealthyStatus(page)
  await page.setViewportSize({ width: 768, height: 900 })
  await page.goto('/')

  const primaryTabs = page.getByRole('tablist').first().getByRole('tab')
  await expect(primaryTabs).toHaveCount(4)
  const tabGeometry = await primaryTabs.evaluateAll((tabs) => tabs.map((tab) => {
    const box = tab.getBoundingClientRect()
    return {
      visible: box.width > 0 && box.height > 0,
      insideViewport: box.left >= 0 && box.right <= window.innerWidth,
    }
  }))
  expect(tabGeometry.every(({ visible, insideViewport }) => visible && insideViewport)).toBe(true)

  const scrapePanel = page.getByRole('tabpanel', { name: /单页抓取/ })
  await scrapePanel.getByLabel('网页 URL').fill(urls.scrape)
  await expect(scrapePanel.getByRole('button', { name: '开始抓取' })).toBeEnabled()
  await expectNoDocumentOverflow(page)

  await page.getByRole('tab', { name: /站点 Map/ }).click()
  const mapPanel = page.getByRole('tabpanel', { name: /站点 Map/ })
  await mapPanel.getByPlaceholder('https://docs.example.com').fill(urls.map)
  await expect(mapPanel.getByRole('button', { name: '获取 URL' })).toBeEnabled()
  await expectNoDocumentOverflow(page)

  await page.getByRole('tab', { name: /整站抓取/ }).click()
  const crawlPanel = page.getByRole('tabpanel', { name: /整站抓取/ })
  await crawlPanel.getByPlaceholder('https://docs.example.com').fill(urls.crawl)
  await expect(crawlPanel.getByRole('button', { name: '创建 Crawl 任务' })).toBeEnabled()
  await expectNoDocumentOverflow(page)

  await page.getByRole('tab', { name: /最近记录/ }).click()
  await expect(page.getByText('最近记录', { exact: true })).toBeVisible()
  await expectNoDocumentOverflow(page)

  await page.getByRole('tab', { name: /单页抓取/ }).click()
  await expect(scrapePanel.getByLabel('网页 URL')).toHaveValue(urls.scrape)
  await page.getByRole('tab', { name: /站点 Map/ }).click()
  await expect(mapPanel.getByPlaceholder('https://docs.example.com')).toHaveValue(urls.map)
  await page.getByRole('tab', { name: /整站抓取/ }).click()
  await expect(crawlPanel.getByPlaceholder('https://docs.example.com')).toHaveValue(urls.crawl)
})

test('Backend 不可用时页面显示统一标题、消息和 Trace ID', async ({ page }) => {
  const gatewayError = {
    success: false,
    error: {
      code: 'BACKEND_UNAVAILABLE',
      message: 'Backend 当前不可用，请检查服务状态后重试。',
      details: null,
      traceId: 'trace-gateway-ui-1',
    },
  }

  await page.route('**/api/health', async (route) => {
    await route.fulfill({
      status: 503,
      contentType: 'application/json',
      body: JSON.stringify(gatewayError),
    })
  })
  await page.route('**/api/scrape', async (route) => {
    await route.fulfill({
      status: 503,
      contentType: 'application/json',
      body: JSON.stringify(gatewayError),
    })
  })

  await page.goto('/')
  await expect(page.getByText('Backend 不可用', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: '开始抓取' }).click()

  const alert = page.locator('.ant-alert').filter({ hasText: 'trace-gateway-ui-1' })
  await expect(alert).toContainText('Backend 当前不可用')
  await expect(alert).toContainText('Backend 当前不可用，请检查服务状态后重试。')
  await expect(alert).toContainText('Trace ID：trace-gateway-ui-1')
  await expect(alert.getByRole('button', { name: '重新尝试' })).toBeVisible()
})

test('应用页面无法读取 3002 调试端口', async ({ page, request }) => {
  const target = `http://127.0.0.1:3002/v0/health/readiness?case=playwright-${Date.now()}`
  const readiness = await request.get(target, {
    headers: { 'X-Crawler-Console-Debug': '1' },
  })
  expect(readiness.status()).toBe(200)

  await page.goto('/')
  const results = await page.evaluate(async (url) => {
    const probe = async (options?: RequestInit) => {
      try {
        const response = await fetch(url, { cache: 'no-store', ...options })
        try {
          const body = await response.text()
          return {
            readable: true,
            responseType: response.type,
            status: response.status,
            bodyLength: body.length,
          }
        } catch {
          return { readable: false, responseType: response.type, status: response.status }
        }
      } catch {
        return { readable: false, rejected: true }
      }
    }

    return {
      ordinary: await probe(),
      customHeader: await probe({
        headers: { 'X-Crawler-Console-Debug': '1' },
      }),
    }
  }, target)

  expect(results.ordinary.readable).toBe(false)
  expect(results.customHeader.readable).toBe(false)
})
