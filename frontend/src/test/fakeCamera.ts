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
   * của máy tính bảng, điện thoại); bỏ trống như webcam máy tính.
   */
  start: (facingMode?: string, track?: Partial<FakeTrack>) => void
  /** Không mở được camera, với tên lỗi của trình duyệt (ví dụ `NotAllowedError`). */
  fail: (name: string) => void
  /** Camera thấy một mã QR trong khung hình. */
  read: (text: string) => void
}

/** Luồng hình giả lập của camera: khả năng (đèn, phóng to) và các thiết lập đã áp. */
export interface FakeTrack {
  getSettings: () => MediaTrackSettings
  getCapabilities: () => Record<string, unknown>
  applyConstraints: Mock<(constraints: MediaTrackConstraints) => Promise<void>>
  stop: Mock<() => void>
}

/** Luồng hình giả lập; `capabilities` như trình duyệt trả (ví dụ `{ torch: true, zoom: { min: 1, max: 5 } }`). */
export function fakeTrack(facingMode?: string, capabilities: Record<string, unknown> = {}): FakeTrack {
  const settings = facingMode ? { facingMode } : {}
  return {
    getSettings: () => settings,
    getCapabilities: () => capabilities,
    applyConstraints: vi.fn(async () => undefined),
    stop: vi.fn(),
  }
}

/** Các lần mở camera, theo thứ tự. */
export const fakeCameras: FakeCamera[] = []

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
          // Thư viện thật gắn luồng camera vào thẻ video; trình duyệt cho biết hướng camera qua `getSettings()`.
          const settings = facingMode ? { facingMode } : {}
          const videoTrack = track ? { ...fakeTrack(facingMode), ...track } : { getSettings: () => settings }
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
 * của trang (`denied`: trình duyệt chặn camera). Trả hàm gỡ bỏ.
 */
export function installFakeMediaDevices(
  kinds: MediaDeviceKind[] = ['videoinput'],
  permission: PermissionState = 'prompt',
): () => void {
  fakeCameras.length = 0
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: {
      getUserMedia: vi.fn(),
      enumerateDevices: vi.fn(async () => kinds.map((kind) => ({ kind, deviceId: '', groupId: '', label: '' }))),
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
  }
}
