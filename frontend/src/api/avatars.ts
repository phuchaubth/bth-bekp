import { useQuery } from '@tanstack/react-query'
import { useAuth } from '../auth/authContext'
import { STAFF_ACCESS } from '../auth/permissions'
import { apiRequest } from './http'

const base = '/api/v1/avatars'

/** Hình đại diện vẽ sẵn của nhân viên (quyết định 157). */
export const avatarsApi = {
  /** Mã tài khoản → mã hình; người chưa chọn thì không có trong danh sách. */
  list: (signal?: AbortSignal) => apiRequest<Record<string, string>>(base, { signal }),
  saveMine: (avatar: string | null) => apiRequest<void>(`${base}/mine`, { method: 'PUT', body: { avatar } }),
}

export const avatarsKey = ['avatars'] as const

/** Chỉ nhân viên hỏi máy chủ: kiosk, màn hình, tài khoản đơn vị gửi mẫu không có hình. */
export function useAvatars() {
  const { hasPermission } = useAuth()
  return useQuery({
    queryKey: avatarsKey,
    queryFn: ({ signal }) => avatarsApi.list(signal),
    enabled: hasPermission(STAFF_ACCESS),
    staleTime: 5 * 60_000,
  })
}
