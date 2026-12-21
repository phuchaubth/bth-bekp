import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  CAPTURE_TIMEOUT_MS,
  captureFailure,
  captureFingerprint,
  checkFingerprintGate,
  getHelperStatus,
  HelperError,
  helperPermissionGranted,
  isWindowsDesktop,
  STATUS_TIMEOUT_MS,
} from './fingerprintHelper'
import { FINGERPRINT_HELPER_ORIGIN } from './fingerprintOrigin'

// Chuỗi nhận dạng trình duyệt mẫu (máy giả lập).
const WINDOWS = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36'
const ANDROID_TABLET = 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36'
const IPAD = 'Mozilla/5.0 (iPad; CPU OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1'
const MAC_DESKTOP = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36'
const LINUX_DESKTOP = 'Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36'

/** Ảnh PNG giả lập (chỉ cần đúng 8 byte đầu của file PNG và là Base64 hợp lệ). */
const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAE='

/** Base64 của 8 byte đầu mọi file PNG. */
const PNG_PREFIX = 'iVBORw0KGgo'

/** Ảnh tối đa 512 KB như máy chủ nhận, tính theo độ dài Base64 (699 052 ký tự). */
const MAX_IMAGE_BASE64 = Math.ceil((512 * 1024) / 3) * 4

/** Ảnh Base64 hợp lệ (đầu PNG, chỉ chữ Base64, độ dài chia hết cho 4) dài đúng `length` ký tự. */
const pngOfLength = (length: number) => PNG_PREFIX + 'A'.repeat(length - PNG_PREFIX.length)

const READY = {
  contract: 1,
  helperVersion: '1.0.0',
  ready: true,
  busy: false,
  reader: { model: 'Máy đọc giả lập', width: 300, height: 400, dpi: 500 },
  problem: null,
}

const reply = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

/** fetch giả lập: ghi lại mọi lần gọi (địa chỉ và tùy chọn) để kiểm tra kiosk gọi đúng cách. */
function mockFetch(handler: (url: string, init: RequestInit) => Response | Promise<Response>) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => handler(String(input), init ?? {}))
}

/** fetch không bao giờ trả lời, chỉ dừng khi bị hủy (như trình duyệt). */
function hangingFetch() {
  return mockFetch(
    (_url, init) =>
      new Promise<Response>((_, reject) => {
        init.signal?.addEventListener('abort', () => reject(new DOMException('The operation was aborted.', 'AbortError')))
      }),
  )
}

type Query = (descriptor: { name: string }) => Promise<{ state: PermissionState }>

/** Quyền của trình duyệt theo tên; hàm trả lỗi khi trình duyệt không biết tên quyền. */
function installPermissions(query: Query) {
  const spy = vi.fn(query)
  Object.defineProperty(navigator, 'permissions', { configurable: true, value: { query: spy } })
  return spy
}

const granted: Query = async () => ({ state: 'granted' })

function asUserAgent(userAgent: string) {
  vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(userAgent)
}

afterEach(() => {
  Reflect.deleteProperty(navigator, 'permissions')
  vi.useRealTimers()
})

