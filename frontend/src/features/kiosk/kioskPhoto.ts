import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { captureStill } from '../patients/stillCapture'

/**
 * Mặc định: camera bật được khoảng này (giây) mà chưa đọc được mã thì mới hiện nút chụp ảnh, người quét bình thường không thấy
 * nút. Quản trị đổi được ở cấu hình kiosk.
 */
export const PHOTO_AFTER_SECONDS = 8
/** Đếm ngược trước khi chụp (giây): người bệnh có thời gian giữ yên thẻ trước camera. */
export const PHOTO_COUNTDOWN = 3

export type KioskPhotoPhase = 'idle' | 'reading' | number

/**
 * Chụp ảnh mã QR ngay trên màn hình kiosk (quyết định 108). Không mở hộp chọn file hay ứng dụng camera của máy (người bệnh có
 * thể rời màn hình kiosk, xem file trong máy): ảnh chụp từ chính camera đang quét, đếm ngược để giữ yên thẻ, đọc mã bằng cách
 * đọc ảnh nhiều vùng như nút "Chụp ảnh mã QR" của nhân viên. Ảnh chỉ đọc ngay trên máy, không lưu, không gửi đi.
 */
export function useKioskPhoto({
  cameraOn,
  afterSeconds = PHOTO_AFTER_SECONDS,
  onText,
  onNotFound,
}: {
  cameraOn: boolean
  /** Quét chưa được sau số giây này thì hiện nút chụp ảnh; 0 là hiện ngay. */
  afterSeconds?: number
  onText: (text: string) => void
  onNotFound: () => void
}) {
  const camera = useRef<{ track: MediaStreamTrack | null; video: HTMLVideoElement | null }>({ track: null, video: null })
  const [offered, setOffered] = useState(false)
  const [phase, setPhase] = useState<KioskPhotoPhase>('idle')
  const found = useEffectEvent(onText)
  const missed = useEffectEvent(onNotFound)

  useEffect(() => {
    if (!cameraOn) {
      return undefined
    }
    const timer = setTimeout(() => setOffered(true), afterSeconds * 1000)
    return () => clearTimeout(timer)
  }, [cameraOn, afterSeconds])

  useEffect(() => {
    if (typeof phase !== 'number') {
      return undefined
    }
    const timer = setTimeout(() => {
      if (phase > 1) {
        setPhase(phase - 1)
        return
      }
      setPhase('reading')
      void (async () => {
        let text: string | null = null
        try {
          const image = await captureStill(camera.current.track, camera.current.video)
          try {
            const { decodeQrImage } = await import('../patients/qrPhotoDecoder')
            text = await decodeQrImage(image)
          } finally {
            image.close()
          }
        } catch {
          text = null
        }
        setPhase('idle')
        if (text) {
          found(text)
        } else {
          missed()
        }
      })()
    }, 1000)
    return () => clearTimeout(timer)
  }, [phase])

  return {
    /** Gọi khi camera bật: giữ luồng hình và thẻ video để chụp. */
    attach: (track: MediaStreamTrack | null, video: HTMLVideoElement) => {
      camera.current = { track, video }
    },
    /** Hiện nút chụp ảnh (camera đã bật một lúc mà chưa đọc được mã). */
    offered: cameraOn && offered,
    phase,
    start: () => setPhase(PHOTO_COUNTDOWN),
  }
}
