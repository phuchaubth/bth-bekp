import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { authApi, type AuthResponse, type CurrentUser } from '../api/auth'
import { brandingKeys } from '../api/branding'
import { environmentKeys } from '../api/environment'
import { ApiError, setRefreshHandler } from '../api/http'
import { maintenanceStore } from '../api/maintenanceStore'
import { networkAccessStore } from '../api/networkAccessStore'
import { forgetPushOnLogout } from '../api/push'
import { isStaffPermissions, STAFF_ACCESS } from './permissions'
import { AuthContext, type AuthContextValue, type AuthStatus } from './authContext'
import { tokenStore } from './tokenStore'

/** Làm mới access token trước khi hết hạn khoảng 1 phút. */
const REFRESH_MARGIN_MS = 60_000
const MIN_REFRESH_DELAY_MS = 5_000
/** Khi tab khác vừa làm mới phiên (cookie đã có token mới), chờ một chút rồi thử lại. */
const SUPERSEDED_RETRY_MS = 400

async function refreshWithRetry(): Promise<AuthResponse> {
  try {
    return await authApi.refresh()
  } catch (error) {
    if (error instanceof ApiError && error.code === 'auth.refresh_superseded') {
      await new Promise((resolve) => setTimeout(resolve, SUPERSEDED_RETRY_MS))
      return authApi.refresh()
    }
    throw error
  }
}

/**
 * Quản lý phiên đăng nhập: access token trong bộ nhớ, tự làm mới bằng refresh token (cookie HttpOnly),
 * khôi phục phiên khi tải lại trang và xóa dữ liệu đã cache khi đăng xuất.
 */
export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<AuthStatus>('loading')
  const [user, setUser] = useState<CurrentUser | null>(null)
  const [signedOutByUser, setSignedOutByUser] = useState(false)
  const refreshInFlight = useRef<Promise<string | null> | null>(null)
  const refreshTimer = useRef<number | undefined>(undefined)
  const scheduleRefresh = useRef<(delay: number) => void>(() => {})

  const clearSession = useCallback(() => {
    window.clearTimeout(refreshTimer.current)
    tokenStore.set(null)
    setUser(null)
    setStatus('anonymous')
    // Xóa dữ liệu đã cache của phiên. Giữ nhãn môi trường: không thuộc phiên nào, và có thể còn đang tải khi khôi phục phiên
    // thất bại (xóa sẽ hủy yêu cầu đó, trang đăng nhập UAT mất dải báo, quyết định 50). Giữ ảnh nhận diện (logo, khung chữ
    // ký): ai cũng xem được, trang đăng nhập dùng logo (quyết định 61).
    queryClient.removeQueries({
      predicate: (query) => query.queryKey[0] !== environmentKeys.info[0] && query.queryKey[0] !== brandingKeys.logo[0],
    })
    queryClient.getMutationCache().clear()
  }, [queryClient])

  const applySession = useCallback((session: AuthResponse) => {
    tokenStore.set(session.accessToken)
    setUser(session.user)
    setStatus('authenticated')
    setSignedOutByUser(false)
    // Được vào (kể cả khi đang bảo trì: tài khoản có quyền bảo trì): đóng màn hình bảo trì.
    maintenanceStore.sessionStarted()
    // Đã vào được (về lại mạng bệnh viện hoặc được dùng từ ngoài): bỏ lý do bị chặn ở trang đăng nhập.
    networkAccessStore.clear()
    const expiresIn = new Date(session.accessTokenExpiresAtUtc).getTime() - Date.now()
    scheduleRefresh.current(Math.max(MIN_REFRESH_DELAY_MS, expiresIn - REFRESH_MARGIN_MS))
  }, [])

  const refresh = useCallback((): Promise<string | null> => {
    if (!refreshInFlight.current) {
      refreshInFlight.current = (async () => {
        try {
          const session = await refreshWithRetry()
          applySession(session)
          return session.accessToken
        } catch (error) {
          // Đang bảo trì hoặc máy chủ tạm dừng (503, quyết định 53): giữ nguyên phiên và trang đang mở (dữ liệu đang nhập) dưới
          // màn hình bảo trì; máy chủ không thu hồi phiên nên hết bảo trì là làm tiếp.
          if (!(error instanceof ApiError && error.status === 503)) {
            clearSession()
          }
          return null
        } finally {
          refreshInFlight.current = null
        }
      })()
    }
    return refreshInFlight.current
  }, [applySession, clearSession])

  useEffect(() => {
    scheduleRefresh.current = (delay: number) => {
      window.clearTimeout(refreshTimer.current)
      refreshTimer.current = window.setTimeout(() => void refresh(), delay)
    }
    setRefreshHandler(refresh)
    // Khôi phục phiên khi mở/tải lại ứng dụng.
    void refresh()
    return () => {
      setRefreshHandler(null)
      window.clearTimeout(refreshTimer.current)
    }
  }, [refresh])

  // Đang dùng mà máy chủ báo ở ngoài mạng bệnh viện (quyết định 80): đóng phiên trên trình duyệt, trang đăng nhập báo lý do. Máy chủ
  // không thu hồi phiên: về lại mạng bệnh viện, mở lại trang là làm tiếp.
  useEffect(
    () =>
      networkAccessStore.subscribe(() => {
        if (networkAccessStore.get() !== null && tokenStore.get() !== null) {
          clearSession()
        }
      }),
    [clearSession],
  )

  const login = useCallback(
    async (userName: string, password: string) => {
      const session = await authApi.login(userName, password)
      applySession(session)
      return session.user
    },
    [applySession],
  )

  const logout = useCallback(async () => {
    // Điện thoại không nhận tiếp thông báo của tài khoản vừa đăng xuất (quyết định 98): gỡ trước khi đóng phiên trên máy chủ.
    await forgetPushOnLogout()
    try {
      await authApi.logout()
    } catch {
      // Phiên phía máy chủ có thể đã hết hạn; vẫn xóa phiên phía trình duyệt.
    } finally {
      setSignedOutByUser(true)
      clearSession()
    }
  }, [clearSession])

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      user,
      signedOutByUser,
      login,
      logout,
      applySession,
      hasPermission: (permission: string) =>
        user ? (permission === STAFF_ACCESS ? isStaffPermissions(user.permissions) : user.permissions.includes(permission)) : false,
    }),
    [status, user, signedOutByUser, login, logout, applySession],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}
