/** Trang Hỗ trợ: hướng dẫn sử dụng trong phần mềm (quyết định 79). */
export const HELP_PATH = '/ho-tro'

/** Địa chỉ trang Hỗ trợ mở đúng mục. */
export function helpUrl(topic: string): string {
  return `${HELP_PATH}?muc=${encodeURIComponent(topic)}`
}
