/** Thông báo toàn hệ thống dạng hộp thoại (quyết định 144). Nội dung là dữ liệu có cấu trúc, không phải HTML. */
export type AnnouncementKind = 'Update' | 'General'
export type AnnouncementStatus = 'Draft' | 'Scheduled' | 'Showing' | 'Expired' | 'Stopped'
export type AnnouncementTheme = 'blue' | 'green' | 'orange' | 'red' | 'purple' | 'pink'
export type TextColor = 'Red' | 'Orange' | 'Green' | 'Blue' | 'Purple' | 'Pink' | 'Gray'
export type TextSize = 'Small' | 'Large' | 'Huge'
export type ImageWidth = 'Small' | 'Medium' | 'Full'

export interface TextRun {
  text: string
  bold?: boolean
  italic?: boolean
  underline?: boolean
  color?: TextColor | null
  size?: TextSize | null
}

export interface AnnouncementBlock {
  type: 'Paragraph' | 'Heading' | 'Bullet' | 'Image'
  align?: 'Left' | 'Center'
  runs?: TextRun[] | null
  imageId?: string | null
  width?: ImageWidth | null
}

/** Phần hiện trong hộp thông báo. */
export interface AnnouncementContent {
  title: string
  icon: string | null
  theme: AnnouncementTheme
  blocks: AnnouncementBlock[]
}
