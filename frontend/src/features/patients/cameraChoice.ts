import { useRef, useState } from 'react'

/**
 * Chọn camera để quét mã QR (quyết định 123). Máy tính bảng, điện thoại có camera trước và camera sau, nhưng trình duyệt
 * không phải lúc nào cũng mở đúng camera màn hình muốn (camera sau cho nhân viên, camera trước cho kiosk): có máy không cho
 * trình duyệt biết camera nào ở mặt nào. Người dùng bấm nút "Đổi camera" để chuyển; lựa chọn được nhớ trên trình duyệt của
 * chính máy đó (không gửi lên máy chủ), riêng cho màn hình nhân viên và cho kiosk.
 */

/** `user`: camera trước (hướng về người dùng). `environment`: camera sau. */
export type CameraFacing = 'user' | 'environment'

/** Nơi dùng camera: hộp thoại quét của nhân viên, hoặc màn hình quét thẻ của kiosk. */
export type CameraScope = 'staff' | 'kiosk'

/** Một camera của máy, sau khi trình duyệt được cho phép dùng camera (trước đó trình duyệt không cho biết mã, tên camera). */
export interface CameraOption {
  deviceId: string
  label: string
  /** Mặt của camera; không rõ thì undefined (webcam máy tính, camera USB). */
  facing: CameraFacing | undefined
}

const STORAGE_KEYS: Record<CameraScope, string> = {
  staff: 'consent.scanCamera.staff',
  kiosk: 'consent.scanCamera.kiosk',
}

/** Camera đã chọn trên máy này (mã thiết bị của trình duyệt), hoặc null nếu dùng camera mặc định. */
export function savedCamera(scope: CameraScope): string | null {
  try {
    return window.localStorage.getItem(STORAGE_KEYS[scope]) || null
  } catch {
    return null
  }
}

/** Nhớ camera đã chọn; null để quên (lần sau dùng camera mặc định). */
export function saveCamera(scope: CameraScope, deviceId: string | null): void {
  try {
    if (deviceId) {
      window.localStorage.setItem(STORAGE_KEYS[scope], deviceId)
    } else {
      window.localStorage.removeItem(STORAGE_KEYS[scope])
    }
  } catch {
    // Trình duyệt không cho lưu (chế độ riêng tư): camera đã chọn chỉ dùng trong lần mở này.
  }
}

// Tên camera do hệ điều hành đặt: "Back Camera", "camera2 0, facing back", "Microsoft Camera Rear", "Camera mặt sau"...
const REAR_LABEL = /\b(back|rear)\b|(^|[^\p{L}])sau($|[^\p{L}])/iu
const FRONT_LABEL = /\b(front|facetime)\b|(^|[^\p{L}])trước($|[^\p{L}])/iu

/** Đoán mặt của camera theo tên; tên không nói rõ (webcam, camera USB) thì undefined. */
export function facingFromLabel(label: string | undefined): CameraFacing | undefined {
  if (!label) {
    return undefined
  }
  if (REAR_LABEL.test(label)) {
    return 'environment'
  }
  return FRONT_LABEL.test(label) ? 'user' : undefined
}

function asFacing(value: unknown): CameraFacing | undefined {
  return value === 'user' || value === 'environment' ? value : undefined
}

function trackSettings(track: MediaStreamTrack): MediaTrackSettings {
  try {
    return track.getSettings?.() ?? {}
  } catch {
    return {}
  }
}

/** Mặt của camera đang chạy: trình duyệt cho biết thì dùng, không thì đoán theo tên camera. */
export function trackFacing(track: MediaStreamTrack | null | undefined): CameraFacing | undefined {
  if (!track) {
    return undefined
  }
  return asFacing(trackSettings(track).facingMode) ?? facingFromLabel(track.label)
}

/** Mặt của một camera trong danh sách: Chrome cho biết qua `getCapabilities()`, trình duyệt khác thì đoán theo tên. */
function deviceFacing(device: MediaDeviceInfo): CameraFacing | undefined {
  let reported: unknown
  try {
    const modes = (device as Partial<InputDeviceInfo>).getCapabilities?.().facingMode
    reported = Array.isArray(modes) ? modes[0] : undefined
  } catch {
    reported = undefined
  }
  return asFacing(reported) ?? facingFromLabel(device.label)
}

/** Các camera của máy theo thứ tự trình duyệt liệt kê; rỗng nếu trình duyệt chưa cho biết (chưa được cho phép dùng camera). */
export async function listCameras(): Promise<CameraOption[]> {
  let devices: MediaDeviceInfo[]
  try {
    devices = await navigator.mediaDevices.enumerateDevices()
  } catch {
    return []
  }
  const cameras: CameraOption[] = []
  for (const device of devices) {
    if (device.kind === 'videoinput' && device.deviceId && !cameras.some((c) => c.deviceId === device.deviceId)) {
      cameras.push({ deviceId: device.deviceId, label: device.label, facing: deviceFacing(device) })
    }
  }
  return cameras
}

