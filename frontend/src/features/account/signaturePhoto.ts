/**
 * Biến ảnh chụp/scan chữ ký trên giấy trắng thành ảnh chữ ký mẫu: chuyển xám, tách nét mực khỏi nền giấy theo ngưỡng
 * (tự chọn bằng phương pháp Otsu, người dùng chỉnh đậm/nhạt), xóa nền thành trắng tinh, cắt sát nét ký.
 * Mọi xử lý chạy trong trình duyệt; máy chủ vẫn kiểm tra, chuẩn hóa lại và bỏ mọi dữ liệu kèm theo của ảnh như chữ ký vẽ.
 */

/** Ảnh xám: 0 = đen, 255 = trắng, mỗi điểm một byte, theo hàng. */
export interface GrayImage {
  width: number
  height: number
  pixels: Uint8ClampedArray
}

/** Kích thước tối đa sau khi thu nhỏ ảnh gốc (máy chủ nhận tối đa 3000 × 1500). */
export const MAX_PHOTO_WIDTH = 1200
export const MAX_PHOTO_HEIGHT = 600

/** File ảnh gốc tối đa 15 MB (ảnh chụp điện thoại thường 2–6 MB). */
export const MAX_PHOTO_FILE_BYTES = 15 * 1024 * 1024

/** Cùng ngưỡng với máy chủ (SignatureImage.MinInkPixels, MinInkExtent): ít hơn là chưa thấy chữ ký. */
export const MIN_INK_PIXELS = 150
export const MIN_INK_EXTENT = 30

/** Lề trắng quanh nét ký sau khi cắt. */
const PADDING = 8

/** Điểm mực sau xử lý tối nhất 0, nhạt nhất 120: luôn tối hơn ngưỡng nhận mực của máy chủ (160). */
const INK_MAX_GRAY = 120

/** Màu mực khi in và khi xem chữ ký (#1D4ED8, như máy chủ SignatureImage.InkColor). */
const INK_COLOR = [0x1d, 0x4e, 0xd8] as const

/** Xám theo độ sáng cảm nhận; điểm trong suốt coi như nền trắng. */
export function toGray(rgba: Uint8ClampedArray, width: number, height: number): GrayImage {
  const pixels = new Uint8ClampedArray(width * height)
  for (let i = 0; i < pixels.length; i++) {
    const r = rgba[i * 4]
    const g = rgba[i * 4 + 1]
    const b = rgba[i * 4 + 2]
    const a = rgba[i * 4 + 3] / 255
    const lum = 0.299 * r + 0.587 * g + 0.114 * b
    pixels[i] = Math.round(lum * a + 255 * (1 - a))
  }
  return { width, height, pixels }
}

/**
 * Làm phẳng nền giấy: ảnh chụp bằng điện thoại thường sáng không đều (bóng tay, bóng đèn), một ngưỡng chung sẽ coi cả
 * vùng giấy tối là mực. Ước lượng màu giấy từng vùng (điểm sáng nhất mỗi ô, lấy sáng nhất của ô và 8 ô quanh để bỏ qua ô
 * nằm trọn trên nét mực, rồi nội suy mượt), chia mỗi điểm cho màu giấy tại đó: giấy thành gần trắng, mực vẫn tối.
 */
