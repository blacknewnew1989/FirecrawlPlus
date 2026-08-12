import type { ReactNode } from 'react'
import { act } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import { afterEach, beforeEach, vi } from 'vitest'
import { ApiClientError } from '../../api/client'
import type { CrawlStatus, CrawlStatusData } from '../../api/types'
import type { RefillRequest } from '../../uiTypes'
import { CrawlPanel } from './CrawlPanel'

const apiMocks = vi.hoisted(() => ({
  getCrawlStatus: vi.fn(),
  startCrawl: vi.fn(),
}))

vi.mock('../../api/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../api/client')>()
  return {
    ...actual,
    getCrawlStatus: apiMocks.getCrawlStatus,
    startCrawl: apiMocks.startCrawl,
  }
})

vi.mock('@ant-design/icons', () => {
  const Icon = () => null
  return {
    CopyOutlined: Icon,
    DownloadOutlined: Icon,
    EyeOutlined: Icon,
    ReloadOutlined: Icon,
    SendOutlined: Icon,
  }
})

vi.mock('antd', async () => {
  const React = await import('react')
  type BoxProps = { children?: ReactNode }

  const Box = ({ children }: BoxProps) => React.createElement('div', null, children)
  const Text = ({ children }: BoxProps) => React.createElement('span', null, children)
  const Button = ({
    children,
    disabled,
    onClick,
  }: BoxProps & { disabled?: boolean; onClick?: () => void }) =>
    React.createElement('button', { disabled, onClick, type: 'button' }, children)
  const Alert = ({
    description,
    message,
  }: { description?: ReactNode; message?: ReactNode }) =>
    React.createElement(
      'section',
      { role: 'alert' },
      React.createElement('h2', null, message),
      description,
    )
  const Card = ({
    children,
    extra,
    title,
  }: BoxProps & { extra?: ReactNode; title?: ReactNode }) =>
    React.createElement('section', null, title, extra, children)
  const Collapse = ({ items }: { items?: Array<{ children?: ReactNode }> }) =>
    React.createElement('div', null, items?.map((item) => item.children))
  const Drawer = ({ children, open }: BoxProps & { open?: boolean }) =>
    open ? React.createElement('aside', null, children) : null
  const Empty = ({ description }: { description?: ReactNode }) =>
    React.createElement('div', null, description)
  const FormComponent = ({ children }: BoxProps) =>
    React.createElement('form', null, children)
  const formInstance = {
    setFieldsValue: () => undefined,
    submit: () => undefined,
  }
  const Form = Object.assign(FormComponent, {
    Item: Box,
    useForm: () => [formInstance],
  })
  const Input = Object.assign(
    () => React.createElement('input'),
    { TextArea: () => React.createElement('textarea') },
  )
  const Descriptions = Object.assign(Box, { Item: Box })
  const Typography = { Text }

  return {
    Alert,
    Button,
    Card,
    Collapse,
    Descriptions,
    Drawer,
    Empty,
    Form,
    Input,
    InputNumber: () => React.createElement('input', { type: 'number' }),
    Progress: Box,
    Skeleton: Box,
    Space: Box,
    Statistic: ({ title, value }: { title?: ReactNode; value?: ReactNode }) =>
      React.createElement('div', null, title, value),
    Switch: () => React.createElement('input', { type: 'checkbox' }),
    Table: Box,
    Tag: Box,
    Tooltip: Box,
    Typography,
    message: {
      useMessage: () => [
        { error: () => undefined, success: () => undefined },
        null,
      ],
    },
  }
})

vi.mock('../../components/MarkdownView', () => ({
  MarkdownView: ({ markdown }: { markdown: string }) => <div>{markdown}</div>,
}))

const mounted: Array<{ container: HTMLDivElement; root: Root }> = []

function refillRequest(): RefillRequest {
  return {
    token: 1,
    record: {
      id: 'history-1',
      type: 'crawl',
      url: 'https://example.com',
      createdAt: '2026-08-12T00:00:00.000Z',
      status: 'success',
      jobId: 'job-1',
    },
  }
}

