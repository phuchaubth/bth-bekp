import { useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { useNavigate } from 'react-router'
import { chatKeys } from '../../api/chat'
import { updatePushWorker } from '../../utils/appBadge'
import { playChime, unlockChime } from '../../features/critical/criticalUtils'

/** Đường dẫn trong phần mềm (một dấu "/" ở đầu): không mở trang ngoài. */
export function isAppPath(path: unknown): path is string {
  return typeof path === 'string' && path.startsWith('/') && !path.startsWith('//') && !path.includes('\\')
}

/**
 * Nhận tin từ service worker thông báo (quyết định 98) khi phần mềm đang mở: có thông báo mới thì phát chuông trong phần mềm (đã bấm
 * một lần trên trang thì trình duyệt mới cho phát) và tải lại số liệu; bấm vào thông báo thì chuyển tới đúng màn hình.
 */
export function usePushMessages() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  useEffect(updatePushWorker, [])

  useEffect(() => {
    if (typeof navigator === 'undefined' || !('serviceWorker' in navigator)) return
    const container = navigator.serviceWorker
    const onMessage = (event: MessageEvent) => {
      if (event.origin && event.origin !== window.location.origin) return
      const data = event.data as { type?: unknown; path?: unknown; topic?: unknown } | null
      if (data?.type === 'push') {
        playChime()
        // Tin nhắn đến nhiều: chỉ tải lại phần Trao đổi nội bộ, không tải lại cả trang đang làm.
        void queryClient.invalidateQueries(data.topic === 'chat' ? { queryKey: chatKeys.all } : undefined)
      } else if (data?.type === 'open' && isAppPath(data.path)) {
        void navigate(data.path)
      }
    }
    // Trình duyệt chỉ cho phát âm thanh sau một thao tác: lần bấm, gõ phím đầu tiên trên trang mở khóa chuông.
    const unlock = () => void unlockChime()
    container.addEventListener('message', onMessage)
    window.addEventListener('click', unlock, { once: true, capture: true })
    window.addEventListener('keydown', unlock, { once: true, capture: true })
    return () => {
      container.removeEventListener('message', onMessage)
      window.removeEventListener('click', unlock, { capture: true })
      window.removeEventListener('keydown', unlock, { capture: true })
    }
  }, [navigate, queryClient])
}
