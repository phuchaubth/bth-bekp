import { useRef, useState } from 'react'

/**
 * Chọn camera để quét mã QR (quyết định 123). Máy tính bảng, điện thoại có camera trước và camera sau, nhưng trình duyệt
 * không phải lúc nào cũng mở đúng camera màn hình muốn (camera sau cho nhân viên, camera trước cho kiosk): có máy không cho
 * trình duyệt biết camera nào ở mặt nào. Nhân viên bấm nút "Đổi camera" trong hộp thoại quét; kiosk thì nhân viên chọn camera
 * trong hộp dành cho nhân viên (giữ logo 3 giây), người bệnh không đổi được. Lựa chọn được nhớ trên trình duyệt của chính máy
 * đó (không gửi lên máy chủ), riêng cho màn hình nhân viên và cho kiosk.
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

// Ống kính phụ: góc siêu rộng, tele, macro, đo chiều sâu, hồng ngoại (camera nhận diện khuôn mặt của Windows). Ống kính phụ
// thường không lấy nét gần, không đọc được mã QR nhỏ trên thẻ ở khoảng một gang tay. Chỉ "Wide" hay "Ultra" đứng riêng là tên
// webcam thường ("HP Wide Vision HD Camera", "4K Ultra HD Webcam"), không phải ống kính phụ.
const AUXILIARY_LABEL = /\b(ultra[\s-]?wide|tele|telephoto|macro|depth|tof|infrared|ir)\b/i
// Chrome trên Android đặt tên "camera2 0, facing back": số nhỏ nhất của mỗi mặt là camera chính của mặt đó.
const ANDROID_LABEL = /\bcamera2? (\d+), facing\b/i

function isAuxiliary(camera: CameraOption): boolean {
  return AUXILIARY_LABEL.test(camera.label)
}

/**
 * Camera chính trong các camera cùng mặt: không phải ống kính phụ, rồi số camera Android nhỏ nhất, rồi theo thứ tự trình duyệt
 * liệt kê. Không dựa riêng vào thứ tự: Chrome trên Android liệt kê camera sau theo số giảm dần, camera sau chính đứng cuối.
 */
function preferredCamera(candidates: CameraOption[]): CameraOption {
  const rank = (camera: CameraOption) => {
    const android = ANDROID_LABEL.exec(camera.label)
    return [isAuxiliary(camera) ? 1 : 0, android ? Number(android[1]) : Number.MAX_SAFE_INTEGER]
  }
  let best = candidates[0]
  for (const camera of candidates.slice(1)) {
    const [aux, index] = rank(camera)
    const [bestAux, bestIndex] = rank(best)
    if (aux < bestAux || (aux === bestAux && index < bestIndex)) {
      best = camera
    }
  }
  return best
}

/**
 * Các camera người dùng chọn được (nút đổi camera lần lượt chuyển qua, hộp chọn camera của kiosk): camera chính của mặt trước,
 * camera chính của mặt sau, rồi các camera không rõ mặt (webcam, camera USB) theo thứ tự trình duyệt liệt kê. Bỏ ống kính phụ
 * và camera hồng ngoại.
 */
export function cameraChoices(cameras: CameraOption[]): CameraOption[] {
  const cycle: CameraOption[] = []
  for (const facing of ['user', 'environment'] as const) {
    const side = cameras.filter((camera) => camera.facing === facing)
    if (side.length > 0) {
      cycle.push(preferredCamera(side))
    }
  }
  return [...cycle, ...cameras.filter((camera) => !camera.facing && !isAuxiliary(camera))]
}

/**
 * Camera chuyển sang khi bấm "Đổi camera": camera kế tiếp trong vòng camera trước chính, camera sau chính, camera không rõ mặt.
 * Camera đang chạy không nằm trong vòng (trình duyệt tự mở ống kính phụ, hoặc không cho biết camera nào đang chạy) thì sang
 * camera chính ở mặt bên kia, không có thì camera đầu vòng. Máy không có camera nào khác dùng được thì không có.
 */
export function nextCamera(
  cameras: CameraOption[],
  currentId: string | undefined,
  currentFacing: CameraFacing | undefined,
): CameraOption | null {
  const cycle = cameraChoices(cameras)
  const index = cycle.findIndex((camera) => camera.deviceId === currentId)
  if (index >= 0) {
    return cycle.length > 1 ? cycle[(index + 1) % cycle.length] : null
  }
  if (cycle.length === 0) {
    return null
  }
  return cycle.find((camera) => currentFacing && camera.facing && camera.facing !== currentFacing) ?? cycle[0]
}

/** Chữ trên nút đổi camera, theo camera sẽ chuyển sang (cùng mặt với camera đang dùng thì chỉ ghi "Đổi camera"). */
export function switchLabel(target: CameraOption, currentFacing?: CameraFacing): string {
  if (!target.facing || target.facing === currentFacing) {
    return 'Đổi camera'
  }
  return target.facing === 'environment' ? 'Đổi sang camera sau' : 'Đổi sang camera trước'
}

/** Tên lỗi trình duyệt trả khi mở camera; có trình duyệt trả `OverconstrainedError` không phải `DOMException`. */
function errorName(error: unknown): string {
  const name = typeof error === 'object' && error !== null ? (error as { name?: unknown }).name : undefined
  return typeof name === 'string' ? name : ''
}

