import { Button, Flex, Typography } from 'antd'
import { useEffect, useRef, useState } from 'react'
import { checkFingerprintGate, type FingerprintGate, type FingerprintGateReason } from './fingerprintHelper'

/**
 * Nơi hiện dòng "Máy đọc vân tay": hộp dành cho nhân viên của kiosk (quyết định 130), hay hộp chuyển máy tính của nhân viên sang
 * chế độ ký (quyết định 132). Kết quả kiểm tra như nhau, chỉ khác câu chữ nói về máy.
 */
export type FingerprintStatusPlace = 'kiosk' | 'staffPc'

const PLACES: Record<FingerprintStatusPlace, { titleId: string; idle: string; notWindows: string; note: string }> = {
  kiosk: {
    titleId: 'kiosk-fingerprint-title',
    idle: 'Bấm “Kiểm tra” để xem kiosk này điểm chỉ được chưa.',
    notWindows: 'Chỉ dùng trên kiosk Windows',
    note: 'Nút “Điểm chỉ thay chữ ký” chỉ có trên kiosk Windows đã cài chương trình điểm chỉ, cắm máy đọc SecuGen và được máy chủ bật. Kiểm tra không lấy dấu vân tay.',
  },
  staffPc: {
    titleId: 'signing-fingerprint-title',
    idle: 'Bấm “Kiểm tra” để xem máy này điểm chỉ được chưa.',
    notWindows: 'Chỉ dùng trên máy tính Windows',
    note: 'Màn hình ký có thêm nút “Điểm chỉ thay chữ ký” khi máy tính Windows này đã cài chương trình điểm chỉ và cắm máy đọc SecuGen. Chỉ người bệnh tự ký mới điểm chỉ được; người đại diện ký tay. Kiểm tra không lấy dấu vân tay. Máy đọc chưa sẵn sàng vẫn bắt đầu ký được: người bệnh ký tay.',
  },
}

/** Lý do chưa có nút "Điểm chỉ thay chữ ký", theo thứ tự màn hình ký kiểm tra. */
const REASONS: Record<Exclude<FingerprintGateReason, 'not_windows'>, string> = {
  disabled: 'Chưa bật trên máy chủ',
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
 * Dòng "Máy đọc vân tay" dành cho nhân viên: bấm "Kiểm tra" để biết vì sao máy này chưa có nút điểm chỉ. Kiểm tra giống lúc mở màn
 * hình ký: không hiện hộp xin quyền của trình duyệt, không lấy dấu; chỉ chạy khi nhân viên bấm. `enabled`: máy chủ đã bật điểm chỉ
 * (nơi dùng chỉ hiện dòng này khi đã bật; `false` chỉ còn để test lý do "chưa bật").
 */
export function FingerprintStatus({ enabled, place }: { enabled: boolean; place: FingerprintStatusPlace }) {
  const [result, setResult] = useState<FingerprintGate | 'checking' | null>(null)
  const running = useRef<AbortController | null>(null)
  useEffect(() => () => running.current?.abort(), [])
  const wording = PLACES[place]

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
      ? wording.idle
      : result === 'checking'
        ? 'Đang kiểm tra…'
        : result.ok
          ? `Sẵn sàng (${result.readerModel})`
          : result.reason === 'not_windows'
            ? wording.notWindows
            : REASONS[result.reason]

  return (
    <section style={{ marginBottom: 16 }}>
      <Typography.Title level={5} id={wording.titleId}>
        Máy đọc vân tay
      </Typography.Title>
      <Flex gap={12} align="center" wrap>
        <Typography.Text role="status" aria-labelledby={wording.titleId}>
          {text}
        </Typography.Text>
        <Button loading={result === 'checking'} onClick={() => void check()}>
          Kiểm tra
        </Button>
      </Flex>
      <Typography.Paragraph type="secondary" style={{ marginTop: 8 }}>
        {wording.note}
      </Typography.Paragraph>
    </section>
  )
}