function crawlStatus(status: CrawlStatus): CrawlStatusData {
  return {
    id: 'job-1',
    status,
    total: status === 'queued' ? 0 : 1,
    completed: status === 'completed' ? 1 : 0,
    next: null,
    pages: [],
  }
}

function pollingError() {
  return new ApiClientError(
    {
      code: 'BACKEND_UNAVAILABLE',
      message: 'Backend 当前不可用，请检查服务状态后重试。',
      traceId: 'trace-poll-1',
    },
    503,
  )
}

async function flushMicrotasks() {
  await Promise.resolve()
  await Promise.resolve()
}

async function renderPanel() {
  const container = document.createElement('div')
  document.body.append(container)
  const root = createRoot(container)
  mounted.push({ container, root })

  await act(async () => {
    root.render(
      <CrawlPanel
        refill={refillRequest()}
        onAddHistory={() => undefined}
        onUpdateHistory={() => undefined}
      />,
    )
    await flushMicrotasks()
  })

  return container
}

async function advancePoll() {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(2_000)
    await flushMicrotasks()
  })
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.clearAllMocks()
  Object.defineProperty(document, 'hidden', {
    configurable: true,
    value: false,
  })
})

afterEach(async () => {
  for (const item of mounted.splice(0)) {
    await act(async () => item.root.unmount())
    item.container.remove()
  }
  vi.useRealTimers()
})

describe('CrawlPanel polling', () => {
  it('shows the complete diagnostic and creates no more work after three failures', async () => {
    apiMocks.getCrawlStatus.mockRejectedValue(pollingError())
    const container = await renderPanel()

    expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(1)
    await advancePoll()
    await advancePoll()

    expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(3)
    expect(container.textContent).toContain('Backend 当前不可用')
    expect(container.textContent).toContain('Backend 当前不可用，请检查服务状态后重试。')
    expect(container.textContent).toContain('Trace ID：trace-poll-1')
    expect(container.textContent).toContain('重试次数：3/3，自动查询已暂停。')
    expect(container.textContent).toContain('继续查询')
    expect(vi.getTimerCount()).toBe(0)

    await act(async () => vi.advanceTimersByTimeAsync(30_000))
    expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(3)
  })

  it('continues immediately, resets the count, and resumes automatic polling', async () => {
    apiMocks.getCrawlStatus.mockRejectedValue(pollingError())
    const container = await renderPanel()
    await advancePoll()
    await advancePoll()
    apiMocks.getCrawlStatus.mockResolvedValueOnce(crawlStatus('queued'))

    const continueButton = [...container.querySelectorAll('button')].find(
      (button) => button.textContent === '继续查询',
    )
    expect(continueButton).toBeDefined()

    await act(async () => {
      continueButton?.dispatchEvent(new MouseEvent('click', { bubbles: true }))
      await flushMicrotasks()
    })

    expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(4)
    expect(container.textContent).not.toContain('trace-poll-1')
    expect(vi.getTimerCount()).toBe(1)

    await advancePoll()
    expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(5)
    expect(container.textContent).toContain('重试次数：1/3，正在自动重试。')
  })

  it('clears failures after a successful query and restarts counting from one', async () => {
    apiMocks.getCrawlStatus
      .mockRejectedValueOnce(pollingError())
      .mockRejectedValueOnce(pollingError())
      .mockResolvedValueOnce(crawlStatus('queued'))
      .mockRejectedValueOnce(pollingError())
    const container = await renderPanel()

    await advancePoll()
    expect(container.textContent).toContain('重试次数：2/3')
    await advancePoll()
    expect(container.textContent).not.toContain('trace-poll-1')
    await advancePoll()

    expect(container.textContent).toContain('重试次数：1/3，正在自动重试。')
  })

  it.each<CrawlStatus>(['completed', 'failed', 'cancelled'])(
    'does not schedule another query for the %s terminal state',
    async (terminalStatus) => {
      apiMocks.getCrawlStatus.mockResolvedValue(crawlStatus(terminalStatus))
      await renderPanel()

      expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(1)
      expect(vi.getTimerCount()).toBe(0)
      await act(async () => vi.advanceTimersByTimeAsync(30_000))
      expect(apiMocks.getCrawlStatus).toHaveBeenCalledTimes(1)
    },
  )
})