describe('gọi chương trình điểm chỉ trên máy kiosk (quyết định 130)', () => {
  it('trạng thái: GET thẳng tới 127.0.0.1:18130, không cookie, không token, không gửi địa chỉ trang, không theo chuyển hướng', async () => {
    const fetchSpy = mockFetch(() => reply(READY))
    await expect(getHelperStatus()).resolves.toEqual({ ready: true, busy: false, readerModel: 'Máy đọc giả lập', problem: null })

    expect(fetchSpy).toHaveBeenCalledTimes(1)
    const [url, init] = fetchSpy.mock.calls[0]
    expect(url).toBe(`${FINGERPRINT_HELPER_ORIGIN}/v1/status`)
    expect(new URL(String(url)).origin).toBe('http://127.0.0.1:18130')
    expect(init).toMatchObject({
      method: 'GET',
      mode: 'cors',
      credentials: 'omit',
      cache: 'no-store',
      referrerPolicy: 'no-referrer',
      redirect: 'error',
    })
    expect(init?.signal).toBeInstanceOf(AbortSignal)
    // Không header nào: không Authorization, không mã ghép nối (O1), không X-Requested-With của apiRequest.
    expect(init?.headers).toBeUndefined()
    expect(init?.body).toBeUndefined()
  })

  it('lấy dấu: POST {} kiểu application/json, chỉ một header Content-Type', async () => {
    const fetchSpy = mockFetch(() => reply({ contract: 1, image: PNG, width: 300, height: 400, dpi: 500, quality: 80 }))
    await expect(captureFingerprint()).resolves.toEqual({ image: PNG })

    const [url, init] = fetchSpy.mock.calls[0]
    expect(url).toBe(`${FINGERPRINT_HELPER_ORIGIN}/v1/capture`)
    expect(init).toMatchObject({
      method: 'POST',
      mode: 'cors',
      credentials: 'omit',
      cache: 'no-store',
      referrerPolicy: 'no-referrer',
      redirect: 'error',
      body: '{}',
    })
    expect(init?.headers).toEqual({ 'Content-Type': 'application/json' })
  })

  it('trạng thái chờ tối đa 2 giây', async () => {
    vi.useFakeTimers()
    hangingFetch()
    const status = getHelperStatus()
    const outcome = status.then(
      () => 'trả lời',
      (error: unknown) => error,
    )
    await vi.advanceTimersByTimeAsync(STATUS_TIMEOUT_MS - 1)
    let settled = false
    void outcome.then(() => (settled = true))
    await Promise.resolve()
    expect(settled).toBe(false)
    await vi.advanceTimersByTimeAsync(1)
    const error = await outcome
    expect(error).toBeInstanceOf(HelperError)
    expect((error as HelperError).code).toBe('timeout')
    expect(STATUS_TIMEOUT_MS).toBe(2_000)
  })

  it('lấy dấu chờ tối đa 20 giây (chương trình điểm chỉ tự thôi chờ ngón tay sau 15 giây)', async () => {
    vi.useFakeTimers()
    hangingFetch()
    const outcome = captureFingerprint().then(
      () => 'trả lời',
      (error: unknown) => error,
    )
    await vi.advanceTimersByTimeAsync(15_000)
    let settled = false
    void outcome.then(() => (settled = true))
    await Promise.resolve()
    expect(settled).toBe(false)
    await vi.advanceTimersByTimeAsync(CAPTURE_TIMEOUT_MS - 15_000)
    expect(((await outcome) as HelperError).code).toBe('timeout')
    expect(CAPTURE_TIMEOUT_MS).toBe(20_000)
  })

  it('rời màn hình (tín hiệu hủy): dừng ngay, báo AbortError, không phải lỗi máy đọc', async () => {
    const fetchSpy = hangingFetch()
    const controller = new AbortController()
    const capture = captureFingerprint(controller.signal)
    controller.abort()
    await expect(capture).rejects.toMatchObject({ name: 'AbortError' })
    expect(fetchSpy.mock.calls[0][1]?.signal?.aborted).toBe(true)
  })

  it.each([
    [409, 'busy'],
    [422, 'no_finger'],
    [422, 'poor_quality'],
    [422, 'fake_finger'],
    [503, 'reader_missing'],
    [503, 'sdk_missing'],
    [500, 'reader_error'],
  ] as const)('lỗi %i { error: %s } giữ đúng mã', async (status, code) => {
    mockFetch(() => reply({ error: code }, status))
    await expect(captureFingerprint()).rejects.toMatchObject({ name: 'HelperError', code })
  })

  it('lỗi không rõ mã, không đọc được, hay không kết nối được', async () => {
    mockFetch(() => reply({ error: 'token' }, 401))
    await expect(captureFingerprint()).rejects.toMatchObject({ code: 'invalid' })
    mockFetch(() => new Response('<html>lỗi</html>', { status: 500 }))
    await expect(captureFingerprint()).rejects.toMatchObject({ code: 'invalid' })
    // Sai Host/Origin: chương trình trả 403 không kèm CORS, trình duyệt báo lỗi mạng; CSP chặn cũng vậy.
    mockFetch(() => Promise.reject(new TypeError('Failed to fetch')))
    await expect(getHelperStatus()).rejects.toMatchObject({ code: 'network' })
  })

  it.each([
    ['giao kèo khác', { ...READY, contract: 2 }],
    ['thiếu phiên bản chương trình', { ...READY, helperVersion: undefined }],
    ['thiếu ready', { ...READY, ready: undefined }],
    ['thiếu busy', { ...READY, busy: undefined }],
    ['busy là chuỗi', { ...READY, busy: 'false' }],
    ['sẵn sàng mà không có máy đọc', { ...READY, reader: null }],
    ['máy đọc thiếu thông tin', { ...READY, reader: { model: 'Máy đọc giả lập' } }],
    ['máy đọc thiếu tên', { ...READY, reader: { width: 300, height: 400, dpi: 500 } }],
    ['máy đọc thiếu chiều rộng', { ...READY, reader: { model: 'Máy đọc giả lập', height: 400, dpi: 500 } }],
    ['máy đọc thiếu chiều cao', { ...READY, reader: { model: 'Máy đọc giả lập', width: 300, dpi: 500 } }],
    ['máy đọc thiếu độ phân giải', { ...READY, reader: { model: 'Máy đọc giả lập', width: 300, height: 400 } }],
    ['độ phân giải bằng 0', { ...READY, reader: { ...READY.reader, dpi: 0 } }],
    ['lỗi máy đọc không rõ', { ...READY, ready: false, reader: null, problem: 'unplugged' }],
    ['không phải đối tượng', [READY]],
  ])('trạng thái sai giao kèo (%s): báo invalid', async (_, body) => {
    mockFetch(() => reply(body))
    await expect(getHelperStatus()).rejects.toMatchObject({ code: 'invalid' })
  })

  it('ảnh dài đúng giới hạn 512 KB: nhận', async () => {
    const image = pngOfLength(MAX_IMAGE_BASE64)
    expect(image).toHaveLength(699_052)
    mockFetch(() => reply({ contract: 1, image, width: 300, height: 400, dpi: 500, quality: 80 }))
    await expect(captureFingerprint()).resolves.toEqual({ image })
  })

  it.each([
    ['có tiền tố data:', `data:image/png;base64,${PNG}`],
    ['không phải PNG', '/9j/4AAQSkZJRgABAQAAAQ=='],
    ['không phải Base64', `${PNG.slice(0, -4)}!!!!`],
    // Base64 hợp lệ, độ dài chia hết cho 4, chỉ dài hơn giới hạn một nhóm 4 ký tự.
    ['quá 512 KB', pngOfLength(MAX_IMAGE_BASE64 + 4)],
    // Chữ Base64 hợp lệ nhưng thiếu ký tự cuối (độ dài không chia hết cho 4).
    ['độ dài Base64 không chia hết cho 4', PNG.slice(0, -1)],
    ['không có ảnh', undefined],
  ])('ảnh sai (%s): báo invalid', async (_, image) => {
    mockFetch(() => reply({ contract: 1, image, width: 300, height: 400, dpi: 500, quality: 80 }))
    await expect(captureFingerprint()).rejects.toMatchObject({ code: 'invalid' })
  })

  it('ảnh của giao kèo khác: báo invalid', async () => {
    mockFetch(() => reply({ contract: 2, image: PNG }))
    await expect(captureFingerprint()).rejects.toMatchObject({ code: 'invalid' })
  })
})

