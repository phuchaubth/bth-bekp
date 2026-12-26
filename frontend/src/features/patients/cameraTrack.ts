/**
 * Điều khiển camera đang bật (quyết định 106): lấy nét liên tục, đèn, phóng to. Chỉ camera sau của máy tính bảng, điện thoại
 * trên Chrome Android thường có các khả năng này; trình duyệt, camera không hỗ trợ thì bỏ qua.
 */

/** Phần khả năng camera phần mềm dùng (TypeScript chưa khai báo `torch`, `zoom`, `focusMode`). */
export interface CameraAbilities {
  torch: boolean
  /** Các mức phóng to dùng được (mức 1 là không phóng); rỗng nếu camera không phóng được. */
  zoomLevels: number[]
  continuousFocus: boolean
}

interface RawCapabilities {
  torch?: boolean
  zoom?: { min?: number; max?: number }
  focusMode?: string[]
}

/** Các mức phóng to đưa ra cho người dùng chọn. */
const ZOOM_CHOICES = [1, 1.5, 2, 3]

export function cameraAbilities(track: MediaStreamTrack | null | undefined): CameraAbilities {
  let raw: RawCapabilities = {}
  try {
    raw = (track?.getCapabilities?.() ?? {}) as RawCapabilities
  } catch {
    raw = {}
  }
  const min = raw.zoom?.min ?? 1
  const max = raw.zoom?.max ?? 1
  const zoomLevels = max > min ? ZOOM_CHOICES.filter((level) => level >= min && level <= max) : []
  return {
    torch: raw.torch === true,
    zoomLevels: zoomLevels.length > 1 ? zoomLevels : [],
    continuousFocus: Array.isArray(raw.focusMode) && raw.focusMode.includes('continuous'),
  }
}

/** Áp một thiết lập nâng cao cho camera; camera từ chối thì trả false, không báo lỗi. */
async function apply(track: MediaStreamTrack, setting: Record<string, unknown>): Promise<boolean> {
  try {
    await track.applyConstraints({ advanced: [setting as MediaTrackConstraintSet] })
    return true
  } catch {
    return false
  }
}

/** Mã QR trên thẻ nhỏ: bật lấy nét liên tục nếu camera có, để camera tự lấy nét lại khi đưa thẻ lại gần. */
export function focusContinuously(track: MediaStreamTrack): void {
  if (cameraAbilities(track).continuousFocus) {
    void apply(track, { focusMode: 'continuous' })
  }
}

export function setTorch(track: MediaStreamTrack, on: boolean): Promise<boolean> {
  return apply(track, { torch: on })
}

export function setZoom(track: MediaStreamTrack, level: number): Promise<boolean> {
  return apply(track, { zoom: level })
}

/** Luồng hình đầu tiên của thẻ video đang phát camera. */
export function videoTrack(video: HTMLVideoElement): MediaStreamTrack | null {
  const stream = video.srcObject as MediaStream | null
  return stream?.getVideoTracks?.()[0] ?? null
}
