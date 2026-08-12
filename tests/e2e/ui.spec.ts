import { readFile } from 'node:fs/promises'
import { expect, test } from '@playwright/test'

const targetUrl = process.env.E2E_SCRAPE_URL || 'https://example.com'

test.describe('真实 UI 验收', () => {
  test('页面打开即用、无认证入口且 1024px 不产生整页横向溢出', async ({ page }) => {
    await page.setViewportSize({ width: 1024, height: 800 })
    await page.goto('/')

    await expect(page.getByRole('heading', { name: 'Local Web Data Console' })).toBeVisible()
    await expect(page.getByRole('tab', { name: /单页抓取/ })).toBeVisible()
    await expect(page.getByRole('tab', { name: /站点 Map/ })).toBeVisible()
    await expect(page.getByRole('tab', { name: /整站抓取/ })).toBeVisible()
    await expect(page.getByRole('tab', { name: /最近记录/ })).toBeVisible()
    await expect(page.getByText('Backend 可用', { exact: true })).toBeVisible()
    await expect(page.getByText('Firecrawl 可用', { exact: true })).toBeVisible()

    const bodyText = await page.locator('body').innerText()
    expect(bodyText).not.toMatch(/登录|注册|用户管理|角色管理|权限管理|API Key 管理/)

    const hasPageOverflow = await page.evaluate(
      () => document.documentElement.scrollWidth > window.innerWidth,
    )
    expect(hasPageOverflow).toBe(false)
  })

  test('通过页面提交真实 Scrape，显示结果且最近记录只保存摘要', async ({ page }) => {
    await page.goto('/')
    await expect(page.getByText('Firecrawl 可用', { exact: true })).toBeVisible()
    await page.context().grantPermissions(['clipboard-read', 'clipboard-write'], {
      origin: new URL(page.url()).origin,
    })

    await page.getByLabel('网页 URL').fill(targetUrl)
    const responsePromise = page.waitForResponse((response) => {
      const url = new URL(response.url())
      return url.pathname === '/api/scrape' && response.request().method() === 'POST'
    })
    await page.getByRole('button', { name: '开始抓取' }).click()

    const response = await responsePromise
    expect(response.ok()).toBe(true)
    const envelope = await response.json() as {
      success: boolean
      data?: {
        markdown?: string | null
        metadata?: { sourceUrl?: string }
      }
    }
    expect(envelope.success).toBe(true)
    expect(envelope.data?.markdown?.length).toBeGreaterThan(0)
    const markdown = envelope.data?.markdown || ''

    await page.getByRole('button', { name: '复制 Markdown' }).click()
    await expect(page.getByText('Markdown 已复制', { exact: true })).toBeVisible()
    expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(markdown)

    const markdownDownloadPromise = page.waitForEvent('download')
    await page.getByRole('button', { name: '下载 MD' }).click()
    const markdownDownload = await markdownDownloadPromise
    const markdownDownloadPath = await markdownDownload.path()
    expect(markdownDownloadPath).not.toBeNull()
    expect(await readFile(markdownDownloadPath!, 'utf8')).toBe(markdown)

    const jsonDownloadPromise = page.waitForEvent('download')
    await page.getByRole('button', { name: '下载 JSON' }).click()
    const jsonDownload = await jsonDownloadPromise
    const jsonDownloadPath = await jsonDownload.path()
    expect(jsonDownloadPath).not.toBeNull()
    const downloadedEnvelope = JSON.parse(await readFile(jsonDownloadPath!, 'utf8')) as typeof envelope
    expect(downloadedEnvelope.success).toBe(true)
    expect(downloadedEnvelope.data?.markdown).toBe(markdown)
    expect(downloadedEnvelope.data?.metadata?.sourceUrl).toBeTruthy()

    const rawHistory = await page.evaluate(() =>
      window.localStorage.getItem('crawler-console.recent-records.v1'),
    )
    expect(rawHistory).toBeTruthy()
    expect(rawHistory!.length).toBeLessThan(32_000)

    const records = JSON.parse(rawHistory!) as Array<Record<string, unknown>>
    expect(records.length).toBeGreaterThan(0)
    expect(records[0]).toMatchObject({ type: 'scrape', status: 'success' })
    for (const record of records) {
      expect(record).not.toHaveProperty('markdown')
      expect(record).not.toHaveProperty('html')
      expect(record).not.toHaveProperty('data')
      expect(record).not.toHaveProperty('result')
    }
  })
})
