import { afterEach, vi } from 'vitest'
import { ApiClientError, getHealth, toUserFacingError } from './client'

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('toUserFacingError', () => {
  it('keeps a readable API message and trace id', () => {
    const error = new ApiClientError(
      {
        code: 'URL_NOT_ALLOWED',
        message: '该地址指向本机或私有网络，当前配置不允许抓取。',
        traceId: 'trace-example',
      },
      403,
    )

    expect(toUserFacingError(error)).toEqual({
      title: '该网址不可抓取',
      message: '该地址指向本机或私有网络，当前配置不允许抓取。',
      traceId: 'trace-example',
    })
  })

  it('turns fetch network errors into backend guidance', () => {
    expect(toUserFacingError(new TypeError('Failed to fetch'))).toEqual({
      title: 'Backend 无法连接',
      message: 'Backend 未启动或网络连接中断，请确认服务状态后重试。',
    })
  })

  it('maps the backend unavailable envelope to explicit guidance', () => {
    const error = new ApiClientError(
      {
        code: 'BACKEND_UNAVAILABLE',
        message: 'Backend 当前不可用，请检查服务状态后重试。',
        traceId: 'nginx-request-id',
      },
      503,
    )

    expect(toUserFacingError(error)).toEqual({
      title: 'Backend 当前不可用',
      message: 'Backend 当前不可用，请检查服务状态后重试。',
      traceId: 'nginx-request-id',
    })
  })

  it('treats an nginx 5xx HTML response as backend unavailability', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response('<html>Bad Gateway</html>', {
          status: 502,
          headers: { 'Content-Type': 'text/html' },
        }),
      ),
    )

    await expect(getHealth()).rejects.toBeInstanceOf(TypeError)
  })
})