export function flattenBackground(image: GrayImage): GrayImage {
  const { width, height, pixels } = image
  const cell = Math.max(8, Math.round(Math.min(width, height) / 16))
  const cols = Math.ceil(width / cell)
  const rows = Math.ceil(height / cell)
  const cellMax = new Array<number>(cols * rows).fill(0)
  for (let y = 0; y < height; y++) {
    const row = Math.floor(y / cell) * cols
    for (let x = 0; x < width; x++) {
      const i = row + Math.floor(x / cell)
      if (pixels[y * width + x] > cellMax[i]) cellMax[i] = pixels[y * width + x]
    }
  }
  const paper = new Array<number>(cols * rows)
  for (let r = 0; r < rows; r++) {
    for (let c = 0; c < cols; c++) {
      let best = 0
      for (let dr = -1; dr <= 1; dr++) {
        for (let dc = -1; dc <= 1; dc++) {
          const rr = r + dr
          const cc = c + dc
          if (rr >= 0 && rr < rows && cc >= 0 && cc < cols) best = Math.max(best, cellMax[rr * cols + cc])
        }
      }
      paper[r * cols + c] = Math.max(best, 1)
    }
  }
  const at = (r: number, c: number) => paper[Math.min(rows - 1, Math.max(0, r)) * cols + Math.min(cols - 1, Math.max(0, c))]
  const out = new Uint8ClampedArray(pixels.length)
  for (let y = 0; y < height; y++) {
    const fy = (y + 0.5) / cell - 0.5
    const r0 = Math.floor(fy)
    const ty = fy - r0
    for (let x = 0; x < width; x++) {
      const fx = (x + 0.5) / cell - 0.5
      const c0 = Math.floor(fx)
      const tx = fx - c0
      const bg =
        (at(r0, c0) * (1 - tx) + at(r0, c0 + 1) * tx) * (1 - ty) + (at(r0 + 1, c0) * (1 - tx) + at(r0 + 1, c0 + 1) * tx) * ty
      out[y * width + x] = Math.min(255, Math.round((pixels[y * width + x] * 255) / bg))
    }
  }
  return { width, height, pixels: out }
}

/** Ngưỡng Otsu: chia điểm ảnh thành hai nhóm (mực, giấy) sao cho hai nhóm tách nhau rõ nhất. */
export function otsuThreshold(pixels: Uint8ClampedArray): number {
  const histogram = new Array<number>(256).fill(0)
  for (const p of pixels) histogram[p]++
  const total = pixels.length
  let sumAll = 0
  for (let t = 0; t < 256; t++) sumAll += t * histogram[t]
  let sumBack = 0
  let weightBack = 0
  let best = 0
  let threshold = 128
  for (let t = 0; t < 256; t++) {
    weightBack += histogram[t]
    if (weightBack === 0) continue
    const weightFore = total - weightBack
    if (weightFore === 0) break
    sumBack += t * histogram[t]
    const meanBack = sumBack / weightBack
    const meanFore = (sumAll - sumBack) / weightFore
    const between = weightBack * weightFore * (meanBack - meanFore) ** 2
    if (between > best) {
      best = between
      threshold = t
    }
  }
  // Điểm <= ngưỡng là mực: trả ngưỡng "nhỏ hơn" để dùng thống nhất `p < ngưỡng`.
  return threshold + 1
}

/** Ngưỡng dùng thật: Otsu cộng độ chỉnh của người dùng (âm = nhạt hơn, dương = đậm hơn), giữ trong khoảng an toàn. */
export function adjustedThreshold(otsu: number, darkness: number): number {
  return Math.min(230, Math.max(20, Math.round(otsu + darkness)))
}

export interface ExtractedSignature extends GrayImage {
  /** Số điểm mực trong ảnh kết quả. */
  inkPixels: number
}

/**
 * Tách nét ký: điểm tối hơn ngưỡng là mực (giữ độ đậm nhạt tương đối, tối hơn hẳn ngưỡng nhận mực của máy chủ), còn lại
 * trắng tinh; cắt sát nét ký, bỏ qua hàng/cột rìa chỉ có một điểm lẻ (hạt bụi, vân giấy). Không thấy chữ ký thì trả `null`.
 */
export function extractSignature(image: GrayImage, threshold: number): ExtractedSignature | null {
  const { width, height, pixels } = image
  const rows = new Array<number>(height).fill(0)
  const cols = new Array<number>(width).fill(0)
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      if (pixels[y * width + x] < threshold) {
        rows[y]++
        cols[x]++
      }
    }
  }
  const firstAbove = (counts: number[]) => counts.findIndex((c) => c >= 2)
  const lastAbove = (counts: number[]) => {
    for (let i = counts.length - 1; i >= 0; i--) if (counts[i] >= 2) return i
    return -1
  }
  const top = firstAbove(rows)
  const left = firstAbove(cols)
  if (top < 0 || left < 0) return null
  const bottom = lastAbove(rows)
  const right = lastAbove(cols)

  const x0 = Math.max(0, left - PADDING)
  const y0 = Math.max(0, top - PADDING)
  const outWidth = Math.min(width, right + PADDING + 1) - x0
  const outHeight = Math.min(height, bottom + PADDING + 1) - y0
  const out = new Uint8ClampedArray(outWidth * outHeight)
  let inkPixels = 0
  for (let y = 0; y < outHeight; y++) {
    for (let x = 0; x < outWidth; x++) {
      const p = pixels[(y0 + y) * width + x0 + x]
      if (p < threshold) {
        out[y * outWidth + x] = Math.round((p * INK_MAX_GRAY) / threshold)
        inkPixels++
      } else {
        out[y * outWidth + x] = 255
      }
    }
  }
  if (inkPixels < MIN_INK_PIXELS || Math.max(right - left + 1, bottom - top + 1) < MIN_INK_EXTENT) return null
  return { width: outWidth, height: outHeight, pixels: out, inkPixels }
}

