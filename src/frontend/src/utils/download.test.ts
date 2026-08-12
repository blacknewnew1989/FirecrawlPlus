import { sanitizeFilename } from './download'

describe('sanitizeFilename', () => {
  it('removes path separators and reserved characters', () => {
    expect(sanitizeFilename('  report: a/b\\c?*.md  ')).toBe('report-a-b-c-.md')
  })

  it('uses a fallback when nothing safe remains', () => {
    expect(sanitizeFilename('...---', 'result')).toBe('result')
  })
})
