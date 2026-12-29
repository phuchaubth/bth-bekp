import { formatNumber } from '../../components/chartUtils'

/** Từ một giờ trở lên ghi giờ và phút cho dễ đọc. */
export function formatMinutes(minutes: number): string {
  if (minutes < 60) {
    return `${minutes} phút`
  }
  const rest = minutes % 60
  return `${formatNumber(Math.floor(minutes / 60))} giờ${rest ? ` ${rest} phút` : ''}`
}
