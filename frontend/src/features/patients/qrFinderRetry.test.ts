import {
  BinaryBitmap,
  DecodeHintType,
  HybridBinarizer,
  NotFoundException,
  QRCodeDecoderErrorCorrectionLevel,
  QRCodeEncoder,
  QRCodeReader,
  RGBLuminanceSource,
} from '@zxing/library'
import { describe, expect, it } from 'vitest'
import { CccdQrReader } from './cccdQrReader'
import { decodeHidingFinders } from './qrFinderRetry'

const URL = 'https://may-chu.test/cham-cong/diem-danh?k=0f0e0d0c-0b0a-4908-8706-050403020100&s=59873892&m=3f9a0c1d2e4b5a6978c1'
const hints = new Map([[DecodeHintType.TRY_HARDER, true]])

/**
 * Ảnh đen trắng của mã QR mức sửa lỗi H, ô giữa để trống như mã điểm danh tại khoa (khoảng 23% cạnh mã), `scale` điểm ảnh mỗi
 * ô. `rings`: trong ô giữa vẽ một "logo" vuông lồng nhau (vòng đậm, vòng trắng, lõi đậm, tỉ lệ 1:1:3:1:1) cỡ bằng ô định vị.
 */
function picture(scale: number, rings: boolean): BinaryBitmap {
  const matrix = QRCodeEncoder.encode(URL, QRCodeDecoderErrorCorrectionLevel.H).getMatrix()
  const count = matrix.getWidth()
  let hole = Math.round(count * 0.23)
  hole += hole % 2 === 0 ? 1 : 0
  const start = (count - hole) / 2
  const quiet = 4
  const side = (count + 2 * quiet) * scale
  const pixels = new Uint8ClampedArray(side * side).fill(255)
  const paint = (left: number, top: number, size: number, shade: number) => {
    for (let y = Math.round(top); y < Math.round(top + size); y++) {
      pixels.fill(shade, y * side + Math.round(left), y * side + Math.round(left + size))
    }
  }
  for (let y = 0; y < count; y++) {
    for (let x = 0; x < count; x++) {
      const inHole = x >= start && x < start + hole && y >= start && y < start + hole
      if (!inHole && matrix.get(x, y) === 1) {
        paint((x + quiet) * scale, (y + quiet) * scale, scale, 0)
      }
    }
  }
  if (rings) {
    const center = side / 2
    paint(center - 3.5 * scale, center - 3.5 * scale, 7 * scale, 40)
    paint(center - 2.5 * scale, center - 2.5 * scale, 5 * scale, 255)
    paint(center - 1.5 * scale, center - 1.5 * scale, 3 * scale, 40)
  }
  return new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(pixels, side, side)))
}

describe('đọc lại khi logo giữa mã bị nhận nhầm là ô định vị (quyết định 84)', () => {
  it.each([3, 4, 6, 8, 10])('logo vuông lồng nhau, %i điểm ảnh mỗi ô: thư viện đọc hỏng, đọc lại thì đúng địa chỉ', (scale) => {
    // Tái hiện: thư viện chọn logo làm một trong ba ô định vị nên không đọc được.
    expect(() => new QRCodeReader().decode(picture(scale, true), hints)).toThrow(NotFoundException)

    expect(decodeHidingFinders(picture(scale, true), hints)?.getText()).toBe(URL)
    // Bộ đọc của camera (trang Điểm danh, quét CCCD) tự đọc lại.
    expect(new CccdQrReader().decodeBitmap(picture(scale, true)).getText()).toBe(URL)
  })

  it('ô giữa để trống: thư viện đọc được ngay, bộ đọc của camera cũng vậy', () => {
    expect(new QRCodeReader().decode(picture(5, false), hints).getText()).toBe(URL)
    expect(new CccdQrReader().decodeBitmap(picture(5, false)).getText()).toBe(URL)
  })

  it('khung hình không có mã: không đọc ra gì, bộ đọc báo "không tìm thấy" như cũ', () => {
    const blank = () => new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(new Uint8ClampedArray(400 * 300).fill(200), 400, 300)))

    expect(decodeHidingFinders(blank(), hints)).toBeNull()
    expect(() => new CccdQrReader().decodeBitmap(blank())).toThrow(NotFoundException)
  })
})
