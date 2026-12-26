import type { CSSProperties } from 'react'
import type { AnnouncementStatus, AnnouncementTheme, ImageWidth, TextColor, TextRun, TextSize } from '../../api/announcements'

/** Màu chữ cho chọn: đều đủ tương phản trên nền trắng (từ 4,5:1). */
export const TEXT_COLORS: Record<TextColor, { hex: string; label: string }> = {
  Red: { hex: '#c41d1d', label: 'Đỏ' },
  Orange: { hex: '#b45309', label: 'Cam' },
  Green: { hex: '#237804', label: 'Xanh lá' },
  Blue: { hex: '#0958d9', label: 'Xanh dương' },
  Purple: { hex: '#722ed1', label: 'Tím' },
  Pink: { hex: '#c41d7f', label: 'Hồng' },
  Gray: { hex: '#595959', label: 'Xám' },
}

/** Cỡ chữ theo từ khóa CSS: lệnh cỡ chữ của trình duyệt trong khung soạn cũng ghi đúng các từ khóa này. */
export const TEXT_SIZES: Record<TextSize, { css: string; command: string; label: string }> = {
  Small: { css: 'small', command: '2', label: 'Nhỏ' },
  Large: { css: 'x-large', command: '5', label: 'Lớn' },
  Huge: { css: 'xx-large', command: '6', label: 'Rất lớn' },
}

export const IMAGE_WIDTHS: Record<ImageWidth, { css: string; label: string }> = {
  Small: { css: '30%', label: 'Nhỏ' },
  Medium: { css: '60%', label: 'Vừa' },
  Full: { css: '100%', label: 'Rộng hết khung' },
}

export const THEMES: Record<AnnouncementTheme, { background: string; solid: string; label: string }> = {
  blue: { background: 'linear-gradient(120deg, #0958d9, #1677ff)', solid: '#0958d9', label: 'Xanh dương' },
  green: { background: 'linear-gradient(120deg, #237804, #389e0d)', solid: '#237804', label: 'Xanh lá' },
  orange: { background: 'linear-gradient(120deg, #ad4e00, #d46b08)', solid: '#ad4e00', label: 'Cam' },
  red: { background: 'linear-gradient(120deg, #a8071a, #cf1322)', solid: '#a8071a', label: 'Đỏ' },
  purple: { background: 'linear-gradient(120deg, #531dab, #722ed1)', solid: '#531dab', label: 'Tím' },
  pink: { background: 'linear-gradient(120deg, #9e1068, #c41d7f)', solid: '#c41d7f', label: 'Hồng' },
}

export const STATUS_TAGS: Record<AnnouncementStatus, { label: string; color: string }> = {
  Draft: { label: 'Bản nháp', color: 'default' },
  Scheduled: { label: 'Chờ tới giờ', color: 'blue' },
  Showing: { label: 'Đang hiện', color: 'green' },
  Expired: { label: 'Đã hết hạn', color: 'default' },
  Stopped: { label: 'Đã dừng', color: 'orange' },
}

/** Biểu tượng cho chọn nhanh; gõ hoặc dán emoji khác vào nội dung cũng được. */
export const EMOJI_GROUPS: { label: string; items: string[] }[] = [
  { label: 'Thông báo', items: ['📢', '🔔', '📣', '⭐', '✨', '🎉', '🎊', '🎁', '🚀', '🆕', '💡', '📌', '📅', '⏰', '✅', '⚠️', '❗', '🛠️', '💻', '📱'] },
  { label: 'Dễ thương', items: ['🐻', '🐼', '🐰', '🐱', '🐶', '🦊', '🐨', '🐣', '🐥', '🐧', '🦄', '🐝', '🦋', '🌸', '🌼', '🌻', '🍀', '🌈', '☀️', '🎈'] },
  { label: 'Cảm xúc', items: ['😀', '😄', '😊', '🥰', '😍', '🤗', '😎', '🥳', '🤩', '😉', '🙏', '👏', '👍', '💪', '🤝', '❤️', '💖', '💙', '💚', '💯'] },
  { label: 'Bệnh viện, ngày lễ', items: ['🏥', '👩‍⚕️', '👨‍⚕️', '💊', '💉', '🩺', '🚑', '🧪', '🎄', '🎅', '🧧', '🌙', '🎂', '🌹', '🏆', '⚽', '🍰', '☕', '🍉', '🎵'] },
]

export function runStyle(run: TextRun): CSSProperties {
  return {
    fontWeight: run.bold ? 700 : undefined,
    fontStyle: run.italic ? 'italic' : undefined,
    textDecoration: run.underline ? 'underline' : undefined,
    color: run.color ? TEXT_COLORS[run.color]?.hex : undefined,
    fontSize: run.size ? TEXT_SIZES[run.size]?.css : undefined,
  }
}
