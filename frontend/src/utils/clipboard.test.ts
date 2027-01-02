import { afterEach, describe, expect, it, vi } from 'vitest'
import { copyContent, excelRow } from './clipboard'

/** jsdom không có execCommand: giả đúng việc trình duyệt làm, là bắn sự kiện copy rồi giữ lại những gì được ghi vào. */
function fakeCopyCommand(doc: Document) {
  const written: Record<string, string> = {}
  doc.execCommand = vi.fn((command: string) => {
    const event = new Event(command, { bubbles: true, cancelable: true })
    Object.assign(event, { clipboardData: { setData: (type: string, value: string) => void (written[type] = value) } })
    return !doc.body.dispatchEvent(event)
  })
  return written
}

const cellsOf = (html: string) => [...new DOMParser().parseFromString(html, 'text/html').querySelectorAll('td')]

afterEach(() => {
  Reflect.deleteProperty(document, 'execCommand')
  vi.unstubAllGlobals()
  document.body.replaceChildren()
})

describe('excelRow', () => {
  it('giữ số 0 đầu dạng chữ và giữ ô trống để thẳng cột', () => {
    const row = excelRow(['NGUYỄN VĂN THỬ', '001085000123', '', '0900000555', ''])
    expect(row.text).toBe('NGUYỄN VĂN THỬ\t001085000123\t\t0900000555\t')
    const cells = cellsOf(row.html!)
    expect(cells.map((cell) => cell.textContent)).toEqual(['NGUYỄN VĂN THỬ', '001085000123', '', '0900000555', ''])
    for (const cell of cells) {
      expect(cell.getAttribute('style')).toContain(`mso-number-format:'\\@'`)
      expect(cell.getAttribute('sdnum')).toBe('0;0;@')
    }
  })

  it('xuống dòng, tab trong một giá trị không làm vỡ hàng; ký tự đặc biệt không thành thẻ', () => {
    const row = excelRow(['Số 5 <b>"Thử"</b> &amp;\r\nPhường\tGiả Lập', '=1+1'])
    expect(row.text).toBe('Số 5 <b>"Thử"</b> &amp; Phường Giả Lập\t=1+1')
    expect(cellsOf(row.html!).map((cell) => cell.textContent)).toEqual(['Số 5 <b>"Thử"</b> &amp; Phường Giả Lập', '=1+1'])
  })
})

describe('copyContent', () => {
  it('ghi cả chữ và bảng qua sự kiện copy, chỗ nghe Ctrl+C của trang không chạy theo', async () => {
    const written = fakeCopyCommand(document)
    const other = vi.fn()
    document.addEventListener('copy', other)
    await expect(copyContent(document, { text: 'a\tb', html: '<table></table>' })).resolves.toBe(true)
    document.removeEventListener('copy', other)
    expect(written).toEqual({ 'text/plain': 'a\tb', 'text/html': '<table></table>' })
    expect(other).not.toHaveBeenCalled()
  })

  it('chỉ có chữ thì không ghi dạng bảng; xong thì không còn nghe sự kiện copy', async () => {
    const written = fakeCopyCommand(document)
    await expect(copyContent(document, { text: '001085000123' })).resolves.toBe(true)
    expect(written).toEqual({ 'text/plain': '001085000123' })
    const later = new Event('copy', { bubbles: true, cancelable: true })
    document.body.dispatchEvent(later)
    expect(later.defaultPrevented).toBe(false)
  })

  it('dùng trang của cửa sổ nhỏ, không dùng trang chính', async () => {
    const frame = document.body.appendChild(document.createElement('iframe'))
    const main = fakeCopyCommand(document)
    const small = fakeCopyCommand(frame.contentDocument!)
    await expect(copyContent(frame.contentDocument!, { text: 'x' })).resolves.toBe(true)
    expect(small).toEqual({ 'text/plain': 'x' })
    expect(main).toEqual({})
  })

  it('không bắn được sự kiện copy thì ghi bằng navigator.clipboard', async () => {
    const write = vi.fn(() => Promise.resolve())
    const writeText = vi.fn(() => Promise.resolve())
    vi.stubGlobal('ClipboardItem', function ClipboardItem(items: Record<string, Blob>) {
      return { items }
    })
    vi.stubGlobal('navigator', { clipboard: { write, writeText } })
    await expect(copyContent(document, { text: 'a', html: '<table></table>' })).resolves.toBe(true)
    const [[[item]]] = write.mock.calls as unknown as [[[{ items: Record<string, Blob> }]]]
    expect(Object.keys(item.items)).toEqual(['text/plain', 'text/html'])
    await expect(copyContent(document, { text: 'b' })).resolves.toBe(true)
    expect(writeText).toHaveBeenCalledExactlyOnceWith('b')
  })

  it.each([
    { browser: 'nói chép được mà không bắn sự kiện copy', fires: false, says: true },
    { browser: 'bắn sự kiện copy mà nói không chép được', fires: true, says: false },
  ])('trình duyệt $browser thì ghi lại bằng navigator.clipboard', async ({ fires, says }) => {
    fakeCopyCommand(document)
    const fire = document.execCommand
    document.execCommand = (command) => {
      if (fires) {
        fire(command)
      }
      return says
    }
    const writeText = vi.fn(() => Promise.resolve())
    vi.stubGlobal('navigator', { clipboard: { writeText } })
    await expect(copyContent(document, { text: 'b' })).resolves.toBe(true)
    expect(writeText).toHaveBeenCalledExactlyOnceWith('b')
  })

  it('không có cú bấm nào vừa rồi thì báo không được ngay, không để trình duyệt hỏi quyền rồi treo', async () => {
    const writeText = vi.fn(() => new Promise<void>(() => {}))
    vi.stubGlobal('navigator', { clipboard: { writeText }, userActivation: { isActive: false } })
    await expect(copyContent(document, { text: 'b' })).resolves.toBe(false)
    expect(writeText).not.toHaveBeenCalled()
  })

  it('không cách nào được thì trả về false, không báo đã chép', async () => {
    vi.stubGlobal('navigator', { clipboard: { writeText: () => Promise.reject(new DOMException('x', 'NotAllowedError')) } })
    await expect(copyContent(document, { text: 'b' })).resolves.toBe(false)
    vi.stubGlobal('navigator', {})
    await expect(copyContent(document, { text: 'b', html: '<table></table>' })).resolves.toBe(false)
  })
})
