import { vi, type Mock } from 'vitest'

type DecodeCallback = (result: { getText: () => string } | undefined, error: unknown, controls: { stop: () => void }) => void

/** Một lần mở camera (một lần gọi thư viện đọc mã); test quyết định lúc camera bật, lỗi, đọc được mã. */
export interface FakeCamera {
  constraints: MediaStreamConstraints
  video: HTMLVideoElement
  /** Bộ đọc mã đã mở camera này. */
  reader: FakeQrReader
  /** Gọi khi camera được tắt. */
  stop: Mock<() => void>
  /**
   * Trình duyệt cho phép, camera bật. `facingMode`: hướng camera trình duyệt ghi cho camera đó (`environment`: camera sau
   * của máy tính bảng, điện thoại); bỏ trống như webcam máy tính. Máy có camera đặt tên (`installFakeMediaDevices`) thì
   * camera bật là camera được chọn theo mã, hoặc camera đầu tiên có hướng `facingMode`, hoặc camera đầu tiên của máy.
   */
  start: (facingMode?: string, track?: Partial<FakeTrack>) => void
  /** Không mở được camera, với tên lỗi của trình duyệt (ví dụ `NotAllowedError`). */
  fail: (name: string) => void
  /** Camera thấy một mã QR trong khung hình. */
  read: (text: string) => void
}

/** Luồng hình giả lập của camera: tên camera, khả năng (đèn, phóng to) và các thiết lập đã áp. */
export interface FakeTrack {
  label: string
  getSettings: () => MediaTrackSettings
  getCapabilities: () => Record<string, unknown>
  applyConstraints: Mock<(constraints: MediaTrackConstraints) => Promise<void>>
  stop: Mock<() => void>
}

/**
 * Luồng hình giả lập; `capabilities` như trình duyệt trả (ví dụ `{ torch: true, zoom: { min: 1, max: 5 } }`); `device`: mã,
 * tên của camera đang phát (trình duyệt ghi mã camera vào `getSettings()`).
 */
export function fakeTrack(
  facingMode?: string,
  capabilities: Record<string, unknown> = {},
  device?: { deviceId?: string; label?: string },
): FakeTrack {
  const settings: MediaTrackSettings = {
    ...(facingMode ? { facingMode } : {}),
    ...(device?.deviceId ? { deviceId: device.deviceId } : {}),
  }
  return {
    label: device?.label ?? '',
    getSettings: () => settings,
    getCapabilities: () => capabilities,
    applyConstraints: vi.fn(async () => undefined),
    stop: vi.fn(),
  }
}

/** Các lần mở camera, theo thứ tự. */
export const fakeCameras: FakeCamera[] = []

/**
 * Thiết bị giả lập của máy, như trình duyệt liệt kê sau khi được cho phép dùng camera. `facingMode`: mặt camera trình duyệt
 * biết (Chrome trả qua `getCapabilities()`); bỏ trống khi máy không cho biết (máy tính bảng Windows: chỉ có tên camera).
 */
export interface FakeDevice {
  kind?: MediaDeviceKind
  deviceId: string
  label: string
  facingMode?: string
  /** Trình duyệt không có `getCapabilities()` cho thiết bị (Firefox, Safari): chỉ biết tên camera. */
  noCapabilities?: boolean
}

let fakeDevices: FakeDevice[] = []

/** Camera trình duyệt mở cho một lần gọi: đúng camera được chọn theo mã, hoặc camera theo hướng, hoặc camera đầu tiên. */
function openedDevice(constraints: MediaStreamConstraints, facingMode?: string): FakeDevice | undefined {
  const cameras = fakeDevices.filter((device) => (device.kind ?? 'videoinput') === 'videoinput' && device.deviceId)
  const video = typeof constraints.video === 'object' ? constraints.video : {}
  const requested = (video.deviceId as ConstrainDOMStringParameters | undefined)?.exact
  if (typeof requested === 'string') {
    return cameras.find((device) => device.deviceId === requested)
  }
  return (facingMode ? cameras.find((device) => device.facingMode === facingMode) : undefined) ?? cameras[0]
}

/** Thay `BrowserQRCodeReader` của thư viện: ghi lại tham số khởi tạo và các khung hình được đưa vào đọc. */
export class FakeQrReader {
  readonly hints: Map<unknown, unknown> | undefined
  readonly options: Record<string, unknown> | undefined
  /** Các khung hình thư viện thật sẽ đọc (`decodeFromCanvas`), theo thứ tự. */
  readonly decodedCanvases: HTMLCanvasElement[] = []

