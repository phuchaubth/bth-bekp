/** Nội dung đưa vào bộ nhớ tạm: `text` cho mọi phần mềm, `html` (chỉ kiểu một hàng Excel) cho bảng tính. */
export interface CopyContent {
  text: string
  html?: string
}

const ENTITIES: Record<string, string> = { '&': '&amp;', '<': '&lt;', '>': '&gt;' }

/**
 * Một hàng Excel: mỗi giá trị một ô, giá trị trống vẫn giữ một ô để các phiếu thẳng cột. Mỗi ô ghi rõ là "chữ" cho Excel
 * (`mso-number-format`) và cho LibreOffice (`sdnum`), nếu không thì số CCCD, số điện thoại mất số 0 đầu.
 */
export function excelRow(values: readonly string[]): CopyContent {
  // Xuống dòng, tab nằm trong một giá trị làm vỡ hàng, lệch cột: gộp thành một dấu cách.
  const cells = values.map((value) => value.replace(/\s+/g, ' ').trim())
  const html = cells.map(
    (cell) => `<td style="white-space:nowrap;mso-number-format:'\\@'" sdnum="0;0;@">${cell.replace(/[&<>]/g, (c) => ENTITIES[c])}</td>`,
  )
  return { text: cells.join('\t'), html: `<table><tr>${html.join('')}</tr></table>` }
}

/**
 * Chép vào bộ nhớ tạm; trình duyệt không cho thì trả `false`. Gọi thẳng trong lúc xử lý cú bấm hoặc phím; `doc` là trang chứa nút vừa
 * bấm (cửa sổ nhỏ có trang riêng). Lệnh chép của trang đi trước: xong ngay trong cú bấm, giữ nguyên `html`, không dời con trỏ khỏi nút.
 */
export async function copyContent(doc: Document, { text, html }: CopyContent): Promise<boolean> {
  const win = doc.defaultView
  if (!win) {
    return false
  }
  let filled = false
  const fill = (event: ClipboardEvent) => {
    if (event.clipboardData) {
      event.stopImmediatePropagation()
      event.preventDefault()
      event.clipboardData.setData('text/plain', text)
      if (html) {
        event.clipboardData.setData('text/html', html)
      }
      filled = true
    }
  }
  win.addEventListener('copy', fill, true)
  try {
    if (doc.execCommand('copy') && filled) {
      return true
    }
  } catch {
    // Trình duyệt đã bỏ lệnh chép của trang: dùng cách dưới.
  } finally {
    win.removeEventListener('copy', fill, true)
  }
  // Không có cú bấm nào vừa rồi: `navigator.clipboard` bật hộp hỏi quyền của trình duyệt rồi treo, nên báo không chép được luôn.
  if (win.navigator.userActivation?.isActive === false) {
    return false
  }
  try {
    const { clipboard } = win.navigator
    if (html && typeof ClipboardItem === 'function') {
      const blob = (type: string, content: string) => new Blob([content], { type })
      await clipboard.write([new ClipboardItem({ 'text/plain': blob('text/plain', text), 'text/html': blob('text/html', html) })])
    } else {
      await clipboard.writeText(text)
    }
    return true
  } catch {
    return false
  }
}
