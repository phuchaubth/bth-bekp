import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { App } from 'antd'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { dictationFeatureKey } from '../../api/features'
import { checkDictation, insertDictatedText, isDictationField, type SpeechRecognizer } from './dictation'
import { DictationButton } from './DictationButton'

/** Bộ nhận giọng nói giả của trình duyệt: test tự phát "kết quả" và "lỗi". */
class FakeRecognizer implements SpeechRecognizer {
  static last: FakeRecognizer | null = null
  static starts = 0
  lang = ''
  continuous = true
  interimResults = true
  onresult: SpeechRecognizer['onresult'] = null
  onerror: SpeechRecognizer['onerror'] = null
  onend: SpeechRecognizer['onend'] = null
  constructor() {
    FakeRecognizer.last = this
  }
  start() {
    FakeRecognizer.starts++
  }
  stop() {
    this.onend?.()
  }
  abort() {}
  say(text: string) {
    this.onresult?.({ resultIndex: 0, results: [Object.assign([{ transcript: text }], { isFinal: true })] })
  }
}

function setMicrophones(kinds: string[]) {
  const listeners = new Set<() => void>()
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: {
      enumerateDevices: async () => kinds.map((kind) => ({ kind })),
      addEventListener: (_: string, fn: () => void) => listeners.add(fn),
      removeEventListener: (_: string, fn: () => void) => listeners.delete(fn),
    },
  })
  return { change: () => listeners.forEach((fn) => fn()) }
}

function Form() {
  const [note, setNote] = useState('Đã khám')
  return (
    <>
      <label>
        Ghi chú
        <textarea value={note} onChange={(e) => setNote(e.target.value)} maxLength={40} />
      </label>
      <label>
        Mật khẩu
        <input type="password" />
      </label>
      <output data-testid="state">{note}</output>
    </>
  )
}

function renderForm(enabled: boolean) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })
  client.setQueryData(dictationFeatureKey, { enabled })
  return render(
    <QueryClientProvider client={client}>
      <App>
        <Form />
        <DictationButton />
      </App>
    </QueryClientProvider>,
  )
}

