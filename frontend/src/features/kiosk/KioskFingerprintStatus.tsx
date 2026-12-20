import { Button, Flex, Typography } from 'antd'
import { useEffect, useRef, useState } from 'react'
import { checkFingerprintGate, type FingerprintGate, type FingerprintGateReason } from './fingerprintHelper'

/** Lý do chưa có nút "Điểm chỉ thay chữ ký", theo thứ tự kiosk kiểm tra. */
const REASONS: Record<FingerprintGateReason, string> = {
  disabled: 'Chưa bật trên máy chủ',
  not_windows: 'Chỉ dùng trên kiosk Windows',
  no_permission: 'Trình duyệt chưa được phép kết nối máy đọc (cần chính sách trình duyệt)',
  csp: 'Trang web chưa cho phép kết nối máy đọc (CSP trên máy chủ)',
  unreachable: 'Không kết nối được chương trình điểm chỉ trên máy này',
  contract: 'Chương trình điểm chỉ khác phiên bản',
  busy: 'Máy đọc đang bận (đang lấy dấu), bấm “Kiểm tra” lại sau vài giây',
  reader_missing: 'Chưa cắm máy đọc',
  sdk_missing: 'Chưa cài thư viện SecuGen',
  reader_error: 'Máy đọc báo lỗi',
}

/**
 * Dòng "Máy đọc vân tay" trong hộp dành cho nhân viên (quyết định 130): bấm "Kiểm tra" để biết vì sao kiosk này chưa có nút điểm
 * chỉ. Kiểm tra giống lúc mở màn hình ký: không hiện hộp xin quyền của trình duyệt, không lấy dấu; chỉ chạy khi nhân viên bấm.
 * Trang kiosk chỉ hiện dòng này khi máy chủ đã bật điểm chỉ (`enabled` luôn đúng ở đó; `false` chỉ còn để test lý do "chưa bật").
 */
export function KioskFingerprintStatus({ enabled }: { enabled: boolean }) {
  const [result, setResult] = useState<FingerprintGate | 'checking' | null>(null)
  const running = useRef<AbortController | null>(null)
  useEffect(() => () => running.current?.abort(), [])

  const check = async () => {
    running.current?.abort()
    const controller = new AbortController()
    running.current = controller
    setResult('checking')
    try {
      const gate = await checkFingerprintGate(enabled, controller.signal, { detectCsp: true })
      if (!controller.signal.aborted) {
        setResult(gate)
      }
    } catch {
      if (!controller.signal.aborted) {
        setResult({ ok: false, reason: 'unreachable' })
      }
    }
  }

  const text =
    result === null
      ? 'Bấm “Kiểm tra” để xem kiosk này điểm chỉ được chưa.'
      : result === 'checking'
        ? 'Đang kiểm tra…'
        : result.ok
          ? `Sẵn sàng (${result.readerModel})`
          : REASONS[result.reason]

  return (
    <section style={{ marginBottom: 16 }}>
      <Typography.Title level={5} id="kiosk-fingerprint-title">
        Máy đọc vân tay
      </Typography.Title>
      <Flex gap={12} align="center" wrap>
        <Typography.Text role="status" aria-labelledby="kiosk-fingerprint-title">
          {text}
        </Typography.Text>
        <Button loading={result === 'checking'} onClick={() => void check()}>
          Kiểm tra
        </Button>
      </Flex>
      <Typography.Paragraph type="secondary" style={{ marginTop: 8 }}>
        Nút “Điểm chỉ thay chữ ký” chỉ có trên kiosk Windows đã cài chương trình điểm chỉ, cắm máy đọc SecuGen và được máy chủ
        bật. Kiểm tra không lấy dấu vân tay.
      </Typography.Paragraph>
    </section>
  )
}
