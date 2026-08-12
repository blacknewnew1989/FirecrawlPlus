export function validateHttpUrl(value: string): string | undefined {
  const trimmed = value.trim()
  if (!trimmed) return '请输入网址。'
  if (trimmed.length > 2048) return '网址不能超过 2048 个字符。'

  try {
    const url = new URL(trimmed)
    if (url.protocol !== 'http:' && url.protocol !== 'https:') {
      return '仅支持 http:// 或 https:// 网址。'
    }
    if (url.username || url.password) return '网址中不能包含用户名或密码。'
    if (!url.hostname) return '请输入完整的网址。'
  } catch {
    return '网址格式不正确，请输入完整的 http:// 或 https:// 地址。'
  }

  return undefined
}

export function safeExternalUrl(value: string): string | undefined {
  try {
    const url = new URL(value)
    return url.protocol === 'http:' || url.protocol === 'https:' ? value : undefined
  } catch {
    return undefined
  }
}

export function splitPathRules(value?: string): string[] {
  return (value ?? '')
    .split('\n')
    .map((item) => item.trim())
    .filter(Boolean)
}

export function validatePathRules(value?: string): string | undefined {
  const rules = splitPathRules(value)
  if (rules.length > 20) return '最多填写 20 条规则。'
  if (rules.some((item) => item.length > 200)) return '每条规则不能超过 200 个字符。'
  return undefined
}
