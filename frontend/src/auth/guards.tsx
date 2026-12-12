import { Flex, Spin } from 'antd'
import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'
import { STATION_PATH } from '../features/attendance/punchDevice'
import { MEETING_SCREEN_PATH } from '../features/meetings/meetingCheckIn'
import { SCREEN_PATH, isDisplayOnly } from '../features/critical/criticalUtils'
import { SAMPLE_LIST_PATH } from '../features/samples/sampleAccess'
import { SIGNING_PATH, signingSession } from '../features/signing/signingSession'
import { ForbiddenPage } from '../pages/ForbiddenPage'
import { useAuth } from './authContext'
import { KIOSK_ROLE_CODE, Permissions, hasAnyPermission, isSampleUnitAccount } from './permissions'
import { FORCED_PASSWORD_CHANGE_PATH, KIOSK_PATH, LOGIN_PATH } from './paths'

export function FullPageSpinner({ tip = 'Đang tải…' }: { tip?: string }) {
  return (
    <Flex align="center" justify="center" style={{ minHeight: '100vh' }} vertical gap={12}>
      <Spin size="large" />
      <span>{tip}</span>
    </Flex>
  )
}

/** Yêu cầu đăng nhập; người dùng phải đổi mật khẩu thì chuyển tới trang đổi mật khẩu bắt buộc. */
export function RequireAuth({ children, allowPasswordChange = false }: { children: ReactNode; allowPasswordChange?: boolean }) {
  const { status, user, signedOutByUser } = useAuth()
  const location = useLocation()

  if (status === 'loading') {
    return <FullPageSpinner tip="Đang kiểm tra phiên đăng nhập…" />
  }

  if (status === 'anonymous' || !user) {
    // Máy đang ở chế độ ký (phiên nhân viên đã đóng): mọi trang khác đều quay về màn hình ký.
    if (signingSession.get()) {
      return <Navigate to={SIGNING_PATH} replace />
    }
    // Phiên hết hạn: quay lại đúng trang sau khi đăng nhập. Chủ động đăng xuất: về trang đăng nhập "sạch".
    const target = signedOutByUser
      ? LOGIN_PATH
      : `${LOGIN_PATH}?redirect=${encodeURIComponent(location.pathname + location.search)}`
    return <Navigate to={target} replace />
  }

  if (user.mustChangePassword && !allowPasswordChange) {
    return <Navigate to={FORCED_PASSWORD_CHANGE_PATH} replace />
  }

  return children
}

/** Hiển thị trang 403 nếu người dùng không có quyền. */
export function RequirePermission({ permission, children }: { permission?: string | readonly string[]; children: ReactNode }) {
  const { hasPermission } = useAuth()
  if (permission && !hasAnyPermission(permission, hasPermission)) {
    return <ForbiddenPage />
  }
  return children
}

/** Tài khoản kiosk (quyết định 24) chỉ dùng màn hình kiosk: mở trang nào khác cũng được chuyển về kiosk. */
export function RedirectKioskAccount({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  if (user?.roles.some((role) => role.code === KIOSK_ROLE_CODE)) {
    return <Navigate to={KIOSK_PATH} replace />
  }
  return children
}

/** Tài khoản màn hình theo dõi kết quả nguy cấp tại khoa (quyết định 60) chỉ dùng màn hình theo dõi. */
export function RedirectDisplayAccount({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  if (isDisplayOnly(user?.permissions)) {
    return <Navigate to={SCREEN_PATH} replace />
  }
  return children
}

/**
 * Tài khoản màn hình điểm danh tại khoa (quyết định 81b) và màn hình phòng họp (quyết định 85b): chỉ có quyền của màn hình, chỉ dùng
 * trang mã QR toàn màn hình.
 */
export function RedirectStationAccount({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const permissions = user?.permissions ?? []
  if (permissions.length > 0 && permissions.every((p) => p === Permissions.AttendanceStation)) {
    return <Navigate to={STATION_PATH} replace />
  }
  if (permissions.length > 0 && permissions.every((p) => p === Permissions.MeetingsScreen)) {
    return <Navigate to={MEETING_SCREEN_PATH} replace />
  }
  return children
}

/**
 * Tài khoản đơn vị gửi mẫu (quyết định 118) là người ngoài bệnh viện: không có trang Tổng quan, mở trang đầu thì vào thẳng danh sách
 * phiếu đăng ký của đơn vị mình.
 */
export function RedirectSampleUnitAccount({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  if (isSampleUnitAccount(user?.permissions)) {
    return <Navigate to={SAMPLE_LIST_PATH} replace />
  }
  return children
}
