import { Button } from 'antd'
import type { CSSProperties } from 'react'

const SHOWN: CSSProperties = { alignSelf: 'flex-start' }
const KEPT: CSSProperties = { ...SHOWN, visibility: 'hidden' }

/**
 * Nút "Điểm chỉ thay chữ ký" ngay dưới khung ký tay ở chế độ ký trên máy tính Windows của bệnh viện (quyết định 132). Chỗ của nút
 * được giữ từ lúc biết trình duyệt cho phép kết nối chương trình điểm chỉ: nút chưa có (đang chờ máy đọc trả lời) hay không còn
 * (máy đọc lỗi, máy chủ từ chối) thì ẩn mà vẫn chiếm chỗ (`offered` = false), để thông báo và nút xác nhận bên dưới không dịch chỗ
 * khi người bệnh đang ký.
 */
export function FingerprintOffer({ offered, disabled, onStart }: { offered: boolean; disabled: boolean; onStart: () => void }) {
  return (
    <Button
      size="large"
      disabled={disabled || !offered}
      onClick={onStart}
      aria-hidden={offered ? undefined : true}
      tabIndex={offered ? undefined : -1}
      style={offered ? SHOWN : KEPT}
    >
      Điểm chỉ thay chữ ký
    </Button>
  )
}