describe('quyền kết nối máy kiosk của trình duyệt (không bao giờ hỏi người bệnh)', () => {
  it.each([
    ['granted', true],
    ['prompt', false],
    ['denied', false],
  ] as const)('loopback-network %s', async (state, expected) => {
    const query = installPermissions(async () => ({ state }))
    await expect(helperPermissionGranted()).resolves.toBe(expected)
    expect(query).toHaveBeenCalledTimes(1)
    expect(query).toHaveBeenCalledWith({ name: 'loopback-network' })
  })

  it('trình duyệt chưa biết loopback-network (Chrome, Edge 142–145): hỏi local-network-access, granted thì được', async () => {
    const query = installPermissions(async ({ name }) => {
      if (name === 'loopback-network') {
        throw new TypeError("Failed to execute 'query' on 'Permissions': The provided value 'loopback-network' is not a valid enum value.")
      }
      return { state: 'granted' }
    })
    await expect(helperPermissionGranted()).resolves.toBe(true)
    expect(query.mock.calls.map(([descriptor]) => descriptor.name)).toEqual(['loopback-network', 'local-network-access'])
  })

  it.each([
    ['prompt', false],
    ['denied', false],
  ] as const)('tên cũ local-network-access %s: không được', async (state, expected) => {
    installPermissions(async ({ name }) => {
      if (name === 'loopback-network') {
        throw new TypeError('không biết tên quyền')
      }
      return { state }
    })
    await expect(helperPermissionGranted()).resolves.toBe(expected)
  })

  it('trình duyệt không biết cả hai tên, hoặc không có navigator.permissions: không được', async () => {
    installPermissions(async () => {
      throw new TypeError('không biết tên quyền')
    })
    await expect(helperPermissionGranted()).resolves.toBe(false)
    Reflect.deleteProperty(navigator, 'permissions')
    await expect(helperPermissionGranted()).resolves.toBe(false)
  })
})

