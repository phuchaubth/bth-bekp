import { useSyncExternalStore } from 'react'

/** Mã lỗi máy chủ trả khi tài khoản chỉ dùng được trong mạng bệnh viện mà đang ở ngoài (quyết định 80). */
export const OUTSIDE_NETWORK_ERROR_CODE = 'auth.outside_network'

let notice: string | null = null
const listeners = new Set<() => void>()

function emit(next: string | null): void {
  notice = next
  listeners.forEach((listener) => listener())
}

/**
 * Lý do bị chặn vì đang ở ngoài mạng bệnh viện (quyết định 80), dùng chung cho cả ứng dụng: yêu cầu nào bị máy chủ trả 403 mã
 * {@link OUTSIDE_NETWORK_ERROR_CODE} thì báo vào đây; phiên đăng nhập đóng lại và trang đăng nhập hiện lý do cho tới khi đăng nhập lại
 * được (về lại mạng bệnh viện, hoặc tài khoản được cấp quyền dùng từ ngoài).
 */
export const networkAccessStore = {
  get: (): string | null => notice,

  subscribe(listener: () => void): () => void {
    listeners.add(listener)
    return () => {
      listeners.delete(listener)
    }
  },

  report(message: string): void {
    if (notice !== message) {
      emit(message)
    }
  },

  clear(): void {
    if (notice !== null) {
      emit(null)
    }
  },
}

export function useNetworkAccessNotice(): string | null {
  return useSyncExternalStore(networkAccessStore.subscribe, networkAccessStore.get)
}
