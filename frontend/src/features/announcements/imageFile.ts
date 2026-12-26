/** Máy chủ nhận hình tối đa 1 MB. */
const MAX_BYTES = 1024 * 1024
const MAX_SIDE = 1600

const WRONG_TYPE = 'Chọn file hình PNG, JPG, WEBP hoặc GIF.'

export const IMAGE_ACCEPT = 'image/png,image/jpeg,image/webp,image/gif'

function readAsDataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(String(reader.result))
    reader.onerror = () => reject(new Error('Không đọc được file hình.'))
    reader.readAsDataURL(blob)
  })
}

function decode(url: string): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const image = new Image()
    image.onload = () => resolve(image)
    image.onerror = () => reject(new Error('File này không phải hình, hoặc hình bị hỏng.'))
    image.src = url
  })
}

/** Vẽ hình lên khung, thu nhỏ khi quá lớn. Chỉ còn điểm ảnh: vị trí, giờ chụp và thông tin ẩn khác trong file không đi theo. */
async function drawOn(url: string): Promise<HTMLCanvasElement> {
  const image = await decode(url)
  const scale = Math.min(1, MAX_SIDE / Math.max(image.naturalWidth, image.naturalHeight))
  const canvas = document.createElement('canvas')
  canvas.width = Math.max(1, Math.round(image.naturalWidth * scale))
  canvas.height = Math.max(1, Math.round(image.naturalHeight * scale))
  const context = canvas.getContext('2d')
  if (!context) throw new Error('Trình duyệt không xử lý được hình này.')
  context.fillStyle = '#fff'
  context.fillRect(0, 0, canvas.width, canvas.height)
  context.drawImage(image, 0, 0, canvas.width, canvas.height)
  return canvas
}

/** Nén khung vẽ thành JPG vừa mức máy chủ nhận. */
export async function encodeCanvas(canvas: HTMLCanvasElement, maxBytes = MAX_BYTES): Promise<string> {
  for (const quality of [0.85, 0.7, 0.5]) {
    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', quality))
    if (blob && blob.size <= maxBytes) return readAsDataUrl(blob)
  }
  throw new Error('Hình quá lớn. Chọn hình khác hoặc thu nhỏ trước.')
}

/** Đọc file hình thành khung vẽ để người dùng xem lại, che bớt trước khi gửi (Chat nội bộ, quyết định 145). */
export async function openImage(file: File): Promise<HTMLCanvasElement> {
  if (!IMAGE_ACCEPT.split(',').includes(file.type)) throw new Error(WRONG_TYPE)
  return drawOn(await readAsDataUrl(file))
}

/**
 * Hình người dùng chọn → dữ liệu gửi máy chủ. PNG/JPG nhỏ thì gửi nguyên; ảnh lớn (chụp bằng điện thoại) hoặc định dạng khác thì thu
 * nhỏ, đổi sang JPG trên nền trắng ngay trên máy người dùng.
 */
export async function prepareImage(file: File): Promise<string> {
  if (!IMAGE_ACCEPT.split(',').includes(file.type)) {
    throw new Error(WRONG_TYPE)
  }
  const url = await readAsDataUrl(file)
  if (file.size <= MAX_BYTES && (file.type === 'image/png' || file.type === 'image/jpeg')) {
    return url
  }
  return encodeCanvas(await drawOn(url))
}
