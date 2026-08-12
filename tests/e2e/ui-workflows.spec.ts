import { readFile } from 'node:fs/promises'
import { expect, test } from '@playwright/test'

const mapTarget = process.env.E2E_MAP_URL || 'https://docs.firecrawl.dev'
const crawlTarget = process.env.E2E_CRAWL_URL || 'https://docs.firecrawl.dev'

test('真实 Map、Crawl、导出、复制和历史操作完整可用', async ({ context, page }) => {
  test.setTimeout(360_000)

  await page.goto('/')
  await expect(page.getByText('Firecrawl 可用', { exact: true })).toBeVisible()
  await context.grantPermissions(['clipboard-read', 'clipboard-write'], {
    origin: new URL(page.url()).origin,
  })

  await page.getByRole('tab', { name: /站点 Map/ }).click()
  const mapPanel = page.getByRole('tabpanel', { name: /站点 Map/ })
  await mapPanel.getByPlaceholder('https://docs.example.com').fill(mapTarget)
  await mapPanel.getByLabel('最大结果数').fill('10')
  const mapResponsePromise = page.waitForResponse((response) =>
    new URL(response.url()).pathname === '/api/map'
      && response.request().method() === 'POST',
  )
  await mapPanel.getByRole('button', { name: '获取 URL' }).click()
  const mapResponse = await mapResponsePromise
  expect(mapResponse.ok()).toBe(true)
  const mapEnvelope = await mapResponse.json() as {
    success: boolean
    data: { count: number; links: Array<{ url: string }> }
  }
  expect(mapEnvelope.success).toBe(true)
  expect(mapEnvelope.data.count).toBeGreaterThan(0)
  expect(mapEnvelope.data.links).toHaveLength(mapEnvelope.data.count)
  await expect(mapPanel.getByText(`返回总数${mapEnvelope.data.count}`, { exact: false })).toBeVisible()

  await mapPanel.getByRole('button', { name: '复制全部' }).click()
  await expect(page.getByText('全部 URL 已复制', { exact: true })).toBeVisible()
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(
    mapEnvelope.data.links.map((item) => item.url).join('\n'),
  )

  const mapDownloadPromise = page.waitForEvent('download')
  await mapPanel.getByRole('button', { name: '下载 JSON' }).click()
  const mapDownload = await mapDownloadPromise
  const mapDownloadPath = await mapDownload.path()
  expect(mapDownloadPath).not.toBeNull()
  const mapDownloadJson = JSON.parse(await readFile(mapDownloadPath!, 'utf8')) as typeof mapEnvelope
  expect(mapDownloadJson.data.links).toHaveLength(mapEnvelope.data.count)

  await page.getByRole('tab', { name: /整站抓取/ }).click()
  const crawlPanel = page.getByRole('tabpanel', { name: /整站抓取/ })
  await crawlPanel.getByPlaceholder('https://docs.example.com').fill(crawlTarget)
  await crawlPanel.getByLabel('最大页数').fill('10')
  await crawlPanel.getByLabel('最大深度').fill('1')
  await crawlPanel.getByLabel('最大并发').fill('2')

  const crawlStartPromise = page.waitForResponse((response) =>
    new URL(response.url()).pathname === '/api/crawls'
      && response.request().method() === 'POST',
  )
  const crawlTerminalPromise = page.waitForResponse(async (response) => {
    const url = new URL(response.url())
    if (!/^\/api\/crawls\/[A-Za-z0-9_-]+$/.test(url.pathname)) return false
    if (response.request().method() !== 'GET' || !response.ok()) return false
    try {
      const body = await response.json() as { data?: { status?: string } }
      return ['completed', 'failed', 'cancelled'].includes(body.data?.status || '')
    } catch {
      return false
    }
  }, { timeout: 300_000 })

  await crawlPanel.getByRole('button', { name: '创建 Crawl 任务' }).click()
  const crawlStartResponse = await crawlStartPromise
  expect(crawlStartResponse.ok()).toBe(true)
  const crawlStartEnvelope = await crawlStartResponse.json() as {
    success: boolean
    data: { id: string }
  }
  expect(crawlStartEnvelope.success).toBe(true)
  expect(crawlStartEnvelope.data.id).toMatch(/^[A-Za-z0-9_-]{1,128}$/)

  const crawlTerminalResponse = await crawlTerminalPromise
  const crawlCompletedEnvelope = await crawlTerminalResponse.json() as {
    success: boolean
    data: {
      id: string
      status: string
      completed: number
      pages: Array<{ markdown?: string | null }>
    }
  }
  expect(crawlCompletedEnvelope.success).toBe(true)
  expect(crawlCompletedEnvelope.data.id).toBe(crawlStartEnvelope.data.id)
  expect(crawlCompletedEnvelope.data.status).toBe('completed')
  expect(crawlCompletedEnvelope.data.completed).toBeGreaterThan(0)
  expect(crawlCompletedEnvelope.data.completed).toBeLessThanOrEqual(10)
  expect(crawlCompletedEnvelope.data.pages.length).toBeGreaterThan(0)
  expect(crawlCompletedEnvelope.data.pages.length).toBeLessThanOrEqual(10)
  await expect(crawlPanel.locator('.ant-tag').filter({ hasText: '已完成' })).toBeVisible()

  const crawlDownloadPromise = page.waitForEvent('download')
  await crawlPanel.getByRole('button', { name: '下载 JSON' }).click()
  const crawlDownload = await crawlDownloadPromise
  const crawlDownloadPath = await crawlDownload.path()
  expect(crawlDownloadPath).not.toBeNull()
  const crawlDownloadJson = JSON.parse(await readFile(crawlDownloadPath!, 'utf8')) as typeof crawlCompletedEnvelope
  expect(crawlDownloadJson.data.status).toBe('completed')
  expect(crawlDownloadJson.data.pages).toHaveLength(crawlCompletedEnvelope.data.pages.length)

  const firstMarkdown = crawlCompletedEnvelope.data.pages.find((item) => item.markdown)?.markdown
  const firstMarkdownIndex = crawlCompletedEnvelope.data.pages.findIndex((item) => item.markdown)
  expect(firstMarkdown).toBeTruthy()
  expect(firstMarkdownIndex).toBeGreaterThanOrEqual(0)
  await crawlPanel.getByRole('button', { name: '查看' }).nth(firstMarkdownIndex).click()
  const drawer = page.getByRole('dialog')
  await expect(drawer).toBeVisible()
  await drawer.getByRole('button', { name: '复制' }).click()
  await expect(page.getByText('Markdown 已复制', { exact: true })).toBeVisible()
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(firstMarkdown)
  await drawer.getByRole('button', { name: 'Close' }).click()

  await page.reload()
  await page.getByRole('tab', { name: /最近记录/ }).click()
  const historyPanel = page.getByRole('tabpanel', { name: /最近记录/ })
  const mapHistoryRow = historyPanel.getByRole('row')
    .filter({ hasText: '站点 Map' })
    .filter({ hasText: mapTarget })
  const crawlHistoryRow = historyPanel.getByRole('row')
    .filter({ hasText: '整站抓取' })
    .filter({ hasText: crawlTarget })
  await expect(mapHistoryRow).toHaveCount(1)
  await expect(crawlHistoryRow).toHaveCount(1)

  await mapHistoryRow.getByRole('button', { name: '重新填入' }).click()
  await expect(page.getByRole('tab', { name: /站点 Map/ })).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByRole('tabpanel', { name: /站点 Map/ })
    .getByPlaceholder('https://docs.example.com')).toHaveValue(mapTarget)

  await page.getByRole('tab', { name: /最近记录/ }).click()
  const refreshedHistoryPanel = page.getByRole('tabpanel', { name: /最近记录/ })
  const refreshedMapRow = refreshedHistoryPanel.getByRole('row')
    .filter({ hasText: '站点 Map' })
    .filter({ hasText: mapTarget })
  await refreshedMapRow.getByRole('button', { name: '删除' }).click()
  const deleteConfirmation = page.getByRole('tooltip').filter({ hasText: '删除这条记录？' })
  await deleteConfirmation.getByRole('button', { name: /删\s*除/ }).click()
  await expect(refreshedMapRow).toHaveCount(0)
  await expect(refreshedHistoryPanel.getByRole('row')
    .filter({ hasText: '整站抓取' })
    .filter({ hasText: crawlTarget })).toHaveCount(1)

  await refreshedHistoryPanel.getByRole('button', { name: '清空全部' }).click()
  const clearConfirmation = page.getByRole('tooltip').filter({ hasText: '清空全部最近记录？' })
  await clearConfirmation.getByRole('button', { name: /清\s*空/ }).click()
  await expect(refreshedHistoryPanel.getByText('还没有最近记录。成功或失败的操作摘要会保存在当前浏览器中。')).toBeVisible()
})
