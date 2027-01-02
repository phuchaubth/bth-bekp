import { SCAN_INTERVAL_MS, zoomRegion } from './cccdQrReader'
import { detectQr, type QrDetector } from './nativeQrDetector'

/**
 * Quét mã QR từ camera bằng bộ đọc của trình duyệt (quyết định 106). Như bộ đọc thư viện: khoảng 7 hình mỗi giây, đọc luân
 * phiên cả khung hình và vùng giữa phóng to (mã nhỏ trên thẻ). Hình chỉ đọc ngay trên máy, không lưu, không gửi đi.
 * Trả hàm tắt camera.
 */
export async function startNativeScan(
  detector: QrDetector,
  constraints: MediaStreamConstraints,
  video: HTMLVideoElement,
  onText: (text: string) => void,
): Promise<() => void> {
  const stream = await navigator.mediaDevices.getUserMedia(constraints)
  let stopped = false
  let timer: ReturnType<typeof setTimeout> | undefined
  const stop = () => {
    stopped = true
    clearTimeout(timer)
    stream.getTracks().forEach((track) => track.stop())
    video.srcObject = null
  }
  try {
    video.srcObject = stream
    await video.play()
  } catch (error) {
    stop()
    throw error
  }

  let zoomNext = false
  let zoomCanvas: HTMLCanvasElement | undefined
  const source = (): ImageBitmapSource => {
    zoomNext = !zoomNext
    if (!zoomNext || !video.videoWidth) {
      return video
    }
    const region = zoomRegion(video.videoWidth, video.videoHeight)
    zoomCanvas ??= document.createElement('canvas')
    zoomCanvas.width = region.size
    zoomCanvas.height = region.size
    const context = zoomCanvas.getContext('2d')
    if (!context) {
      return video
    }
    context.drawImage(video, region.x, region.y, region.side, region.side, 0, 0, region.size, region.size)
    return zoomCanvas
  }

  const tick = async () => {
    if (stopped) {
      return
    }
    // HAVE_CURRENT_DATA: đã có khung hình để đọc.
    if (video.readyState >= 2) {
      const text = await detectQr(detector, source())
      if (text && !stopped) {
        onText(text)
      }
    }
    if (!stopped) {
      timer = setTimeout(() => void tick(), SCAN_INTERVAL_MS)
    }
  }
  void tick()
  return stop
}
