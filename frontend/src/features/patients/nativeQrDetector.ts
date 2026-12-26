/**
 * Bộ đọc mã QR có sẵn của trình duyệt (`BarcodeDetector`, quyết định 106). Chrome trên Android, ChromeOS, macOS có bộ đọc
 * này (dùng bộ đọc mã của hệ điều hành): nhanh và đọc được mã nhỏ, hơi mờ tốt hơn thư viện chạy bằng JavaScript. Chrome trên
 * Windows, Firefox chưa có: phần mềm dùng thư viện như trước.
 */

/** Kết quả đọc của `BarcodeDetector` (chỉ phần phần mềm dùng). */
interface DetectedBarcode {
  rawValue: string
}

/** `BarcodeDetector` của trình duyệt (chưa có trong khai báo kiểu của TypeScript). */
export interface QrDetector {
  detect: (source: ImageBitmapSource) => Promise<DetectedBarcode[]>
}

interface BarcodeDetectorConstructor {
  new (options: { formats: string[] }): QrDetector
  getSupportedFormats: () => Promise<string[]>
}

let cached: Promise<QrDetector | null> | undefined

/** Bộ đọc QR của trình duyệt; null khi trình duyệt không có hoặc không đọc được QR. Kiểm tra một lần mỗi lần tải trang. */
export function nativeQrDetector(): Promise<QrDetector | null> {
  cached ??= create()
  return cached
}

/** Chỉ dùng trong test: kiểm tra lại trình duyệt ở lần gọi sau. */
export function resetNativeQrDetector(): void {
  cached = undefined
}

async function create(): Promise<QrDetector | null> {
  const Detector = (globalThis as { BarcodeDetector?: BarcodeDetectorConstructor }).BarcodeDetector
  if (typeof Detector !== 'function') {
    return null
  }
  try {
    const formats = await Detector.getSupportedFormats()
    return formats.includes('qr_code') ? new Detector({ formats: ['qr_code'] }) : null
  } catch {
    return null
  }
}

/** Nội dung mã QR đầu tiên đọc được trong hình; null nếu không có hoặc bộ đọc lỗi. */
export async function detectQr(detector: QrDetector, source: ImageBitmapSource): Promise<string | null> {
  try {
    const codes = await detector.detect(source)
    return codes.find((code) => code.rawValue)?.rawValue ?? null
  } catch {
    return null
  }
}
