import { createWorker, OEM } from 'tesseract.js'
import { mergeBoxes, privateBoxes, type Box } from './privateText'

/** Quá lâu (máy yếu, mạng chậm) thì dừng, người gửi tự che. */
const TIME_LIMIT_MS = 25_000

/** Chữ quá nhỏ thì đọc sai nhiều: phóng hình nhỏ lên cỡ này. */
const READ_SIDE = 1600

/** Ít hơn từng này từ đọc rõ thì có thể hình bị xoay ngang, xoay ngược. */
const FEW_WORDS = 8

interface View {
  canvas: HTMLCanvasElement
  scale: number
  angle: number
}

const context2d = (canvas: HTMLCanvasElement) => {
  const context = canvas.getContext('2d', { willReadFrequently: true })
  if (!context) throw new Error('Trình duyệt không xử lý được hình này.')
  return context
}

/** Hình xoay quanh tâm một góc, phóng về cỡ dễ đọc. */
function turn(source: HTMLCanvasElement, angle: number): View {
  const scale = Math.max(1, Math.min(2.5, READ_SIDE / Math.max(source.width, source.height)))
  const w = source.width * scale
  const h = source.height * scale
  const [c, s] = [Math.abs(Math.cos(angle)), Math.abs(Math.sin(angle))]
  const canvas = document.createElement('canvas')
  canvas.width = Math.ceil(w * c + h * s)
  canvas.height = Math.ceil(w * s + h * c)
  const context = context2d(canvas)
  context.fillStyle = '#fff'
  context.fillRect(0, 0, canvas.width, canvas.height)
  context.translate(canvas.width / 2, canvas.height / 2)
  context.rotate(angle)
  context.drawImage(source, -w / 2, -h / 2, w, h)
  return { canvas, scale, angle }
}

/** Bản làm phẳng ánh sáng: chia cho độ sáng nền quanh đó, để chỗ tối, chỗ bóng tay vẫn đọc được chữ. */
function flatten(view: View): View {
  const { width, height } = view.canvas
  const shrink = (from: HTMLCanvasElement, w: number, h: number) => {
    const canvas = document.createElement('canvas')
    canvas.width = Math.max(1, Math.round(w))
    canvas.height = Math.max(1, Math.round(h))
    context2d(canvas).drawImage(from, 0, 0, canvas.width, canvas.height)
    return canvas
  }
  // Thu nhỏ rồi phóng lại: bớt hạt nhiễu ở chữ; thu rất nhỏ rồi phóng lại: ra độ sáng nền.
  const canvas = shrink(shrink(view.canvas, width / 1.6, height / 1.6), width, height)
  let light = view.canvas
  for (let i = 0; i < 5; i++) light = shrink(light, light.width / 2, light.height / 2)
  const context = context2d(canvas)
  const image = context.getImageData(0, 0, width, height)
  const back = context2d(shrink(light, width, height)).getImageData(0, 0, width, height).data
  const data = image.data
  for (let i = 0; i < data.length; i += 4) {
    const gray = data[i] * 0.3 + data[i + 1] * 0.59 + data[i + 2] * 0.11
    const base = back[i] * 0.3 + back[i + 1] * 0.59 + back[i + 2] * 0.11
    data[i] = data[i + 1] = data[i + 2] = Math.min(255, (gray / Math.max(base, 1)) * 235)
  }
  context.putImageData(image, 0, 0)
  return { ...view, canvas }
}

/** Đổi chỗ che từ hình đã xoay, phóng về hình gốc. */
function back(box: Box, view: View, source: HTMLCanvasElement): Box {
  const dx = box.x + box.width / 2 - view.canvas.width / 2
  const dy = box.y + box.height / 2 - view.canvas.height / 2
  const [c, s] = [Math.cos(view.angle), Math.sin(view.angle)]
  const width = box.width / view.scale
  const height = box.height / view.scale
  return {
    x: (dx * c + dy * s) / view.scale + source.width / 2 - width / 2,
    y: (dy * c - dx * s) / view.scale + source.height / 2 - height / 2,
    width,
    height,
    ...(view.angle === 0 ? {} : { angle: -view.angle }),
  }
}

/**
 * Tìm chỗ có thể là thông tin người bệnh trong hình (quyết định 153). Chạy hoàn toàn trên máy của người gửi, file của bộ đọc chữ lấy từ
 * chính máy chủ; hình và chữ đọc được không gửi đi, không lưu, không ghi nhật ký. Chỉ là gợi ý: có thể sót, người gửi luôn phải xem lại.
 * `complete` là false khi máy không chạy được hoặc quá lâu; những chỗ tìm được trước đó vẫn trả về.
 */
export async function findPrivate(source: HTMLCanvasElement, stopped: Promise<unknown>): Promise<{ boxes: Box[]; complete: boolean }> {
  const boxes: Box[] = []
  let end: (complete: boolean) => void = () => {}
  const ended = new Promise<boolean>((resolve) => (end = resolve))
  const timer = window.setTimeout(() => end(false), TIME_LIMIT_MS)
  void stopped.then(() => end(false))
  const folder = `${window.location.origin}/nhan-chu`
  // Thư viện không báo khi file lõi không chạy được, nên luôn có giới hạn thời gian ở trên.
  const starting = createWorker('vie', OEM.LSTM_ONLY, {
    workerPath: `${folder}/worker.min.js`,
    corePath: `${folder}/core.wasm.js`,
    langPath: folder,
    workerBlobURL: false,
    cacheMethod: 'none',
    errorHandler: () => end(false),
  })

  const search = async () => {
    const worker = await starting
    const read = async (view: View) => {
      const { data } = await worker.recognize(view.canvas, {}, { text: false, blocks: true })
      const lines = (data.blocks ?? []).flatMap((b) => b.paragraphs.flatMap((p) => p.lines))
      const clear = lines.flatMap((l) => l.words).filter((w) => w.confidence >= 70 && w.text.length >= 3).length
      const slopes = lines
        .filter((l) => l.words.length >= 2 && l.baseline.x1 > l.baseline.x0)
        .map((l) => Math.atan2(l.baseline.y1 - l.baseline.y0, l.baseline.x1 - l.baseline.x0))
        .sort((a, b) => a - b)
      return { view, clear, slope: slopes[slopes.length >> 1] ?? 0, found: lines.flatMap((l) => privateBoxes(l.words)) }
    }
    /** Đọc cả hình nguyên và hình làm phẳng ánh sáng, che những gì một trong hai lần đọc thấy. */
    const readBoth = async (angle: number) => {
      const view = turn(source, angle)
      const results = [await read(view), await read(flatten(view))]
      const best = results[0].clear >= results[1].clear ? results[0] : results[1]
      return { ...best, found: mergeBoxes(results.flatMap((r) => r.found)).map((b) => back(b, view, source)) }
    }
    let best = await readBoth(0)
    if (best.clear < FEW_WORDS) {
      for (const angle of [Math.PI / 2, -Math.PI / 2, Math.PI]) {
        const other = await readBoth(angle)
        if (other.clear > best.clear) best = other
      }
    }
    boxes.push(...best.found)
    if (Math.abs(best.slope) > 0.02) boxes.push(...(await readBoth(best.view.angle - best.slope)).found)
    end(true)
  }
  search().catch(() => end(false))
  const complete = await ended
  window.clearTimeout(timer)
  void starting.then((worker) => worker.terminate(), () => undefined)
  return { boxes, complete }
}
