import { useQuery } from '@tanstack/react-query'
import { Button } from 'antd'
import dayjs from 'dayjs'
import { meetingKeys, meetingsApi } from '../../api/meetings'
import { logoImageUrl, useLogo } from '../../api/branding'
import { useAuth } from '../../auth/authContext'
import { errorMessage } from '../../utils/formErrors'
import { useNow } from '../critical/criticalUtils'
import { meetingQrWidth, nextMeetingCodeRefreshMs } from './meetingCheckIn'
import { MeetingCodeView } from './MeetingCodeView'

const INK = '#12343b'
const MUTED = '#4d6b70'

/** Quá lâu chưa tải được dữ liệu mới (mạng, máy chủ, phiên đăng nhập): báo mất kết nối, không để mã cũ trên màn hình. */
const STALE_AFTER_MS = 90_000

/**
 * Màn hình đặt tại phòng họp (quyết định 85b): tài khoản "Màn hình phòng họp" được Phòng HCQT gán cho phòng mở trang này toàn màn hình
 * trên máy tính bảng hoặc TV. Hiện cuộc họp đang mở điểm danh (từ 15 phút trước giờ họp) với mã QR đổi mỗi 30 giây và các cuộc họp
 * đã duyệt trong ngày của phòng; họp kín chỉ hiện "Họp kín" và khoa/phòng tổ chức.
 */
export function MeetingScreenPage() {
  const { logout } = useAuth()
  const now = useNow()
  const logo = useLogo().data
  const screen = useQuery({
    queryKey: meetingKeys.screen,
    queryFn: ({ signal }) => meetingsApi.screen(signal),
    refetchInterval: (query) =>
      nextMeetingCodeRefreshMs(query.state.data ? (query.state.data.current ?? { open: false, expiresAtUtc: null, serverTimeUtc: query.state.data.serverTimeUtc, stepSeconds: 30 }) : null),
    refetchIntervalInBackground: true,
    retry: true,
    retryDelay: 5000,
  })
  const data = screen.data
  const stale = !data || now - screen.dataUpdatedAt > STALE_AFTER_MS
  const current = data?.current ?? null
  const today = data?.today ?? []

  return (
    <div style={{ minHeight: '100vh', boxSizing: 'border-box', background: '#f4f8f8', display: 'flex', flexDirection: 'column', padding: 24, gap: 16 }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', flexWrap: 'wrap', gap: 12, color: INK }}>
        <div style={{ fontSize: 'clamp(22px, 3vw, 36px)', fontWeight: 700 }}>
          {data ? data.roomName : 'Màn hình phòng họp'}
          {data?.roomLocation ? <span style={{ fontWeight: 400, fontSize: '0.6em', color: MUTED }}> · {data.roomLocation}</span> : null}
        </div>
        <div style={{ fontSize: 'clamp(18px, 2.2vw, 28px)' }} aria-label="Giờ hiện tại">
          {dayjs(now).format('HH:mm:ss · DD/MM/YYYY')}
        </div>
      </div>
      <div style={{ flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
        {screen.isError && !data ? (
          <div role="alert" style={{ fontSize: 22, color: '#b42318', maxWidth: 720, textAlign: 'center' }}>
            {errorMessage(screen.error)}
          </div>
        ) : data && stale ? (
          <div role="alert" style={{ fontSize: 22, color: '#b42318', maxWidth: 640, textAlign: 'center' }}>
            Mất kết nối với máy chủ: mã điểm danh chưa cập nhật được. Kiểm tra mạng của màn hình.
          </div>
        ) : current ? (
          <MeetingCodeView
            code={current}
            receivedAtMs={screen.dataUpdatedAt}
            nowMs={now}
            logoUrl={logo ? logoImageUrl(logo) : null}
            qrWidth={meetingQrWidth(window.innerWidth, window.innerHeight, 460)}
          />
        ) : data ? (
          <div style={{ fontSize: 'clamp(24px, 3.2vw, 40px)', color: INK, textAlign: 'center' }}>
            Phòng đang trống
            <div style={{ fontSize: '0.5em', color: MUTED, marginTop: 8 }}>Mã điểm danh hiện từ 15 phút trước giờ họp.</div>
          </div>
        ) : null}
      </div>
      {today.length > 0 ? (
        <div aria-label="Lịch phòng hôm nay" style={{ display: 'flex', gap: 12, flexWrap: 'wrap', justifyContent: 'center' }}>
          {today.map((item) => {
            const active = current?.meetingId === item.meetingId
            const ended = Date.parse(item.endsAtUtc) <= now
            return (
              <div
                key={item.meetingId}
                style={{
                  border: `1px solid ${active ? '#0f8b8d' : '#c9d6d8'}`,
                  background: active ? '#e6f4f4' : '#ffffff',
                  borderRadius: 10,
                  padding: '8px 14px',
                  color: ended ? MUTED : INK,
                  minWidth: 200,
                }}
              >
                <div style={{ fontWeight: 600 }}>
                  {dayjs(item.startsAtUtc).format('HH:mm')}–{dayjs(item.endsAtUtc).format('HH:mm')}
                </div>
                <div>{item.title}</div>
                {item.departmentName ? <div style={{ fontSize: 13, color: MUTED }}>{item.departmentName}</div> : null}
              </div>
            )
          })}
        </div>
      ) : null}
      <div style={{ textAlign: 'center' }}>
        <Button type="link" size="small" onClick={() => void logout()} style={{ color: MUTED }}>
          Thoát tài khoản màn hình
        </Button>
      </div>
    </div>
  )
}
