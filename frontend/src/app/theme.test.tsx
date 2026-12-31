import { render, screen } from '@testing-library/react'
import { Button, Checkbox, ConfigProvider, DatePicker, Input, InputNumber, Radio, Select, theme } from 'antd'
import { describe, expect, it } from 'vitest'
import { appTheme, CONFIRM_ORANGE, FIELD_BORDER, PAGE_BG } from './theme'

function luminance(hex: string) {
  const [r, g, b] = [1, 3, 5].map((at) => {
    const value = parseInt(hex.slice(at, at + 2), 16) / 255
    return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

function contrast(a: string, b: string) {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (light + 0.05) / (dark + 0.05)
}

describe('Viền ô nhập liệu (quyết định 166)', () => {
  it('đạt ít nhất 3:1 trên nền trắng và nền trang', () => {
    expect(contrast(FIELD_BORDER, '#ffffff')).toBeGreaterThanOrEqual(3)
    expect(contrast(FIELD_BORDER, PAGE_BG)).toBeGreaterThanOrEqual(3)
  })

  it('áp dụng cho mọi loại ô nhập, không đổi viền chung của nút và bảng', () => {
    for (const name of ['Input', 'InputNumber', 'Select', 'DatePicker', 'Checkbox', 'Radio'] as const) {
      expect(appTheme.components?.[name]).toMatchObject({ colorBorder: FIELD_BORDER })
    }
    expect(theme.getDesignToken(appTheme).colorBorder).not.toBe(FIELD_BORDER)
  })

  it('các ô vẫn hiện bình thường với bộ màu của phần mềm', () => {
    render(
      <ConfigProvider theme={appTheme}>
        <Input aria-label="Chữ" />
        <InputNumber aria-label="Số" />
        <Select aria-label="Chọn" />
        <DatePicker aria-label="Ngày" />
        <Checkbox>Đánh dấu</Checkbox>
        <Radio>Một</Radio>
        <Button>Lưu</Button>
      </ConfigProvider>,
    )
    expect(screen.getByLabelText('Chữ')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lưu' })).toBeInTheDocument()
  })
})

describe('Nút Xác nhận trên danh sách phiếu (quyết định 199)', () => {
  it('chữ trắng đọc rõ trên cả ba sắc cam: lúc thường, lúc rê chuột, lúc bấm', () => {
    for (const orange of CONFIRM_ORANGE) expect(contrast(orange, '#ffffff')).toBeGreaterThanOrEqual(4.5)
  })
})
