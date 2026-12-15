import { BarcodeFormat, Result, type BinaryBitmap, type BitMatrix, type DecodeHintType } from '@zxing/library'
import Decoder from '@zxing/library/esm/core/qrcode/decoder/Decoder'
import Detector from '@zxing/library/esm/core/qrcode/detector/Detector'
import FinderPatternFinder from '@zxing/library/esm/core/qrcode/detector/FinderPatternFinder'

/** Che rộng 4,5 ô quanh tâm ô định vị bị nghi: phủ trọn ô định vị 7×7 ô và một ô lề. */
const HIDE_RADIUS_MODULES = 4.5

/**
 * Đọc lại khi bộ đọc nhận nhầm hình ở giữa mã là ô định vị (quyết định 84).
 *
 * Mã QR điểm danh có logo ở giữa. Logo có hình vòng lồng nhau (vòng đậm, vòng sáng, lõi đậm) trông giống ô định vị ở góc mã:
 * thư viện đọc chọn nhầm logo làm một trong ba ô định vị, dựng sai lưới ô và không đọc được, dù mã vẫn đủ ô để sửa lỗi.
 * Hàm này lấy ba ô định vị thư viện đã chọn, che trắng từng ô một trên ảnh đen trắng rồi dò lại: che đúng ô nhầm (logo) thì
 * thư viện tìm ra ô định vị thật còn lại và đọc được. Logo nằm trong vùng mã đã chừa trống nên che logo không mất ô dữ liệu.
 * Mã đọc ra vẫn qua bước kiểm tra sửa lỗi Reed–Solomon như bình thường, nên không có chuyện đọc ra nội dung sai.
 *
 * Trả về null khi không tìm thấy ô định vị nào hoặc che ô nào cũng không đọc được.
 */
export function decodeHidingFinders(bitmap: BinaryBitmap, hints: Map<DecodeHintType, unknown>): Result | null {
  let matrix: BitMatrix
  let chosen
  try {
    matrix = bitmap.getBlackMatrix()
    chosen = new FinderPatternFinder(matrix, { foundPossibleResultPoint: () => undefined }).find(hints)
  } catch {
    return null
  }
  const patterns = [chosen.getTopLeft(), chosen.getTopRight(), chosen.getBottomLeft()]
  const average = patterns.reduce((sum, pattern) => sum + pattern.getEstimatedModuleSize(), 0) / patterns.length
  // Ô có cỡ ô lệch nhiều nhất so với hai ô kia dễ là ô nhầm nhất: che ô đó trước.
  patterns.sort(
    (a, b) => Math.abs(b.getEstimatedModuleSize() - average) - Math.abs(a.getEstimatedModuleSize() - average),
  )
  for (const pattern of patterns) {
    const hidden = matrix.clone()
    const radius = Math.ceil(pattern.getEstimatedModuleSize() * HIDE_RADIUS_MODULES)
    const centerX = Math.floor(pattern.getX())
    const centerY = Math.floor(pattern.getY())
    const right = Math.min(matrix.getWidth() - 1, centerX + radius)
    const bottom = Math.min(matrix.getHeight() - 1, centerY + radius)
    for (let y = Math.max(0, centerY - radius); y <= bottom; y++) {
      for (let x = Math.max(0, centerX - radius); x <= right; x++) {
        hidden.unset(x, y)
      }
    }
    try {
      const detected = new Detector(hidden).detect(hints)
      const decoded = new Decoder().decodeBitMatrix(detected.getBits(), hints)
      return new Result(decoded.getText(), decoded.getRawBytes(), decoded.getNumBits(), detected.getPoints(), BarcodeFormat.QR_CODE)
    } catch {
      // Che nhầm ô định vị thật: thử ô tiếp theo.
    }
  }
  return null
}