/**
 * Camera chuyển sang khi bấm "Đổi camera": camera đầu tiên ở mặt bên kia so với camera đang dùng (trình duyệt thường liệt kê
 * camera sau chính trước các ống kính phụ như góc rộng); không rõ mặt thì camera kế tiếp trong danh sách. Máy chỉ có một
 * camera thì không có.
 */
export function nextCamera(
  cameras: CameraOption[],
  currentId: string | undefined,
  currentFacing: CameraFacing | undefined,
): CameraOption | null {
  const others = cameras.filter((camera) => camera.deviceId !== currentId)
  if (cameras.length < 2 || others.length === 0) {
    return null
  }
  const opposite = currentFacing && others.find((camera) => camera.facing && camera.facing !== currentFacing)
  if (opposite) {
    return opposite
  }
  const index = cameras.findIndex((camera) => camera.deviceId === currentId)
  return index < 0 ? others[0] : cameras[(index + 1) % cameras.length]
}

/** Chữ trên nút đổi camera, theo camera sẽ chuyển sang. */
export function switchLabel(target: CameraOption): string {
  if (target.facing === 'environment') {
    return 'Đổi sang camera sau'
  }
  return target.facing === 'user' ? 'Đổi sang camera trước' : 'Đổi camera'
}

/** Tên lỗi trình duyệt trả khi mở camera; có trình duyệt trả `OverconstrainedError` không phải `DOMException`. */
function errorName(error: unknown): string {
  const name = typeof error === 'object' && error !== null ? (error as { name?: unknown }).name : undefined
  return typeof name === 'string' ? name : ''
}

interface FoundCameras {
  cameras: CameraOption[]
  /** Camera đang chạy, nếu trình duyệt cho biết. */
  currentId: string | undefined
  facing: CameraFacing | undefined
}

/**
 * Camera dùng để quét ở một nơi (nhân viên hoặc kiosk): camera đã chọn trên máy này, camera để nút "Đổi camera" chuyển sang,
 * và cách xử lý khi camera đã chọn không mở được.
 */
export function useCameraChoice(scope: CameraScope) {
  /** Camera đã chọn; null: camera mặc định của màn hình (camera sau cho nhân viên, camera trước cho kiosk). */
  const [deviceId, setDeviceId] = useState<string | null>(() => savedCamera(scope))
  const [found, setFound] = useState<FoundCameras | null>(null)
  // Mỗi lần camera bật lại hoặc đổi camera thì danh sách camera đang tìm cho lần trước không còn dùng.
  const round = useRef(0)
  // Trình duyệt không cho biết camera đang chạy thì đó là camera đã chọn (nếu có).
  const next = found ? nextCamera(found.cameras, found.currentId ?? deviceId ?? undefined, found.facing) : null

  const choose = (id: string | null) => {
    round.current++
    setFound(null)
    setDeviceId(id)
  }

  /** Camera đã bật: tìm camera để nút đổi camera chuyển sang. */
  const started = (track: MediaStreamTrack | null) => {
    const current = ++round.current
    setFound(null)
    if (!track) {
      return
    }
    void listCameras().then((cameras) => {
      if (current === round.current) {
        const currentId = trackSettings(track).deviceId || cameras.find((c) => c.label && c.label === track.label)?.deviceId
        setFound({ cameras, currentId, facing: trackFacing(track) })
      }
    })
  }

  /** Chuyển sang camera `next` và nhớ lựa chọn trên máy này. */
  const switchCamera = () => {
    if (next) {
      saveCamera(scope, next.deviceId)
      choose(next.deviceId)
    }
  }

  /**
   * Camera đã chọn không mở được: lần này mở camera mặc định (trả true). Camera không còn trên máy (đã tháo, hoặc trình duyệt
   * đổi mã camera sau khi xóa dữ liệu duyệt web) thì quên lựa chọn. Trình duyệt chặn camera thì camera nào cũng không mở
   * được: trả false để báo lỗi như trước.
   */
  const fallBack = (error: unknown): boolean => {
    const name = errorName(error)
    if (!deviceId || name === 'NotAllowedError' || name === 'SecurityError') {
      return false
    }
    if (name === 'OverconstrainedError' || name === 'NotFoundError') {
      saveCamera(scope, null)
    }
    choose(null)
    return true
  }

  return { deviceId, next, started, switchCamera, fallBack }
}
