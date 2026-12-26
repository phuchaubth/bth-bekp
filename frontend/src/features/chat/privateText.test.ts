import { describe, expect, it } from 'vitest'
import { mergeBoxes, privateBoxes } from './privateText'

/** Đặt mỗi từ một chỗ riêng để tính ngược chỗ che ra từ. */
const hidden = (line: string) => {
  const words = line.split(' ').map((text, i) => ({ text, bbox: { x0: i * 100, y0: 0, x1: i * 100 + 90, y1: 20 } }))
  const boxes = privateBoxes(words)
  return words.filter((w) => boxes.some((b) => b.x <= w.bbox.x0 && b.x + b.width >= w.bbox.x1)).map((w) => w.text).join(' ')
}

describe('Nhận ra thông tin người bệnh trong chữ đọc từ hình (quyết định 153; dữ liệu giả lập)', () => {
  it.each([
    // Từ nhãn tới hết dòng, kể cả khi máy đọc sai vài chữ cái hoặc dính chữ.
    ['Họ và tên: Người Thử Một', 'Họ và tên: Người Thử Một'],
    ['tại khoa Họ vả fên: người thử', 'Họ vả fên: người thử'],
    ['Mãy tế: abc', 'Mãy tế: abc'],
    ['Địa chỉ: 12 đường Thử', 'Địa chỉ: 12 đường Thử'],
    ['PID: 12', 'PID: 12'],
    // Không có nhãn: số dài, số tách nhóm, ngày, họ tên.
    ['Mẫu 01234567 đã nhận', '01234567'],
    ['gọi 0900 000 000 nhé', '0900 000 000'],
    ['lúc 05-06-1980 nhé', '05-06-1980'],
    ['gặp Nguyễn Văn Thử ở phòng khám', 'Nguyễn Văn Thử'],
    ['gặp TRÂN VĂN THƯ” ở phòng khám', 'TRÂN VĂN THƯ”'],
    // Dòng trong danh sách: đã có mã hoặc ngày thì cụm viết hoa cũng là tên.
    ['01234567 Ông Thử 05/06/1980 Nam', '01234567 Ông Thử 05/06/1980'],
    ['01234567 LÊVĂNTHỬ 05/06/1980 Nam', '01234567 LÊVĂNTHỬ 05/06/1980'],
  ])('%s', (line, expected) => expect(hidden(line)).toBe(expected))

  it.each([
    'Trưởng khoa duyệt, áp dụng toàn viện', 'Hồ sơ gồm 3 bản, lưu ý ghi rõ giờ', 'Kali 6,8 mmol/L (3,5 - 5,0)', 'QUY TRÌNH RỬA TAY THƯỜNG QUY',
    'LƯU Ý QUAN TRỌNG', 'Natri 138 Kali 5,9 Clo 101', 'Đề nghị kiểm tra lại mẫu trong 30 phút',
  ])('không che: %s', (line) => expect(hidden(line)).toBe(''))

  it('hai lần đọc cùng một chỗ thì gộp, khác dòng thì không', () => {
    const box = { x: 10, y: 10, width: 50, height: 20 }
    expect(mergeBoxes([box, { ...box, x: 5, y: 12 }, { ...box, y: 40 }])).toEqual([{ x: 5, y: 10, width: 55, height: 22 }, { ...box, y: 40 }])
  })
})
