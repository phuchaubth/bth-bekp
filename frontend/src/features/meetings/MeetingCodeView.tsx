import dayjs from 'dayjs'
import { MEETING_LIMITS, type MeetingCode } from '../../api/meetings'
import { StationQrCard } from '../attendance/StationQrCard'
import { codeSecondsLeft, meetingQrUrl } from './meetingCheckIn'
import { lateRuleText, meetingWhen } from './meetingHelpers'

const INK = '#12343b'
const MUTED = '#4d6b70'

/**
 * Mã điểm danh của một cuộc họp (quyết định 85b) trên màn hình phòng họp hoặc máy chiếu: tên (họp kín trên màn hình phòng chỉ "Họp
 * kín"), giờ, phòng; trong giờ điểm danh là mã QR khung thẻ (đổi mỗi 30 giây và ngay khi có người quét: mã dùng một lần, quyết định 94), lời nhắc, thời gian đổi mã, số người đã điểm danh;
 * chưa đến giờ thì giờ mở điểm danh.
 */
export function MeetingCodeView({
  code,
  receivedAtMs,
  nowMs,
  logoUrl,
  qrWidth,
}: {
  code: MeetingCode
  receivedAtMs: number
  nowMs: number
  logoUrl: string | null
  qrWidth: number
}) {
  const place = [code.roomName, code.location].filter(Boolean).join(' – ')
  const notYet = Date.parse(code.serverTimeUtc) + (nowMs - receivedAtMs) < Date.parse(code.opensAtUtc)
  return (
    <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 12, textAlign: 'center' }}>
      <div style={{ fontSize: 'clamp(22px, 3vw, 38px)', fontWeight: 700, color: INK, maxWidth: 1000 }}>{code.title}</div>
      <div style={{ fontSize: 'clamp(16px, 2vw, 24px)', color: INK }}>
        {meetingWhen(code.startsAtUtc, code.endsAtUtc)}
        {place ? ` · ${place}` : ''}
        {code.departmentName ? ` · ${code.departmentName}` : ''}
      </div>
      {code.open && code.code ? (
        <>
          <div style={{ borderRadius: 18, boxShadow: '0 4px 24px rgba(18, 52, 59, 0.12)' }}>
            <StationQrCard value={meetingQrUrl(code)} width={qrWidth} logoUrl={logoUrl} label={`Mã QR điểm danh họp ${code.title}`} heading="ĐIỂM DANH HỌP" />
          </div>
          <div style={{ fontSize: 'clamp(16px, 2vw, 24px)', color: INK, maxWidth: 820 }}>
            Mở camera hoặc trang <strong>Điểm danh họp</strong> trên điện thoại đã đăng ký (đang dùng Wi-Fi của bệnh viện) và quét mã.
          </div>
          <div style={{ fontSize: 18, color: MUTED }} aria-live="polite">
            Mã dùng một lần, có người quét là đổi mã mới · Mã đổi sau {codeSecondsLeft(code, receivedAtMs, nowMs)} giây · Đã điểm danh {code.present}/{code.expected} người · {code.startedAtUtc ? lateRuleText(code.startedAtUtc, code.lateAfterMinutes) : 'Chờ thư ký bấm Bắt đầu họp'}
          </div>
        </>
      ) : (
        <div role="status" style={{ fontSize: 'clamp(18px, 2.4vw, 28px)', color: INK, maxWidth: 820, padding: '24px 0' }}>
          {notYet
            ? `Điểm danh mở lúc ${dayjs(code.opensAtUtc).format('HH:mm')} (${MEETING_LIMITS.checkInOpensBefore} phút trước giờ họp).`
            : 'Đã hết giờ điểm danh bằng mã: thư ký điểm danh trên danh sách.'}
        </div>
      )}
    </div>
  )
}
