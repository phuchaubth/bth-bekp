import { describe, expect, it } from 'vitest'
import { departments } from '../../test/fixtures'
import { templateScopeLabel, templateScopeOptions } from './templateScope'

describe('Phạm vi của mẫu phiếu', () => {
  it('ghi tên khoa; chưa tải được danh mục thì ghi "Một khoa"', () => {
    expect(templateScopeLabel(null, departments)).toBe('Toàn viện')
    expect(templateScopeLabel('d-noi', departments)).toBe('Khoa Nội tổng hợp')
    expect(templateScopeLabel('d-noi', undefined)).toBe('Một khoa')
  })

  it('khoa đã ngưng chỉ còn trong danh sách khi mẫu đang gán cho khoa đó; chưa tải được danh mục vẫn giữ khoa đang gán', () => {
    const labels = (current: string | null, list = departments as typeof departments | undefined) =>
      templateScopeOptions(current, list).map((o) => o.label)
    expect(labels(null)).toEqual(['Toàn viện', 'Khoa Khám bệnh', 'Khoa Nội tổng hợp'])
    expect(labels('d-cu')).toEqual(['Toàn viện', 'Khoa Khám bệnh', 'Khoa Nội tổng hợp', 'Khoa Cũ (ngưng)'])
    expect(templateScopeOptions('d-noi', undefined)).toEqual([
      { value: '', label: 'Toàn viện' },
      { value: 'd-noi', label: 'Một khoa' },
    ])
  })
})
