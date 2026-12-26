import { Radio, Typography } from 'antd'
import type { KioskKeyboardChoice } from './kioskKeyboard'

const OPTIONS: { value: KioskKeyboardChoice; label: string }[] = [
  { value: 'auto', label: 'Tự động' },
  { value: 'device', label: 'Bàn phím của máy' },
  { value: 'app', label: 'Bàn phím trên màn hình' },
]

/**
 * Chọn bàn phím người bệnh dùng (quyết định 128), trong hộp dành cho nhân viên (giữ logo 3 giây). Tự động: điện thoại, máy tính
 * bảng dùng bàn phím của máy; máy tính (kiosk màn hình lớn) dùng bàn phím trên màn hình của phần mềm.
 */
export function KioskKeyboardSetting({
  choice,
  phoneOrTablet,
  onChange,
}: {
  choice: KioskKeyboardChoice
  /** Máy này được nhận là điện thoại, máy tính bảng (dùng khi để Tự động). */
  phoneOrTablet: boolean
  onChange: (choice: KioskKeyboardChoice) => void
}) {
  return (
    <section style={{ marginBottom: 16 }}>
      <Typography.Title level={5} id="kiosk-keyboard-title">
        Bàn phím cho người bệnh
      </Typography.Title>
      {/* Tên riêng cho nhóm: cùng hộp với nhóm chọn camera, hai nhóm trùng tên thì chọn bên này bỏ chọn bên kia. */}
      <Radio.Group
        aria-labelledby="kiosk-keyboard-title"
        name="kiosk-keyboard"
        optionType="button"
        buttonStyle="solid"
        size="large"
        value={choice}
        options={OPTIONS}
        onChange={(event) => onChange(event.target.value as KioskKeyboardChoice)}
      />
      <Typography.Paragraph type="secondary" style={{ marginTop: 8 }}>
        Tự động: điện thoại, máy tính bảng dùng bàn phím của máy; máy tính (kiosk màn hình lớn) dùng bàn phím trên màn hình. Máy
        này được nhận là {phoneOrTablet ? 'điện thoại hoặc máy tính bảng' : 'máy tính'}. Máy tính bảng có gắn máy quét thì chọn Bàn
        phím trên màn hình (nhiều máy ẩn bàn phím của máy khi có máy quét). Máy nhớ lựa chọn cho mọi lượt sau.
      </Typography.Paragraph>
    </section>
  )
}
