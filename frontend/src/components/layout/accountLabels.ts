/** Khoa của tài khoản trên một dòng (menu bên trái): một khoa, "Khoa A và 2 khoa khác", hoặc Toàn viện. */
export function departmentSummary(names: string[]): string {
  if (names.length === 0) {
    return 'Toàn viện'
  }
  return names.length === 1 ? names[0] : `${names[0]} và ${names.length - 1} khoa khác`
}

/** Chữ viết tắt trên ảnh đại diện: chữ đầu của từ đầu và từ cuối ("Điều dưỡng Demo" → "ĐD"); tên một từ lấy hai chữ đầu. */
export function nameInitials(fullName: string | undefined): string {
  const words = (fullName ?? '').trim().split(/\s+/).filter(Boolean)
  if (words.length === 0) {
    return ''
  }
  const first = [...words[0]]
  const last = words.length > 1 ? [...words[words.length - 1]][0] : (first[1] ?? '')
  return `${first[0]}${last}`.toLocaleUpperCase('vi')
}
