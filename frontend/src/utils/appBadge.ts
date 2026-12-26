type BadgeNavigator = { setAppBadge?: (count: number) => Promise<void>; clearAppBadge?: () => Promise<void> }

/**
 * Số trên biểu tượng phần mềm ở màn hình chính (quyết định 150); 0 thì xóa số. iPhone cần iOS 16.4, đã cài lên màn hình chính và đã cho
 * phép thông báo. Máy không hỗ trợ thì bỏ qua.
 */
export function showAppBadge(count: number): void {
  const nav = navigator as BadgeNavigator
  const done = count > 0 ? nav.setAppBadge?.(count) : nav.clearAppBadge?.()
  done?.catch(() => undefined)
}
