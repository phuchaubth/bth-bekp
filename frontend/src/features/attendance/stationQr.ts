import { Ecc, QrCode } from '@rc-component/qrcode/es/libs/qrcodegen'

/**
 * Mã QR của màn hình điểm danh theo mẫu 9 "Khung thẻ" bệnh viện chọn (quyết định 84): mức sửa lỗi cao nhất (H), chừa ô vuông ở
 * giữa cho logo (khoảng 5–6% diện tích mã, mức H sửa được 30%), ô bo góc, ba mắt định vị hình lá, đặt trong khung thẻ có dải
 * "ĐIỂM DANH" phía trên và lời nhắc phía dưới. Mọi kích thước tính theo ô mã (1 = một ô).
 */
export const STATION_QR_QUIET = 4
/** Khung thẻ: lề trắng hai bên, dải tiêu đề, phần lời nhắc (ô mã). */
export const STATION_CARD = { pad: 3, head: 9, foot: 8 } as const

/**
 * Dấu ở giữa mã khi bệnh viện chưa tải logo (hệ tọa độ 32×32): ô xanh ngọc bo góc, chữ thập trắng ĐẶC gồm hai thanh. Không
 * dùng chữ thập chỉ có viền như dấu trên menu: nền đậm – viền trắng – lõi đậm của chữ thập viền tạo tỉ lệ 1:1:3:1:1 giống ô
 * định vị ở góc mã, làm bộ đọc trên điện thoại nhận nhầm và không đọc được mã.
 */
export const STATION_MARK = {
  size: 32,
  radius: 9,
  armRadius: 1.5,
  arms: [
    { x: 12, y: 6, width: 8, height: 20 },
    { x: 6, y: 12, width: 20, height: 8 },
  ],
} as const

export interface StationQrModel {
  /** Số ô mỗi cạnh của mã (không kể vùng trắng). */
  count: number
  /** Ô vuông để trống ở giữa cho logo: ô bắt đầu (hàng và cột như nhau) và số ô mỗi cạnh. */
  hole: { start: number; size: number }
  /** Ô tối của mã. */
  dark: (row: number, col: number) => boolean
  /** Ô tối được vẽ bằng ô bo góc: không thuộc ba mắt định vị (vẽ riêng) và không nằm trong ô logo. */
  drawn: (row: number, col: number) => boolean
}

export function stationQrModel(text: string): StationQrModel {
  const qr = QrCode.encodeText(text, Ecc.HIGH)
  const count = qr.size
  // Ô logo rộng khoảng 23% cạnh mã, số ô lẻ để nằm chính giữa (cạnh mã luôn là số lẻ).
  let size = Math.round(count * 0.23)
  if (size % 2 === 0) {
    size += 1
  }
  const start = (count - size) / 2
  const eyes = [
    [0, 0],
    [0, count - 7],
    [count - 7, 0],
  ]
  const inEye = (row: number, col: number) => eyes.some(([r, c]) => row >= r && row < r + 7 && col >= c && col < c + 7)
  const inHole = (row: number, col: number) => row >= start && row < start + size && col >= start && col < start + size
  const dark = (row: number, col: number) => row >= 0 && col >= 0 && row < count && col < count && qr.getModule(col, row)
  return {
    count,
    hole: { start, size },
    dark,
    drawn: (row, col) => dark(row, col) && !inEye(row, col) && !inHole(row, col),
  }
}

const f = (value: number) => +value.toFixed(3)

/** Hình chữ nhật bo góc (theo chiều kim đồng hồ). */
export function roundedRect(x: number, y: number, w: number, h: number, r: number): string {
  const k = Math.min(r, w / 2, h / 2)
  return (
    `M${f(x + k)} ${f(y)}h${f(w - 2 * k)}a${f(k)} ${f(k)} 0 0 1 ${f(k)} ${f(k)}v${f(h - 2 * k)}` +
    `a${f(k)} ${f(k)} 0 0 1 ${f(-k)} ${f(k)}h${f(-(w - 2 * k))}a${f(k)} ${f(k)} 0 0 1 ${f(-k)} ${f(-k)}` +
    `v${f(-(h - 2 * k))}a${f(k)} ${f(k)} 0 0 1 ${f(k)} ${f(-k)}z`
  )
}

/** Hình lá: bo tròn góc trên trái và góc dưới phải. */
function leaf(x: number, y: number, s: number, r: number): string {
  return `M${f(x + r)} ${f(y)}h${f(s - r)}v${f(s - r)}a${f(r)} ${f(r)} 0 0 1 ${f(-r)} ${f(r)}h${f(-(s - r))}v${f(-(s - r))}a${f(r)} ${f(r)} 0 0 1 ${f(r)} ${f(-r)}z`
}

export interface StationQrDrawing {
  /** Khung thẻ (ô mã): rộng, cao. */
  width: number
  height: number
  /** Gốc của mã (góc trên trái vùng trắng) trong khung thẻ. */
  qrX: number
  qrY: number
  /** Cạnh mã kể cả vùng trắng. */
  qrSize: number
  modules: string
  eyeOuter: string
  eyeInner: string
  /** Tấm trắng sau logo và chỗ đặt logo, tính trong hệ tọa độ của mã (kể cả vùng trắng). */
  plate: string
  logo: { x: number; y: number; size: number }
}

/** Đường vẽ của mã theo mẫu 9 (tọa độ trong hệ của mã, gốc ở góc trên trái vùng trắng). */
export function stationQrDrawing(model: StationQrModel): StationQrDrawing {
  const q = STATION_QR_QUIET
  let modules = ''
  for (let row = 0; row < model.count; row++) {
    for (let col = 0; col < model.count; col++) {
      if (model.drawn(row, col)) {
        modules += roundedRect(col + q + 0.05, row + q + 0.05, 0.9, 0.9, 0.3)
      }
    }
  }
  const eyes = [
    [0, 0],
    [0, model.count - 7],
    [model.count - 7, 0],
  ]
  const eyeOuter = eyes.map(([r, c]) => leaf(c + q, r + q, 7, 2.6) + leaf(c + q + 1, r + q + 1, 5, 1.6)).join('')
  const eyeInner = eyes.map(([r, c]) => roundedRect(c + q + 2, r + q + 2, 3, 3, 0.9)).join('')
  const plateStart = model.hole.start + q + 0.6
  const plateSize = model.hole.size - 1.2
  const qrSize = model.count + 2 * q
  return {
    width: qrSize + 2 * STATION_CARD.pad,
    height: qrSize + STATION_CARD.head + STATION_CARD.foot + STATION_CARD.pad,
    qrX: STATION_CARD.pad,
    qrY: STATION_CARD.head,
    qrSize,
    modules,
    eyeOuter,
    eyeInner,
    plate: roundedRect(plateStart, plateStart, plateSize, plateSize, 2.2),
    logo: { x: plateStart + 1.5, y: plateStart + 1.5, size: plateSize - 3 },
  }
}
