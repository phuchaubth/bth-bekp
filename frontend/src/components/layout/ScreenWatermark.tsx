import dayjs, { type Dayjs } from 'dayjs'
import { useEffect, useState } from 'react'
import { useAuth } from '../../auth/authContext'
import { watermarkImage, watermarkLines, type WatermarkTone } from './watermarkImage'

/** Giờ trên watermark cập nhật mỗi lần này (mili giây). */
const REFRESH_MS = 30_000

/** Thời điểm hiện tại, cập nhật định kỳ. */
function useNow(intervalMs: number): Dayjs {
  const [now, setNow] = useState(() => dayjs())
  useEffect(() => {
    const timer = window.setInterval(() => setNow(dayjs()), intervalMs)
    return () => window.clearInterval(timer)
  }, [intervalMs])
  return now
}

/**
 * Watermark trên màn hình (quyết định 115): họ tên, tên đăng nhập của người đang đăng nhập và ngày giờ hiện tại lặp chéo khắp màn
 * hình, chữ xám rất nhạt. Nằm trên mọi thứ (kể cả hộp thoại) nhưng không chặn bấm, trình đọc màn hình bỏ qua, không in ra giấy.
 * Ảnh chụp màn hình bị đưa ra ngoài cho biết của tài khoản nào, lúc nào. Chưa đăng nhập thì không hiện. `tone="dark"` cho màn hình
 * nền tối.
 */
export function ScreenWatermark({ tone = 'light' }: { tone?: WatermarkTone }) {
  const { user } = useAuth()
  const now = useNow(REFRESH_MS)
  if (!user) {
    return null
  }
  return (
    <div
      className="screen-watermark"
      aria-hidden="true"
      style={{ backgroundImage: watermarkImage(watermarkLines(user.fullName, user.userName, now), tone) }}
    />
  )
}
