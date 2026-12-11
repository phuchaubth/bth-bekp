/**
 * Chụp một ảnh tĩnh từ camera đang bật (quyết định 108: chụp ảnh mã QR ngay trên màn hình kiosk). Trình duyệt có `ImageCapture`
 * (Chrome) thì chụp bằng độ phân giải ảnh của camera (thường cao hơn khung hình video), không có thì lấy khung hình video
 * hiện tại. Ảnh chỉ dùng để đọc mã QR ngay trên máy, không lưu, không gửi đi.
 */

interface ImageCaptureConstructor {
  new (track: MediaStreamTrack): { takePhoto: () => Promise<Blob> }
}

export async function captureStill(track: MediaStreamTrack | null, video: HTMLVideoElement | null): Promise<ImageBitmap> {
  const ImageCapture = (globalThis as { ImageCapture?: ImageCaptureConstructor }).ImageCapture
  if (track && typeof ImageCapture === 'function') {
    try {
      return await createImageBitmap(await new ImageCapture(track).takePhoto())
    } catch {
      // Camera không chụp ảnh tĩnh được (một số webcam): lấy khung hình video.
    }
  }
  if (!video) {
    throw new Error('Không có khung hình camera để chụp.')
  }
  return createImageBitmap(video)
}
