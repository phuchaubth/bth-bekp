import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { StrictMode, useState } from 'react'
import { createPortal } from 'react-dom'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { useSmallWindow } from './smallWindow'

/** Cửa sổ nhỏ giả: iframe cùng nguồn; đóng thì báo `pagehide` ngay sau đó, như trình duyệt thật. */
function fakeWindow() {
  const frame = document.createElement('iframe')
  document.body.append(frame)
  const win = frame.contentWindow!
  const pagehide = new Event('pagehide')
  let closed = false
  Object.defineProperty(win, 'closed', { configurable: true, get: () => closed })
  win.focus = vi.fn()
  win.close = vi.fn(() => {
    closed = true
    queueMicrotask(() => win.dispatchEvent(pagehide))
  })
  return win
}

const requestWindow = vi.fn<(size: { width: number; height: number }) => Promise<Window>>()
const openedWindow = (index = 0): Promise<Window> => requestWindow.mock.results[index].value

function Demo() {
  const small = useSmallWindow('Chép thông tin phiếu', 400, 640)
  const [copied, setCopied] = useState(0)
  const panel = (
    <button type="button" onClick={() => setCopied(copied + 1)}>
      đã chép {copied}
    </button>
  )
  return (
    <>
      {small.supported && (
        <button type="button" onClick={() => void small.open()}>
          Cửa sổ nhỏ
        </button>
      )}
      <button type="button" onClick={small.close}>
        Đưa về trang
      </button>
      <output>
        {small.window ? 'mở' : 'đóng'}
        {small.refused && ', bị từ chối'}
      </output>
      {small.window ? createPortal(panel, small.window.document.body) : panel}
    </>
  )
}

const status = () => screen.getByRole('status').textContent
const open = () => userEvent.click(screen.getByRole('button', { name: 'Cửa sổ nhỏ' }))

function addStyle(css: string) {
  const style = document.createElement('style')
  style.textContent = css
  document.head.append(style)
  return style.sheet!
}

beforeEach(() => {
  document.documentElement.lang = 'vi'
  vi.spyOn(window.screen, 'availHeight', 'get').mockReturnValue(1040)
  requestWindow.mockReset().mockImplementation(async () => fakeWindow())
  Object.defineProperty(window, 'documentPictureInPicture', { configurable: true, value: { requestWindow } })
})

afterEach(() => {
  vi.restoreAllMocks()
  document.querySelectorAll('iframe, style').forEach((node) => node.remove())
  Reflect.deleteProperty(window, 'documentPictureInPicture')
})

test('trình duyệt không có cửa sổ nhỏ (điện thoại, Safari, trang http) thì không hiện nút', () => {
  Reflect.deleteProperty(window, 'documentPictureInPicture')
  render(<Demo />)
  expect(screen.queryByRole('button', { name: 'Cửa sổ nhỏ' })).toBeNull()
})

test('mở một cửa sổ, có định dạng của trang, bấm trong đó đổi được trạng thái của trang', async () => {
  addStyle('.copy-panel { color: red }')
  render(
    <StrictMode>
      <Demo />
    </StrictMode>,
  )
  await open()
  expect(requestWindow).toHaveBeenCalledExactlyOnceWith({ width: 400, height: 640 })
  const win = await openedWindow()
  expect(status()).toBe('mở')
  expect(win.document.documentElement.lang).toBe('vi')
  expect(win.document.head.textContent).toContain('.copy-panel')
  await userEvent.click(win.document.querySelector('button')!)
  expect(win.document.body.textContent).toBe('đã chép 1')
  expect(win.close).not.toHaveBeenCalled()
})

test('người dùng đóng cửa sổ: khung về lại trang, còn nguyên trạng thái, mở lại được', async () => {
  render(<Demo />)
  await open()
  const win = await openedWindow()
  await userEvent.click(win.document.querySelector('button')!)
  await act(async () => win.close())
  expect(status()).toBe('đóng')
  expect(screen.getByRole('button', { name: 'đã chép 1' })).toBeVisible()
  await open()
  expect(status()).toBe('mở')
})

test('đưa về trang, rời trang đều đóng cửa sổ', async () => {
  const view = render(<Demo />)
  await open()
  await userEvent.click(screen.getByRole('button', { name: 'Đưa về trang' }))
  expect((await openedWindow()).close).toHaveBeenCalledOnce()
  expect(status()).toBe('đóng')
  await open()
  view.unmount()
  expect((await openedWindow(1)).close).toHaveBeenCalledOnce()
})

test('đang mở mà gọi mở nữa thì đưa cửa sổ đó lên', async () => {
  render(<Demo />)
  await open()
  await open()
  expect(requestWindow).toHaveBeenCalledOnce()
  expect((await openedWindow()).focus).toHaveBeenCalledOnce()
})

test('rời trang trong lúc trình duyệt đang mở cửa sổ: đóng ngay cửa sổ vừa mở', async () => {
  let give!: (win: Window) => void
  requestWindow.mockImplementation(() => new Promise((resolve) => (give = resolve)))
  const view = render(<Demo />)
  await open()
  view.unmount()
  const win = fakeWindow()
  await act(async () => give(win))
  expect(win.close).toHaveBeenCalledOnce()
})

test('cửa sổ cũ báo đóng sau khi cửa sổ mới đã mở: không làm mất cửa sổ mới', async () => {
  render(<Demo />)
  await open()
  const first = await openedWindow()
  Object.defineProperty(first, 'closed', { get: () => true })
  await open()
  await act(async () => {
    first.dispatchEvent(new Event('pagehide'))
  })
  expect(status()).toBe('mở')
  expect((await openedWindow(1)).document.body.textContent).toBe('đã chép 0')
})

test('trình duyệt từ chối: báo, khung vẫn ở trang, bấm lại thì mở được', async () => {
  requestWindow.mockRejectedValueOnce(new DOMException('cần thao tác của người dùng', 'NotAllowedError'))
  render(<Demo />)
  await open()
  expect(status()).toBe('đóng, bị từ chối')
  expect(screen.getByRole('button', { name: 'đã chép 0' })).toBeVisible()
  await open()
  expect(status()).toBe('mở')
})

test('bảng định dạng không đọc được (tiện ích của trình duyệt chèn vào) thì bỏ qua, cửa sổ vẫn có khung', async () => {
  vi.spyOn(addStyle(''), 'cssRules', 'get').mockImplementation(() => {
    throw new DOMException('khác nguồn', 'SecurityError')
  })
  addStyle('.copy-panel { color: red }')
  render(<Demo />)
  await open()
  const win = await openedWindow()
  expect(status()).toBe('mở')
  expect(win.document.head.textContent).toContain('.copy-panel')
  expect(win.document.body.textContent).toBe('đã chép 0')
})

test('màn hình thấp thì xin cửa sổ thấp hơn: xin quá 80% chiều cao màn hình là bị thu nhỏ cả chiều rộng', async () => {
  vi.spyOn(window.screen, 'availHeight', 'get').mockReturnValue(614)
  render(<Demo />)
  await open()
  expect(requestWindow).toHaveBeenCalledWith({ width: 400, height: 451 })
})
