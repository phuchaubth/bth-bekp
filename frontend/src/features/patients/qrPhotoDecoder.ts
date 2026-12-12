import { BinaryBitmap, DecodeHintType, GlobalHistogramBinarizer, HybridBinarizer, QRCodeReader, RGBLuminanceSource } from '@zxing/library'
import { detectQr, nativeQrDetector } from './nativeQrDetector'
import { decodeHidingFinders } from './qrFinderRetry'

/**
 * Đọc mã QR từ ảnh chụp (quyết định 106). Ảnh do ứng dụng camera của máy tính bảng, điện thoại chụp với độ phân giải đầy đủ và
 * tự lấy nét, nét hơn nhiều so với khung hình video: mã QR nhỏ trên thẻ CCCD đọc được cả khi quét video bị trượt.
 * Ảnh chỉ đọc ngay trên máy (trong trình duyệt), không lưu, không gửi lên máy chủ.
 */

/** Một vùng ảnh cần đọc: vị trí, cỡ trên ảnh gốc và cỡ sau khi thu/phóng (điểm ảnh). */
export interface PhotoRegion {
  x: number
  y: number
  width: number
  height: number
  outWidth: number
  outHeight: number
}

/** Cạnh dài tối đa khi đọc cả ảnh: ảnh 12–50 MP đọc nguyên cỡ rất chậm, thu nhỏ vẫn đủ điểm ảnh cho mỗi ô của mã. */
const WHOLE_SIZES = [1600, 2400]
/** Vùng giữa ảnh (tỉ lệ theo cạnh ngắn) và cạnh sau khi thu/phóng: người chụp thường để mã ở giữa ảnh. */
const CENTER_CROPS = [
  { fraction: 0.6, size: 1400 },
  { fraction: 0.35, size: 1000 },
]

/** Các vùng đọc lần lượt, từ nhanh đến chậm. Ảnh nhỏ không phóng cả ảnh lên. */
export function photoRegions(width: number, height: number): PhotoRegion[] {
  const regions: PhotoRegion[] = []
  const longSide = Math.max(width, height)
  const whole = (size: number) => {
    const scale = Math.min(1, size / longSide)
    regions.push({
      x: 0,
      y: 0,
      width,
      height,
      outWidth: Math.max(1, Math.round(width * scale)),
      outHeight: Math.max(1, Math.round(height * scale)),
    })
  }
  const center = ({ fraction, size }: { fraction: number; size: number }) => {
    const side = Math.round(Math.min(width, height) * fraction)
    // Phóng tối đa 3 lần: phóng hơn nữa không thêm chi tiết.
    const out = Math.min(size, side * 3)
    regions.push({ x: Math.round((width - side) / 2), y: Math.round((height - side) / 2), width: side, height: side, outWidth: out, outHeight: out })
  }
  whole(WHOLE_SIZES[0])
  center(CENTER_CROPS[0])
  if (longSide > WHOLE_SIZES[0]) {
    whole(WHOLE_SIZES[1])
  }
  center(CENTER_CROPS[1])
  return regions
}

const hints = new Map<DecodeHintType, unknown>([[DecodeHintType.TRY_HARDER, true]])

/**
 * Đọc mã QR trên ảnh xám (mỗi điểm ảnh một byte độ sáng); null nếu không đọc được. Thử tách đen trắng theo từng vùng nhỏ
 * (mặc định), không được thì theo ngưỡng chung của cả ảnh: ảnh mờ, tương phản thấp đọc được thêm (quyết định 109).
 */
export function decodeGray(gray: Uint8ClampedArray, width: number, height: number): string | null {
  const source = new RGBLuminanceSource(gray, width, height)
  return decodeBitmap(new BinaryBitmap(new HybridBinarizer(source))) ?? decodeBitmap(new BinaryBitmap(new GlobalHistogramBinarizer(source)))
}

function decodeBitmap(bitmap: BinaryBitmap): string | null {
  try {
    return new QRCodeReader().decode(bitmap, hints).getText()
  } catch {
    return decodeHidingFinders(bitmap, hints)?.getText() ?? null
  }
}

/** Ảnh màu RGBA (như `ImageData.data`) sang ảnh xám. */
export function toGray(rgba: Uint8ClampedArray): Uint8ClampedArray {
  const gray = new Uint8ClampedArray(rgba.length / 4)
  for (let i = 0, j = 0; j < gray.length; i += 4, j++) {
    gray[j] = (rgba[i] * 299 + rgba[i + 1] * 587 + rgba[i + 2] * 114) / 1000
  }
  return gray
}

/** Nhường trình duyệt vẽ lại giữa hai lần đọc (mỗi lần đọc ảnh lớn mất vài trăm mili giây). */
const yieldToBrowser = () => new Promise<void>((resolve) => setTimeout(resolve, 0))

/** Đọc mã QR trong file ảnh; null nếu không thấy mã. Lỗi khi file không phải ảnh. */
export async function decodeQrPhoto(file: Blob): Promise<string | null> {
  const image = await createImageBitmap(file)
  try {
    return await decodeQrImage(image)
  } finally {
    image.close()
  }
}

/** Đọc mã QR trong ảnh đã nạp (ảnh chụp từ camera kiosk, quyết định 108); null nếu không thấy mã. Không đóng ảnh. */
export async function decodeQrImage(image: ImageBitmap): Promise<string | null> {
  const detector = await nativeQrDetector()
  if (detector) {
    const text = await detectQr(detector, image)
    if (text) {
      return text
    }
  }
  const canvas = document.createElement('canvas')
  const context = canvas.getContext('2d', { willReadFrequently: true })
  if (!context) {
    return null
  }
  for (const region of photoRegions(image.width, image.height)) {
    canvas.width = region.outWidth
    canvas.height = region.outHeight
    context.drawImage(image, region.x, region.y, region.width, region.height, 0, 0, region.outWidth, region.outHeight)
    const pixels = context.getImageData(0, 0, region.outWidth, region.outHeight).data
    const text = decodeGray(toGray(pixels), region.outWidth, region.outHeight)
    if (text) {
      return text
    }
    await yieldToBrowser()
  }
  return null
}
