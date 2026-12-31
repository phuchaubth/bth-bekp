import { Bilingual } from './Bilingual'

/**
 * Lời giải thích của một lựa chọn (quyết định 203, ví dụ người bệnh trả những khoản nào), chữ nhỏ ngay dưới tên lựa chọn. Với trình đọc
 * màn hình, tên lựa chọn vẫn ngắn; lời giải thích nối vào ô chọn bằng `aria-describedby` trỏ tới `id`.
 */
export function OptionNote({ id, text }: { id: string; text: string }) {
  return (
    <span id={id} className="option-note" aria-hidden="true">
      <Bilingual text={text} />
    </span>
  )
}