  constructor(hints?: Map<unknown, unknown>, options?: Record<string, unknown>) {
    this.hints = hints
    this.options = options
  }

  /** Ảnh đen trắng đã đọc qua `decodeBitmap` (cách tách ngưỡng chung khi đọc khung hình không được). */
  readonly decodedBitmaps: unknown[] = []
  /** Đặt true để đọc khung hình (`decodeFromCanvas`) không ra mã. */
  canvasFails = false

  decodeFromCanvas(canvas: HTMLCanvasElement) {
    this.decodedCanvases.push(canvas)
    if (this.canvasFails) {
      throw new Error('Không thấy mã')
    }
    return { getText: () => `khung ${this.decodedCanvases.length}` }
  }

  decodeBitmap(bitmap: unknown) {
    this.decodedBitmaps.push(bitmap)
    return { getText: () => 'ảnh đen trắng' }
  }

  decodeFromConstraints(constraints: MediaStreamConstraints, video: HTMLVideoElement, callback: DecodeCallback) {
    return new Promise((resolve, reject) => {
      const stop = vi.fn<() => void>()
      const controls = { stop }
      fakeCameras.push({
        constraints,
        video,
        reader: this,
        stop,
        start: (facingMode, track) => {
          // Thư viện thật gắn luồng camera vào thẻ video; trình duyệt cho biết hướng, mã camera qua `getSettings()`.
          const device = openedDevice(constraints, facingMode)
          const videoTrack = { ...fakeTrack(facingMode ?? device?.facingMode, {}, device), ...track }
          Object.defineProperty(video, 'srcObject', {
            configurable: true,
            value: { getVideoTracks: () => [videoTrack] },
          })
          resolve(controls)
        },
        fail: (name) => reject(new DOMException('Camera giả lập', name)),
        read: (text) => callback({ getText: () => text }, undefined, controls),
      })
    })
  }
}

/** Thay thư viện đọc mã trong test: `vi.mock('@zxing/browser', () => import('../../test/fakeCamera').then((m) => m.fakeZxing))`. */
/** Nguồn độ sáng giả từ khung hình (thư viện thật đọc điểm ảnh của canvas). */
class FakeCanvasLuminanceSource {
  readonly canvas: HTMLCanvasElement

  constructor(canvas: HTMLCanvasElement) {
    this.canvas = canvas
  }
}

export const fakeZxing = { BrowserQRCodeReader: FakeQrReader, HTMLCanvasElementLuminanceSource: FakeCanvasLuminanceSource }

/**
 * jsdom không có camera: giả lập `navigator.mediaDevices` như trang chạy HTTPS, với các thiết bị cho trước, và quyền camera
 * của trang (`denied`: trình duyệt chặn camera). Thiết bị chỉ ghi loại (`'videoinput'`) thì không có mã, tên (như trước khi
 * được cho phép); thiết bị đặt tên (`FakeDevice`) như sau khi được cho phép. Trả hàm gỡ bỏ.
 */
export function installFakeMediaDevices(
  devices: (MediaDeviceKind | FakeDevice)[] = ['videoinput'],
  permission: PermissionState = 'prompt',
): () => void {
  fakeCameras.length = 0
  fakeDevices = devices.map((device) => (typeof device === 'string' ? { kind: device, deviceId: '', label: '' } : device))
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: {
      getUserMedia: vi.fn(),
      enumerateDevices: vi.fn(async () =>
        fakeDevices.map(({ kind = 'videoinput', deviceId, label, facingMode, noCapabilities }) => ({
          kind,
          deviceId,
          groupId: '',
          label,
          ...(noCapabilities ? {} : { getCapabilities: () => ({ facingMode: facingMode ? [facingMode] : [] }) }),
        })),
      ),
    },
  })
  Object.defineProperty(navigator, 'permissions', {
    configurable: true,
    value: { query: vi.fn(async () => ({ state: permission })) },
  })
  return () => {
    Reflect.deleteProperty(navigator, 'mediaDevices')
    Reflect.deleteProperty(navigator, 'permissions')
    fakeCameras.length = 0
    fakeDevices = []
  }
}