/** Camera vừa chọn bằng nút đổi camera nhưng không mở được. */
export interface SwitchFailure {
  camera: CameraOption
  error: unknown
}

/** Báo camera vừa chọn không mở được (máy đã mở lại camera đang dùng trước khi bấm). */
export function switchFailureMessage({ camera, error }: SwitchFailure): string {
  const name = errorName(error)
  const which = camera.facing === 'environment' ? 'camera sau' : camera.facing === 'user' ? 'camera trước' : 'camera vừa chọn'
  const reason =
    name === 'NotReadableError'
      ? ' (camera đang được ứng dụng khác sử dụng)'
      : name === 'OverconstrainedError' || name === 'NotFoundError'
        ? ' (camera không còn trên máy)'
        : name
          ? ` (${name})`
          : ''
  return `Không mở được ${which}${reason}. Máy dùng lại camera vừa dùng.`
}

interface FoundCameras {
  cameras: CameraOption[]
  /** Camera đang chạy, nếu trình duyệt cho biết. */
  currentId: string | undefined
  facing: CameraFacing | undefined
}

/**
 * Camera dùng để quét ở một nơi (nhân viên hoặc kiosk): camera đã chọn trên máy này, camera để nút "Đổi camera" chuyển sang
 * (kiosk không có nút), và cách xử lý khi camera không mở được.
 *
 * Lựa chọn chỉ được nhớ khi camera đã bật được: camera vừa chọn bằng nút mà không mở được (đang bị ứng dụng khác dùng, camera
 * hồng ngoại, camera ảo) thì máy mở lại camera đang dùng trước khi bấm, báo cho người dùng (`failure`) và không đề nghị lại
 * camera đó trong lần mở này.
 */
export function useCameraChoice(scope: CameraScope) {
  /** Camera đã chọn; null: camera mặc định của màn hình (camera sau cho nhân viên, camera trước cho kiosk). */
  const [deviceId, setDeviceId] = useState<string | null>(() => savedCamera(scope))
  const [found, setFound] = useState<FoundCameras | null>(null)
  const [failure, setFailure] = useState<SwitchFailure | null>(null)
  /** Camera đã chọn bằng nút nhưng không mở được trong lần mở này. */
  const [failedIds, setFailedIds] = useState<string[]>([])
  // Mỗi lần camera bật lại hoặc đổi camera thì danh sách camera đang tìm cho lần trước không còn dùng.
  const round = useRef(0)
  /** Đang đổi camera bằng nút: camera đích, và camera đã chọn trước khi bấm (để quay lại nếu camera đích không mở được). */
  const switching = useRef<{ target: CameraOption; previous: string | null } | null>(null)
  // Trình duyệt không cho biết camera đang chạy thì đó là camera đã chọn (nếu có).
  const currentId = found ? (found.currentId ?? deviceId ?? undefined) : undefined
  const next = found
    ? nextCamera(
        found.cameras.filter((camera) => camera.deviceId === currentId || !failedIds.includes(camera.deviceId)),
        currentId,
        found.facing,
      )
    : null

  const choose = (id: string | null) => {
    round.current++
    setFound(null)
    setDeviceId(id)
  }

  /** Camera đã bật: nhớ camera đã chọn (đã chắc mở được), tìm camera để nút đổi camera chuyển sang. */
  const started = (track: MediaStreamTrack | null) => {
    const current = ++round.current
    setFound(null)
    switching.current = null
    if (!track) {
      return
    }
    const runningId = trackSettings(track).deviceId
    if (deviceId && (!runningId || runningId === deviceId)) {
      saveCamera(scope, deviceId)
    }
    void listCameras().then((cameras) => {
      if (current === round.current) {
        const id = runningId || cameras.find((c) => c.label && c.label === track.label)?.deviceId
        setFound({ cameras, currentId: id, facing: trackFacing(track) })
      }
    })
  }

  /** Chuyển sang camera `next`; lựa chọn được nhớ khi camera đó bật được. */
  const switchCamera = () => {
    if (next) {
      switching.current = { target: next, previous: deviceId }
      setFailure(null)
      choose(next.deviceId)
    }
  }

  /**
   * Camera không mở được (trả true nếu đã mở camera khác thay, không cần báo lỗi):
   * - camera vừa chọn bằng nút: mở lại camera đang dùng trước khi bấm, báo bằng `failure`;
   * - camera đã chọn từ trước: lần này mở camera mặc định; camera không còn trên máy (đã tháo, hoặc trình duyệt đổi mã camera
   *   sau khi xóa dữ liệu duyệt web) thì quên lựa chọn, camera đang bận thì vẫn nhớ.
   * Trình duyệt chặn camera thì camera nào cũng không mở được: trả false để báo lỗi như trước.
   */
  const fallBack = (error: unknown): boolean => {
    const name = errorName(error)
    const switched = switching.current
    switching.current = null
    if (name === 'NotAllowedError' || name === 'SecurityError') {
      return false
    }
    if (switched) {
      setFailedIds((ids) => [...ids, switched.target.deviceId])
      setFailure({ camera: switched.target, error })
      choose(switched.previous)
      return true
    }
    if (!deviceId) {
      return false
    }
    if (name === 'OverconstrainedError' || name === 'NotFoundError') {
      saveCamera(scope, null)
    }
    choose(null)
    return true
  }

  return { deviceId, next, facing: found?.facing, failure, started, switchCamera, fallBack }
}