describe('máy này điểm chỉ được không (cổng kiểm tra)', () => {
  beforeEach(() => asUserAgent(WINDOWS))

  it('máy chủ chưa bật: không hỏi quyền, không gọi chương trình điểm chỉ', async () => {
    const query = installPermissions(granted)
    const fetchSpy = mockFetch(() => reply(READY))
    await expect(checkFingerprintGate(false)).resolves.toEqual({ ok: false, reason: 'disabled' })
    expect(query).not.toHaveBeenCalled()
    expect(fetchSpy).not.toHaveBeenCalled()
  })

  it.each([
    ['máy tính bảng Android', ANDROID_TABLET],
    ['iPad', IPAD],
    // Máy tính để bàn không chạy Windows cũng không phải kiosk điểm chỉ (chương trình điểm chỉ chỉ có cho Windows).
    ['máy tính macOS', MAC_DESKTOP],
    ['máy tính Linux', LINUX_DESKTOP],
  ])('%s: không hỏi quyền, không gọi 127.0.0.1', async (_, userAgent) => {
    asUserAgent(userAgent)
    const query = installPermissions(granted)
    const fetchSpy = mockFetch(() => reply(READY))
    expect(isWindowsDesktop()).toBe(false)
    await expect(checkFingerprintGate(true)).resolves.toEqual({ ok: false, reason: 'not_windows' })
    expect(query).not.toHaveBeenCalled()
    expect(fetchSpy).not.toHaveBeenCalled()
  })

  it.each([
    ['chưa được phép (prompt)', async () => ({ state: 'prompt' as const })],
    ['bị chặn', async () => ({ state: 'denied' as const })],
    [
      'trình duyệt không biết tên quyền',
      async () => {
        throw new TypeError('không biết tên quyền')
      },
    ],
  ])('quyền %s: không gọi chương trình điểm chỉ', async (_, query) => {
    installPermissions(query)
    const fetchSpy = mockFetch(() => reply(READY))
    await expect(checkFingerprintGate(true)).resolves.toEqual({ ok: false, reason: 'no_permission' })
    expect(fetchSpy).not.toHaveBeenCalled()
  })

  it('đủ điều kiện: sẵn sàng, kèm tên máy đọc; hỏi quyền trước rồi mới gọi trạng thái', async () => {
    const order: string[] = []
    installPermissions(async ({ name }) => {
      order.push(`quyền ${name}`)
      return { state: 'granted' }
    })
    mockFetch((url) => {
      order.push(url)
      return reply(READY)
    })
    await expect(checkFingerprintGate(true)).resolves.toEqual({ ok: true, readerModel: 'Máy đọc giả lập' })
    expect(order).toEqual(['quyền loopback-network', `${FINGERPRINT_HELPER_ORIGIN}/v1/status`])
  })

  it.each([
    ['chưa cắm máy đọc', { problem: 'reader_missing' }, 'reader_missing'],
    ['chưa cài thư viện', { problem: 'sdk_missing' }, 'sdk_missing'],
    ['máy đọc báo lỗi', { problem: 'reader_error' }, 'reader_error'],
    ['đang lấy dấu cho yêu cầu khác', { busy: true }, 'busy'],
    ['chưa sẵn sàng, không rõ lý do', {}, 'reader_error'],
  ] as const)('%s', async (_, status, reason) => {
    installPermissions(granted)
    mockFetch(() => reply({ ...READY, ready: false, reader: null, ...status }))
    await expect(checkFingerprintGate(true)).resolves.toEqual({ ok: false, reason })
  })

  it('chương trình điểm chỉ khác phiên bản giao kèo', async () => {
    installPermissions(granted)
    mockFetch(() => reply({ ...READY, contract: 2 }))
    await expect(checkFingerprintGate(true)).resolves.toEqual({ ok: false, reason: 'contract' })
  })

  it('không kết nối được, hay quá 2 giây không trả lời', async () => {
    installPermissions(granted)
    mockFetch(() => Promise.reject(new TypeError('Failed to fetch')))
    await expect(checkFingerprintGate(true)).resolves.toEqual({ ok: false, reason: 'unreachable' })

    vi.useFakeTimers()
    hangingFetch()
    const gate = checkFingerprintGate(true)
    await vi.advanceTimersByTimeAsync(STATUS_TIMEOUT_MS)
    await expect(gate).resolves.toEqual({ ok: false, reason: 'unreachable' })
  })

  it('nút Kiểm tra của nhân viên: nhận ra CSP của trang chặn yêu cầu (sự kiện tới trước hay sau lỗi mạng)', async () => {
    installPermissions(granted)
    const violation = (blockedURI: string) =>
      document.dispatchEvent(Object.assign(new Event('securitypolicyviolation'), { blockedURI }))

    mockFetch(() => {
      violation(`${FINGERPRINT_HELPER_ORIGIN}/v1/status`)
      return Promise.reject(new TypeError('Failed to fetch'))
    })
    await expect(checkFingerprintGate(true, undefined, { detectCsp: true })).resolves.toEqual({ ok: false, reason: 'csp' })

    mockFetch(() => {
      setTimeout(() => violation(FINGERPRINT_HELPER_ORIGIN), 20)
      return Promise.reject(new TypeError('Failed to fetch'))
    })
    await expect(checkFingerprintGate(true, undefined, { detectCsp: true })).resolves.toEqual({ ok: false, reason: 'csp' })

    // Vi phạm CSP của địa chỉ khác không liên quan: vẫn là không kết nối được.
    mockFetch(() => {
      violation('https://cdn.example.test/x.js')
      return Promise.reject(new TypeError('Failed to fetch'))
    })
    await expect(checkFingerprintGate(true, undefined, { detectCsp: true })).resolves.toEqual({ ok: false, reason: 'unreachable' })
  })
})

describe('câu báo người bệnh khi lấy dấu không được', () => {
  it.each([
    ['no_finger', false, 'Chưa thấy ngón tay trên máy đọc.'],
    ['timeout', false, 'Chưa thấy ngón tay trên máy đọc.'],
    ['poor_quality', false, 'Dấu vân tay chưa rõ. Lau khô ngón tay'],
    ['fake_finger', false, 'Máy đọc chưa nhận được dấu vân tay. Vui lòng thử lại hoặc ký tay.'],
    ['busy', false, 'Máy đọc đang bận. Vui lòng chờ vài giây rồi thử lại.'],
    ['reader_missing', true, 'Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.'],
    ['sdk_missing', true, 'Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.'],
    ['reader_error', true, 'Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.'],
    ['network', true, 'Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.'],
    ['invalid', true, 'Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.'],
  ] as const)('%s', (code, fatal, text) => {
    const failure = captureFailure(code)
    expect(failure.fatal).toBe(fatal)
    expect(failure.message).toContain(text)
  })
})
