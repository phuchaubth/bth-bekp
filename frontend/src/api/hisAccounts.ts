import { useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/** Tài khoản đăng nhập HIS (quyết định 149). `isActive` là null khi HIS không cho biết. */
export interface HisAccount {
  accountName: string
  fullName: string | null
  employeeCode: string | null
  department: string | null
  isActive: boolean | null
}

/** Một bảng quyền như HIS trả về; `truncated` là còn dòng chưa lấy vì quá nhiều. */
export interface HisPermissionTable {
  columns: string[]
  rows: (string | null)[][]
  truncated: boolean
}

const path = '/api/v1/his-accounts'

export function useHisAccounts() {
  return useQuery({
    queryKey: ['his-accounts'],
    queryFn: ({ signal }) => apiRequest<HisAccount[]>(path, { signal }),
    staleTime: 5 * 60_000,
    retry: false,
  })
}

/** Mỗi lần gọi được ghi nhật ký, nên không tự tải lại khi quay lại cửa sổ. */
export function useHisAccountPermissions(accountName: string) {
  return useQuery({
    queryKey: ['his-accounts', accountName],
    queryFn: ({ signal }) => apiRequest<HisPermissionTable[]>(`${path}/permissions`, { method: 'POST', body: { accountName }, signal, timeoutMs: 120_000 }),
    staleTime: 5 * 60_000,
    retry: false,
    refetchOnWindowFocus: false,
  })
}
