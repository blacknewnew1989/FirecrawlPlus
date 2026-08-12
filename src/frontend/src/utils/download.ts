const INVALID_FILENAME_CHARACTERS = /[<>:"/\\|?*]/g

export function sanitizeFilename(value: string, fallback = 'crawler-result'): string {
  const normalized = Array.from(value.normalize('NFKC'), (character) =>
    character.charCodeAt(0) <= 31 ? '-' : character,
  ).join('')
  const sanitized = normalized
    .replace(INVALID_FILENAME_CHARACTERS, '-')
    .replace(/\s+/g, '-')
    .replace(/-+/g, '-')
    .replace(/^[.\s-]+|[.\s-]+$/g, '')
    .slice(0, 100)

  return sanitized || fallback
}

export function downloadText(filename: string, content: string, mimeType: string) {
  const blob = new Blob([content], { type: `${mimeType};charset=utf-8` })
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = sanitizeFilename(filename)
  anchor.style.display = 'none'
  document.body.append(anchor)
  anchor.click()
  anchor.remove()
  URL.revokeObjectURL(url)
}

export function downloadJson(filename: string, value: unknown) {
  downloadText(filename, JSON.stringify(value, null, 2), 'application/json')
}
