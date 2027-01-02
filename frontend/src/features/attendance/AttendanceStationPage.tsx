import { useQuery } from '@tanstack/react-query'
import { Button } from 'antd'
import dayjs from 'dayjs'
import { attendanceApi, attendanceKeys } from '../../api/attendance'
import { logoImageUrl, useLogo } from '../../api/branding'
import { useAuth } from '../../auth/authContext'
import { useNow } from '../critical/criticalUtils'
import { nextCodeRefreshMs, punchQrUrl, secondsUntilChange, stationQrSize } from './punchDevice'
import { StationQrCard } from './StationQrCard'

/** Quá lâu chưa tải được mã mới (mạng, máy chủ, phiên đăng nhập): báo mất kết nối, không để mã cũ trên màn hình. */
const STALE_AFTER_MS = 90_000

/**
 * Màn hình điểm danh đặt tại khoa/phòng (quyết định 81b): tài khoản "Màn hình điểm danh" mở trang này toàn màn hình trên máy tính bảng
 * hoặc TV. Mã QR của khoa/phòng chính của tài khoản đổi mỗi 30 giây (máy chủ nhận mã trong 2 phút) và dùng một lần (quyết định 94: có người điểm danh thì màn hình hiện ngay mã mới): nhân viên quét bằng điện thoại đã
 * đăng ký, đang dùng Wi-Fi của bệnh viện. Mã theo mẫu 9 "Khung thẻ" có logo bệnh viện ở giữa (quyết định 84).
 */
export function AttendanceStationPage() {
  const { logout } = useAuth()
  const now = useNow()
  const logo = useLogo().data
  const code = useQuery({
    queryKey: attendanceKeys.stationCode,
    queryFn: ({ signal }) => attendanceApi.stationCode(signal),
    refetchInterval: (query) => nextCodeRefreshMs(query.state.data),
    refetchIntervalInBackground: true,
    retry: true,
    retryDelay: 5000,
  })
  const data = code.data
  const stale = !data || now - code.dataUpdatedAt > STALE_AFTER_MS

  return (
    <div
      style={{
        minHeight: '100vh',
        boxSizing: 'border-box',
        background: '#f4f8f8',
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        gap: 16,
        padding: 24,
        textAlign: 'center',
      }}
    >
      <div style={{ fontSize: 'clamp(24px, 3.4vw, 40px)', fontWeight: 700, color: '#12343b' }}>
        Điểm danh{data ? ` – ${data.departmentName}` : ''}
      </div>
      <div style={{ fontSize: 'clamp(18px, 2.4vw, 28px)', color: '#12343b' }} aria-label="Giờ hiện tại">
        {dayjs(now).format('HH:mm:ss · DD/MM/YYYY')}
      </div>
      {code.isError && !data ? (
        <div role="alert" style={{ fontSize: 22, color: '#b42318', maxWidth: 640 }}>
          Không lấy được mã điểm danh: {code.error instanceof Error ? code.error.message : 'lỗi không rõ'}
        </div>
      ) : null}
      {data && !stale ? (
        <>
          <div style={{ borderRadius: 18, boxShadow: '0 4px 24px rgba(18, 52, 59, 0.12)' }}>
            <StationQrCard
              value={punchQrUrl(data)}
              width={stationQrSize(window.innerWidth, window.innerHeight)}
              logoUrl={logo ? logoImageUrl(logo) : null}
              label={`Mã QR điểm danh ${data.departmentName}`}
            />
          </div>
          <div style={{ fontSize: 'clamp(16px, 2vw, 24px)', color: '#12343b', maxWidth: 760 }}>
            Mở camera hoặc trang <strong>Điểm danh</strong> trên điện thoại đã đăng ký (đang dùng Wi-Fi của bệnh viện) và quét mã.
          </div>
          <div style={{ fontSize: 18, color: '#4d6b70' }} aria-live="polite">
            Mã dùng một lần, có người quét là đổi mã mới · Mã đổi sau {secondsUntilChange(data, code.dataUpdatedAt, now)} giây
          </div>
        </>
      ) : data ? (
        <div role="alert" style={{ fontSize: 22, color: '#b42318', maxWidth: 640 }}>
          Mất kết nối với máy chủ: mã điểm danh chưa cập nhật được. Kiểm tra mạng của màn hình.
        </div>
      ) : null}
      <Button type="link" size="small" onClick={() => void logout()} style={{ color: '#4d6b70' }}>
        Thoát tài khoản màn hình
      </Button>
    </div>
  )
}
