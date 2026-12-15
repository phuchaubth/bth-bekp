import { describe, expect, it } from 'vitest'
import { departmentSummary, nameInitials } from './accountLabels'

describe('Tài khoản trên menu bên trái (quyết định 73)', () => {
  it('khoa: một khoa, nhiều khoa (khoa chính đứng đầu), không gắn khoa là Toàn viện', () => {
    expect(departmentSummary(['Khoa Nội tổng hợp'])).toBe('Khoa Nội tổng hợp')
    expect(departmentSummary(['Khoa Nội tổng hợp', 'Khoa Khám bệnh', 'Khoa Ngoại'])).toBe('Khoa Nội tổng hợp và 2 khoa khác')
    expect(departmentSummary([])).toBe('Toàn viện')
  })

  it('chữ viết tắt: chữ đầu của từ đầu và từ cuối, viết hoa có dấu; tên một từ lấy hai chữ đầu; không tên thì rỗng', () => {
    expect(nameInitials('Điều dưỡng Demo')).toBe('ĐD')
    expect(nameInitials('  bác sĩ   ánh  ')).toBe('BÁ')
    expect(nameInitials('Ánh')).toBe('ÁN')
    expect(nameInitials('A')).toBe('A')
    expect(nameInitials('')).toBe('')
    expect(nameInitials(undefined)).toBe('')
  })
})