/** Kích thước vẽ ảnh gốc: thu nhỏ vừa khung tối đa (không phóng to), đổi chiều khi xoay 90°/270°. */
export function fitSize(width: number, height: number, rotation: number): { width: number; height: number } {
  const turned = rotation % 180 !== 0
  const w = turned ? height : width
  const h = turned ? width : height
  const scale = Math.min(1, MAX_PHOTO_WIDTH / w, MAX_PHOTO_HEIGHT / h)
  return { width: Math.max(1, Math.round(w * scale)), height: Math.max(1, Math.round(h * scale)) }
}

/**
 * Đọc file ảnh (JPG, PNG, WebP), xoay theo `rotation` (0/90/180/270), thu nhỏ, chuyển xám và làm phẳng nền giấy. Chỉ chạy
 * trên trình duyệt.
 */
export async function readPhotoAsGray(file: Blob, rotation: number): Promise<GrayImage> {
  const bitmap = await createImageBitmap(file)
  try {
    const size = fitSize(bitmap.width, bitmap.height, rotation)
    const canvas = document.createElement('canvas')
    canvas.width = size.width
    canvas.height = size.height
    const ctx = canvas.getContext('2d')
    if (!ctx) throw new Error('Trình duyệt không hỗ trợ xử lý ảnh.')
    ctx.fillStyle = '#fff'
    ctx.fillRect(0, 0, size.width, size.height)
    ctx.translate(size.width / 2, size.height / 2)
    ctx.rotate((rotation * Math.PI) / 180)
    const turned = rotation % 180 !== 0
    const drawW = turned ? size.height : size.width
    const drawH = turned ? size.width : size.height
    ctx.drawImage(bitmap, -drawW / 2, -drawH / 2, drawW, drawH)
    const data = ctx.getImageData(0, 0, size.width, size.height)
    return flattenBackground(toGray(data.data, size.width, size.height))
  } finally {
    bitmap.close()
  }
}

/**
 * Ảnh xám thành PNG base64 (không kèm tiền tố data:), cùng dạng khung ký gửi lên. `tint`: tô mực xanh như khi in (chỉ để
 * xem trước; ảnh gửi lên máy chủ giữ xám). Chỉ chạy trên trình duyệt.
 */
export function grayToPngBase64(image: GrayImage, tint = false): string {
  const canvas = document.createElement('canvas')
  canvas.width = image.width
  canvas.height = image.height
  const ctx = canvas.getContext('2d')
  if (!ctx) throw new Error('Trình duyệt không hỗ trợ xử lý ảnh.')
  const data = ctx.createImageData(image.width, image.height)
  for (let i = 0; i < image.pixels.length; i++) {
    const v = image.pixels[i]
    // Như máy chủ (SignatureImage.Colorize): tối bằng nét mực xanh trở lên là đậm hết cỡ.
    const strength = Math.min(1, (255 - v) / 175)
    data.data[i * 4] = tint ? Math.round(255 - (255 - INK_COLOR[0]) * strength) : v
    data.data[i * 4 + 1] = tint ? Math.round(255 - (255 - INK_COLOR[1]) * strength) : v
    data.data[i * 4 + 2] = tint ? Math.round(255 - (255 - INK_COLOR[2]) * strength) : v
    data.data[i * 4 + 3] = 255
  }
  ctx.putImageData(data, 0, 0)
  const url = canvas.toDataURL('image/png')
  return url.slice(url.indexOf(',') + 1)
}
