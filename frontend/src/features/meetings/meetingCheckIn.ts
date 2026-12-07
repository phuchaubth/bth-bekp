import dayjs from 'dayjs'
import { CODE_REFRESH_MS, qrSeqFromParam } from '../attendance/punchDevice'
import type { MeetingAttendance, MeetingCode, MeetingPersonalCode, MeetingPersonalQrInput, MeetingQrInput } from '../../api/meetings'

/**
 * Điểm danh họp (quyết định 85b): đường dẫn, nội dung mã QR, thời gian tải lại mã, chữ hiển thị điểm danh. Mã của cuộc họp là địa chỉ
 * trang Điểm danh họp (quét bằng camera của điện thoại thì mở thẳng trang này); mã cá nhân là chuỗi riêng, chỉ thư ký quét trong
 * phần mềm.
 */

/** Trang điểm danh họp của người dự (quét mã tại phòng họp, mã cá nhân). */
export const MEETING_CHECKIN_PATH = '/phong-hop/diem-danh'

/** Màn hình đặt tại phòng họp: toàn màn hình, không có menu. */
export const MEETING_SCREEN_PATH = '/man-hinh-phong-hop'

/** Mã điểm danh của một cuộc họp mở trên máy chiếu (người tổ chức, thư ký): toàn màn hình, không có menu. */
export const MEETING_CODE_ROUTE = '/phong-hop/ma-diem-danh/:id'
export const meetingCodePath = (id: string) => `/phong-hop/ma-diem-danh/${id}`

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const CODE = /^[0-9a-f]{20}$/i
const PERSONAL_PREFIX = 'DDHOP'

/** Địa chỉ đưa vào mã QR của cuộc họp (?h=cuộc họp&s=bước&m=mã&n=số thứ tự). */
export function meetingQrUrl(code: Pick<MeetingCode, 'meetingId' | 'step' | 'code' | 'seq'>, origin: string = window.location.origin): string {
  const params = new URLSearchParams({ h: code.meetingId, s: String(code.step ?? ''), m: code.code ?? '', n: String(code.seq ?? 0) })
  return `${origin}${MEETING_CHECKIN_PATH}?${params.toString()}`
}

/** Mã của cuộc họp trong địa chỉ trang; null khi thiếu hoặc sai dạng. */
export function meetingQrFromParams(params: URLSearchParams): MeetingQrInput | null {
  const meetingId = params.get('h') ?? ''
  const step = Number(params.get('s'))
  const code = params.get('m') ?? ''
  const seq = qrSeqFromParam(params.get('n'))
  return GUID.test(meetingId) && CODE.test(code) && Number.isSafeInteger(step) && step > 0 && seq !== null ? { meetingId, step, code, seq } : null
}

/** Nội dung mã QR vừa quét bằng camera trong phần mềm: địa chỉ trang Điểm danh họp có mã của cuộc họp. */
export function parseMeetingQr(raw: string): MeetingQrInput | null {
  try {
    const url = new URL(raw.trim(), window.location.origin)
    return url.pathname === MEETING_CHECKIN_PATH ? meetingQrFromParams(url.searchParams) : null
  } catch {
    return null
  }
}

/** Nội dung mã cá nhân: DDHOP:tài khoản:bước:mã:số thứ tự. */
export function personalQrText(code: Pick<MeetingPersonalCode, 'userId' | 'step' | 'code' | 'seq'>): string {
  return `${PERSONAL_PREFIX}:${code.userId}:${code.step}:${code.code}:${code.seq}`
}

/** Mã cá nhân thư ký vừa quét; null khi không phải mã cá nhân điểm danh họp. */
export function parsePersonalQr(raw: string): MeetingPersonalQrInput | null {
  const parts = raw.trim().split(':')
  // Mã cũ (trước quyết định 94) không có số thứ tự: 4 phần, số thứ tự 0.
  if ((parts.length !== 4 && parts.length !== 5) || parts[0] !== PERSONAL_PREFIX) {
    return null
  }
  const [, userId, stepText, code, seqText] = parts
  const step = Number(stepText)
  const seq = qrSeqFromParam(seqText ?? null)
  return GUID.test(userId) && CODE.test(code) && Number.isSafeInteger(step) && step > 0 && seq !== null ? { userId, step, code, seq } : null
}

/** Số giây còn lại đến khi mã đổi, theo giờ máy chủ lúc tải mã. */
export function codeSecondsLeft(code: { expiresAtUtc: string | null; serverTimeUtc: string }, receivedAtMs: number, nowMs: number): number {
  if (!code.expiresAtUtc) {
    return 0
  }
  const remainingMs = Date.parse(code.expiresAtUtc) - Date.parse(code.serverTimeUtc) - (nowMs - receivedAtMs)
  return Math.max(0, Math.ceil(remainingMs / 1000))
}

/**
 * Lúc tải lại mã: đang mở điểm danh thì mỗi giây (mã dùng một lần, quyết định 94: có người điểm danh thì hiện ngay mã mới); chưa mở
 * thì lúc mở (nhiều nhất 30 giây, để số người và lịch luôn mới); chưa có mã thì 5 giây.
 */
export function nextMeetingCodeRefreshMs(
  code: { open: boolean; expiresAtUtc: string | null; serverTimeUtc: string; stepSeconds: number; opensAtUtc?: string } | null | undefined,
): number {
  if (!code) {
    return 5000
  }
  if (code.open && code.expiresAtUtc) {
    return CODE_REFRESH_MS
  }
  const untilOpen = code.opensAtUtc ? Date.parse(code.opensAtUtc) - Date.parse(code.serverTimeUtc) + 300 : Number.POSITIVE_INFINITY
  return Math.min(Math.max(untilOpen, 1000), 30_000)
}

/** "Có mặt 07:28", "Đi trễ 12 phút (07:42)", "Vắng", "Chưa điểm danh". */
export function checkInText(status: MeetingAttendance | null | undefined, checkedInAtUtc: string | null | undefined, lateMinutes: number): string {
  if (status === 'Present') {
    const time = checkedInAtUtc ? dayjs(checkedInAtUtc).format('HH:mm') : ''
    return lateMinutes > 0 ? `Đi trễ ${lateMinutes} phút${time ? ` (${time})` : ''}` : `Có mặt${time ? ` ${time}` : ''}`
  }
  return status === 'Absent' ? 'Vắng' : 'Chưa điểm danh'
}

/** Màu thẻ điểm danh. */
export function checkInColor(status: MeetingAttendance | null | undefined, lateMinutes: number): string {
  if (status === 'Present') {
    return lateMinutes > 0 ? 'orange' : 'success'
  }
  return status === 'Absent' ? 'error' : 'default'
}

/** Chiều ngang khung mã QR trên màn hình phòng họp, máy chiếu: tối đa nửa chiều ngang và phần cao còn lại sau các dòng chữ (200–480 px). */
export function meetingQrWidth(width: number, height: number, reserved = 380): number {
  return Math.max(200, Math.min(480, Math.floor(Math.min(width * 0.5, (height - reserved) / 1.2))))
}