describe('Nhập liệu bằng giọng nói (quyết định 136)', () => {
  beforeEach(() => {
    FakeRecognizer.last = null
    FakeRecognizer.starts = 0
    Object.defineProperty(window, 'webkitSpeechRecognition', { configurable: true, writable: true, value: FakeRecognizer })
    setMicrophones(['audioinput'])
  })
  afterEach(() => {
    vi.restoreAllMocks()
    Reflect.deleteProperty(window, 'webkitSpeechRecognition')
    Reflect.deleteProperty(navigator, 'mediaDevices')
    Reflect.deleteProperty(document, 'featurePolicy')
  })

  it('quản trị chưa bật: không có nút micro', async () => {
    const user = userEvent.setup()
    renderForm(false)
    await user.click(screen.getByLabelText('Ghi chú'))
    expect(screen.queryByRole('button', { name: /giọng nói/ })).not.toBeInTheDocument()
  })

  it('có micro: nút hiện khi con trỏ ở ô nhập chữ, đọc tiếng Việt điền vào ô, bấm lần nữa thì dừng', async () => {
    const user = userEvent.setup()
    renderForm(true)
    expect(screen.queryByRole('button', { name: /giọng nói/ })).not.toBeInTheDocument()

    await user.click(screen.getByLabelText('Mật khẩu'))
    expect(screen.queryByRole('button', { name: /giọng nói/ })).not.toBeInTheDocument()

    const field = screen.getByLabelText('Ghi chú')
    await user.click(field)
    const button = await screen.findByRole('button', { name: 'Nhập bằng giọng nói (tiếng Việt)' })
    expect(button).toBeEnabled()
    // Bấm nút không làm ô mất con trỏ.
    expect(fireEvent.pointerDown(button)).toBe(false)
    fireEvent.click(button)
    expect(FakeRecognizer.last?.lang).toBe('vi-VN')
    expect(screen.getByRole('button', { name: 'Dừng nhập bằng giọng nói' })).toHaveAttribute('aria-pressed', 'true')

    act(() => FakeRecognizer.last!.say(' ngưng thuốc '))
    expect(screen.getByTestId('state')).toHaveTextContent('Đã khám ngưng thuốc')
    // Hết một câu thì nghe tiếp; lời đọc dài hơn giới hạn của ô thì cắt.
    act(() => FakeRecognizer.last!.onend?.())
    expect(FakeRecognizer.starts).toBe(2)
    act(() => FakeRecognizer.last!.say('làm lại xét nghiệm kali sau một giờ nữa'))
    expect((field as HTMLTextAreaElement).value).toHaveLength(40)

    fireEvent.click(screen.getByRole('button', { name: 'Dừng nhập bằng giọng nói' }))
    expect(await screen.findByRole('button', { name: 'Nhập bằng giọng nói (tiếng Việt)' })).toBeInTheDocument()
    expect(FakeRecognizer.starts).toBe(2)
  })

  it('máy không có micro: nút bị khóa kèm lý do; cắm micro thì dùng được', async () => {
    const user = userEvent.setup()
    const devices = setMicrophones(['videoinput'])
    renderForm(true)
    await user.click(screen.getByLabelText('Ghi chú'))
    const button = await screen.findByRole('button', { name: /không dùng được: Không tìm thấy micro trên máy này/ })
    expect(button).toBeDisabled()

    setMicrophones(['audioinput'])
    act(() => devices.change())
    await waitFor(() => expect(screen.getByRole('button', { name: 'Nhập bằng giọng nói (tiếng Việt)' })).toBeEnabled())
  })

  it('trình duyệt chặn quyền micro lúc bấm: nút chuyển sang khóa kèm cách mở lại', async () => {
    const user = userEvent.setup()
    renderForm(true)
    await user.click(screen.getByLabelText('Ghi chú'))
    fireEvent.click(await screen.findByRole('button', { name: 'Nhập bằng giọng nói (tiếng Việt)' }))
    act(() => {
      FakeRecognizer.last!.onerror?.({ error: 'not-allowed' })
      FakeRecognizer.last!.onend?.()
    })
    expect(await screen.findByRole('button', { name: /không dùng được: Trình duyệt đang chặn micro/ })).toBeDisabled()
    expect(FakeRecognizer.starts).toBe(1)
  })

  it('tự kiểm tra: trình duyệt không hỗ trợ, máy chủ chặn micro, quyền bị từ chối', async () => {
    Object.defineProperty(document, 'featurePolicy', { configurable: true, value: { allowsFeature: () => false } })
    expect(await checkDictation()).toBe('policy')
    Reflect.deleteProperty(document, 'featurePolicy')

    Object.defineProperty(navigator, 'permissions', { configurable: true, value: { query: async () => ({ state: 'denied' }) } })
    expect(await checkDictation()).toBe('denied')
    Reflect.deleteProperty(navigator, 'permissions')

    expect(await checkDictation()).toBe('ready')
    Reflect.deleteProperty(window, 'webkitSpeechRecognition')
    expect(await checkDictation()).toBe('unsupported')
  })

  it('chỉ đọc vào ô nhập chữ tự do; chèn đúng vị trí con trỏ', () => {
    document.body.innerHTML =
      '<input id="a" /><input id="b" type="number" /><input id="c" readonly /><div class="ant-select"><input id="d" /></div>' +
      '<input id="e" inputmode="numeric" /><input id="f" role="combobox" /><textarea id="g"></textarea><input id="h" type="search" />'
    const ok = (id: string) => isDictationField(document.getElementById(id))
    expect(['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h'].filter(ok)).toEqual(['a', 'g', 'h'])

    const input = document.getElementById('a') as HTMLInputElement
    input.value = 'Người bệnh ổn.'
    input.setSelectionRange(11, 11)
    insertDictatedText(input, 'đã')
    expect(input.value).toBe('Người bệnh đã ổn.')
    document.body.innerHTML = ''
  })
})
