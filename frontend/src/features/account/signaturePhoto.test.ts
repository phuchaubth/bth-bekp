import { describe, expect, it } from 'vitest'
import { adjustedThreshold, extractSignature, fitSize, flattenBackground, otsuThreshold, toGray, type GrayImage } from './signaturePhoto'

/** Ảnh giả lập: nền giấy xám nhạt (225), một nét ký ngang đậm (40) dày 4 điểm, thêm vài hạt bụi lẻ. */
function photo(width = 200, height = 100, paper = 225): GrayImage {
  const pixels = new Uint8ClampedArray(width * height).fill(paper)
  for (let y = 48; y < 52; y++) for (let x = 30; x < 170; x++) pixels[y * width + x] = 40
  pixels[5 * width + 5] = 30 // hạt bụi lẻ góc trên
  pixels[95 * width + 195] = 30 // hạt bụi lẻ góc dưới
  return { width, height, pixels }
}

describe('Ảnh chụp chữ ký thành chữ ký mẫu', () => {
  it('chuyển xám theo độ sáng, điểm trong suốt coi như nền trắng', () => {
    const rgba = new Uint8ClampedArray([255, 0, 0, 255, 0, 0, 0, 0, 0, 0, 0, 255])
    expect(Array.from(toGray(rgba, 3, 1).pixels)).toEqual([76, 255, 0])
  })

  it('ngưỡng Otsu nằm giữa mực và nền giấy', () => {
    const t = otsuThreshold(photo().pixels)
    expect(t).toBeGreaterThan(40)
    expect(t).toBeLessThanOrEqual(225)
  })

  it('xóa nền thành trắng, mực tối hơn ngưỡng nhận mực của máy chủ, cắt sát nét ký bỏ qua hạt bụi lẻ', () => {
    const result = extractSignature(photo(), otsuThreshold(photo().pixels))!
    // Nét ký 140 × 4 cộng lề 8 mỗi phía; hạt bụi ở góc không làm khung cắt to ra.
    expect(result.width).toBe(156)
    expect(result.height).toBe(20)
    expect(result.inkPixels).toBe(560)
    const values = new Set(result.pixels)
    expect(values.has(255)).toBe(true)
    for (const v of values) expect(v === 255 || v < 160).toBe(true)
  })

  it('không thấy chữ ký (giấy trắng hoặc nét quá ngắn) thì trả null', () => {
    const blank = { width: 100, height: 50, pixels: new Uint8ClampedArray(5000).fill(230) }
    expect(extractSignature(blank, otsuThreshold(blank.pixels))).toBeNull()
    const short = { width: 100, height: 50, pixels: new Uint8ClampedArray(5000).fill(230) }
    for (let y = 20; y < 30; y++) for (let x = 20; x < 30; x++) short.pixels[y * 100 + x] = 20
    expect(extractSignature(short, 128)).toBeNull()
  })

  it('độ đậm: kéo phải nhận cả nét nhạt, kéo trái bỏ nét nhạt; ngưỡng giữ trong khoảng an toàn', () => {
    const img = photo()
    for (let y = 60; y < 64; y++) for (let x = 30; x < 170; x++) img.pixels[y * 200 + x] = 170 // nét nhạt
    const darker = extractSignature(img, adjustedThreshold(150, 40))!
    const lighter = extractSignature(img, adjustedThreshold(150, -40))!
    expect(darker.inkPixels).toBe(1120)
    // Nét nhạt (170) được nhận là mực vẫn phải tối hơn hẳn ngưỡng nhận mực của máy chủ (160), không thì máy chủ bỏ mất.
    for (const v of darker.pixels) expect(v === 255 || v <= 120).toBe(true)
    expect(lighter.inkPixels).toBe(560)
    expect(adjustedThreshold(200, 60)).toBe(230)
    expect(adjustedThreshold(30, -60)).toBe(20)
  })

  it('thu nhỏ ảnh lớn vừa 1200 × 600, không phóng to ảnh nhỏ, đổi chiều khi xoay 90°', () => {
    expect(fitSize(4000, 3000, 0)).toEqual({ width: 800, height: 600 })
    expect(fitSize(4000, 1000, 0)).toEqual({ width: 1200, height: 300 })
    expect(fitSize(300, 100, 0)).toEqual({ width: 300, height: 100 })
    expect(fitSize(1000, 3000, 90)).toEqual({ width: 1200, height: 400 })
  })
})

describe('Ảnh chụp sáng không đều', () => {
  it('làm phẳng nền giấy: vùng giấy bị bóng thành trắng, nét mực vẫn tối; tách đúng nét ký thay vì cả vùng bóng', () => {
    const width = 400
    const height = 200
    const pixels = new Uint8ClampedArray(width * height)
    // Giấy sáng 240 bên trái, tối dần còn 170 bên phải (bóng tay); nét ký 60 → 45 theo cùng độ tối.
    for (let y = 0; y < height; y++) {
      for (let x = 0; x < width; x++) {
        const light = 1 - (0.3 * x) / width
        const ink = y >= 98 && y < 102 && x >= 50 && x < 350
        pixels[y * width + x] = Math.round((ink ? 60 : 240) * light)
      }
    }
    const raw = { width, height, pixels }
    // Không làm phẳng: ngưỡng chung coi vùng giấy bị bóng là mực.
    const naive = extractSignature(raw, otsuThreshold(raw.pixels))
    expect(naive === null || naive.inkPixels > 1200).toBe(true)

    const flat = flattenBackground(raw)
    expect(flat.pixels[10 * width + 10]).toBeGreaterThan(245)
    expect(flat.pixels[10 * width + 390]).toBeGreaterThan(245)
    expect(flat.pixels[100 * width + 340]).toBeLessThan(90)
    const result = extractSignature(flat, otsuThreshold(flat.pixels))!
    expect(result.inkPixels).toBe(1200)
    expect(result.width).toBe(316)
    expect(result.height).toBe(20)
  })
})
