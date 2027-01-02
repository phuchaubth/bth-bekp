/**
 * Ảnh watermark trên màn hình (quyết định 115): các dòng chữ và ảnh nền SVG lặp kín màn hình. Tách khỏi `ScreenWatermark.tsx` để file
 * component chỉ xuất component.
 */
import type { Dayjs } from 'dayjs'

/** Kích thước một ô watermark (điểm ảnh CSS); mỗi ô một dòng chữ ở giữa và nửa dòng ở hai mép dưới để các hàng so le. */
const TILE_WIDTH = 380
const TILE_HEIGHT = 220
/** Góc xoay (độ): chữ chạy chéo lên từ trái sang phải, như watermark trên PDF xuất. */
const ANGLE = -24
const FONT_SIZE = 14
const LINE_HEIGHT = 19
/** Dòng dài hơn thì cắt bớt để các ô không chồng lên nhau. */
const MAX_LINE_LENGTH = 42
const XML_ESCAPES: Record<string, string> = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;' }
const escapeXml = (text: string) => text.replace(/[&<>"']/g, (char) => XML_ESCAPES[char])
const shorten = (line: string) => (line.length > MAX_LINE_LENGTH ? `${line.slice(0, MAX_LINE_LENGTH - 1)}…` : line)

/** Các dòng chữ của watermark: họ tên · tên đăng nhập, rồi ngày giờ. */
export function watermarkLines(fullName: string, userName: string, now: Dayjs): string[] {
  return [shorten(`${fullName.trim()} · ${userName.trim()}`), now.format('DD/MM/YYYY HH:mm')]
}

/** Màu chữ: nền sáng dùng chữ xám, nền tối (màn hình theo dõi treo tường) dùng chữ trắng; đều rất trong suốt. */
const INKS = {
  light: { color: 'rgb(96,96,96)', opacity: 0.16 },
  dark: { color: 'rgb(255,255,255)', opacity: 0.1 },
} as const

export type WatermarkTone = keyof typeof INKS

/**
 * Ảnh nền (CSS `url(...)`, SVG dạng data URL) lặp kín màn hình: các dòng chữ trong suốt, xoay chéo. Chữ được thoát ký tự XML, cả
 * ảnh được mã hóa URL nên tên người dùng có ký tự đặc biệt không làm hỏng ảnh hay CSS.
 */
export function watermarkImage(lines: readonly string[], tone: WatermarkTone = 'light'): string {
  const text = (x: number, y: number) =>
    `<text x="${x}" y="${y}" transform="rotate(${ANGLE} ${x} ${y})" text-anchor="middle">` +
    lines
      .map((line, i) => `<tspan x="${x}" dy="${i === 0 ? -((lines.length - 1) * LINE_HEIGHT) / 2 : LINE_HEIGHT}">${escapeXml(line)}</tspan>`)
      .join('') +
    '</text>'
  const svg =
    `<svg xmlns="http://www.w3.org/2000/svg" width="${TILE_WIDTH}" height="${TILE_HEIGHT * 2}">` +
    `<g font-family="Segoe UI, Arial, Helvetica, sans-serif" font-size="${FONT_SIZE}" fill="${INKS[tone].color}" fill-opacity="${INKS[tone].opacity}">` +
    text(TILE_WIDTH / 2, TILE_HEIGHT / 2) +
    text(0, TILE_HEIGHT * 1.5) +
    text(TILE_WIDTH, TILE_HEIGHT * 1.5) +
    '</g></svg>'
  return `url("data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}")`
}
