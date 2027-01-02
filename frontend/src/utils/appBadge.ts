type BadgeNavigator = { setAppBadge?: (count: number) => Promise<void> }

/**
 * Số trên biểu tượng phần mềm ở màn hình chính (quyết định 150); 0 thì xóa số. iPhone cần iOS 16.4, đã cài lên màn hình chính và đã cho
 * phép thông báo. Máy không hỗ trợ thì bỏ qua.
 *
 * Thử trên iPhone thật: trang gọi thì số không đổi, service worker gọi thì được. Vì vậy vừa gọi tại trang vừa nhờ service worker (nếu
 * máy đã bật thông báo) đặt cùng một số (quyết định 151).
 */
export function showAppBadge(count: number): void {
  ;(navigator as BadgeNavigator).setAppBadge?.(count).catch(() => undefined)
  void withPushWorker((registration) => registration.active?.postMessage({ type: 'badge', count }))
}

/** Lấy service worker nhận thông báo bản mới ngay khi mở phần mềm; máy chưa bật thông báo thì không làm gì (quyết định 151). */
export function updatePushWorker(): void {
  void withPushWorker((registration) => registration.update())
}

async function withPushWorker(action: (registration: ServiceWorkerRegistration) => unknown): Promise<void> {
  if (!('serviceWorker' in navigator)) return
  try {
    const registration = await navigator.serviceWorker.getRegistration()
    if (registration) await action(registration)
  } catch {
    // Mất mạng, trình duyệt chặn: lần mở sau làm lại.
  }
}
