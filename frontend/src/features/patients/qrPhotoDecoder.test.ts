import { QRCodeDecoderErrorCorrectionLevel, QRCodeEncoder } from '@zxing/library'
import { describe, expect, it } from 'vitest'
import { decodeGray, photoRegions, toGray } from './qrPhotoDecoder'

// Dữ liệu giả lập, không phải người thật.
const QR = '079090000999||Tran Van Gia Lap|15081990|Nam|So 5 Duong Thu Nghiem, Phuong Mau|10102022'

/** Ảnh xám `width`×`height` nền trắng, mã QR `scale` điểm ảnh mỗi ô đặt tại (`left`, `top`). */
function photo(width: number, height: number, left: number, top: number, scale: number, dark = 20, light = 235): Uint8ClampedArray {
  const matrix = QRCodeEncoder.encode(QR, QRCodeDecoderErrorCorrectionLevel.M).getMatrix()
  const pixels = new Uint8ClampedArray(width * height).fill(light)
  for (let y = 0; y < matrix.getHeight(); y++) {
    for (let x = 0; x < matrix.getWidth(); x++) {
      if (matrix.get(x, y) === 1) {
        for (let dy = 0; dy < scale; dy++) {
          const row = (top + y * scale + dy) * width
          pixels.fill(dark, row + left + x * scale, row + left + (x + 1) * scale)
        }
      }
    }
  }
  return pixels
}

/** Làm mờ nhẹ (trung bình 3×3 điểm ảnh), như ảnh hơi lệch nét. */
function blur(pixels: Uint8ClampedArray, width: number, height: number): Uint8ClampedArray {
  const out = Uint8ClampedArray.from(pixels)
  for (let y = 1; y < height - 1; y++) {
    for (let x = 1; x < width - 1; x++) {
      let sum = 0
      for (let dy = -1; dy <= 1; dy++) {
        for (let dx = -1; dx <= 1; dx++) {
          sum += pixels[(y + dy) * width + x + dx]
        }
      }
      out[y * width + x] = sum / 9
    }
  }
  return out
}

describe('Đọc mã QR từ ảnh chụp (quyết định 106)', () => {
  it('đọc được mã nhỏ nằm lệch khỏi giữa ảnh', () => {
    expect(decodeGray(photo(900, 700, 520, 90, 4), 900, 700)).toBe(QR)
  })

  it('ảnh mờ, tương phản thấp (thẻ tối, lóa): tách đen trắng theo ngưỡng chung của cả ảnh vẫn đọc được (quyết định 109)', () => {
    expect(decodeGray(blur(photo(400, 300, 60, 40, 4, 110, 150), 400, 300), 400, 300)).toBe(QR)
  })

  it('ảnh không có mã: trả null, không báo lỗi', () => {
    expect(decodeGray(new Uint8ClampedArray(400 * 300).fill(200), 400, 300)).toBeNull()
  })

  it('ảnh màu sang ảnh xám theo độ sáng', () => {
    expect([...toGray(new Uint8ClampedArray([255, 255, 255, 255, 0, 0, 0, 255, 255, 0, 0, 255]))]).toEqual([255, 0, 76])
  })

  it('ảnh 12 MP: đọc cả ảnh thu nhỏ trước, rồi vùng giữa, rồi cả ảnh lớn hơn, cuối cùng vùng giữa nhỏ phóng to', () => {
    const regions = photoRegions(4000, 3000)

    expect(regions).toEqual([
      { x: 0, y: 0, width: 4000, height: 3000, outWidth: 1600, outHeight: 1200 },
      { x: 1100, y: 600, width: 1800, height: 1800, outWidth: 1400, outHeight: 1400 },
      { x: 0, y: 0, width: 4000, height: 3000, outWidth: 2400, outHeight: 1800 },
      { x: 1475, y: 975, width: 1050, height: 1050, outWidth: 1000, outHeight: 1000 },
    ])
  })

  it('ảnh nhỏ: không phóng cả ảnh, không đọc lại cả ảnh lần hai; vùng giữa phóng tối đa 3 lần', () => {
    const regions = photoRegions(800, 600)

    expect(regions).toHaveLength(3)
    expect(regions[0]).toMatchObject({ outWidth: 800, outHeight: 600 })
    expect(regions[1]).toMatchObject({ width: 360, outWidth: 1080 })
    expect(regions[2]).toMatchObject({ width: 210, outWidth: 630 })
  })
})
