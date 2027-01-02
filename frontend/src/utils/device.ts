const mediaMatches = (query: string) => typeof window.matchMedia === 'function' && window.matchMedia(query).matches

/**
 * Điện thoại hoặc máy tính bảng: Android, iPhone, iPad (iPadOS báo là máy Mac nhưng có cảm ứng), và máy tính bảng Android mở
 * trang ở chế độ "trang web cho máy tính" (trình duyệt báo là Linux) mà không gắn chuột. Máy tính Windows cảm ứng (kiosk màn
 * hình lớn) và máy tính bảng Windows không phân biệt được: tính là máy tính.
 */
export function isPhoneOrTablet(
  userAgent: string = navigator.userAgent,
  touchPoints: number = navigator.maxTouchPoints,
  matches: (query: string) => boolean = mediaMatches,
): boolean {
  if (/Android|iPhone|iPad|iPod/.test(userAgent)) {
    return true
  }
  if (/Macintosh/.test(userAgent) && touchPoints > 1) {
    return true
  }
  return /X11; Linux/.test(userAgent) && touchPoints > 0 && matches('(pointer: coarse)') && !matches('(any-pointer: fine)')
}
