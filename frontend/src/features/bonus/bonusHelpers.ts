import { useQueryClient } from '@tanstack/react-query'
import { bonusKeys } from '../../api/bonus'

/** Thẻ trên địa chỉ trang (?tab=…): bảng tháng, nhân viên, nhóm. */
export type BonusTab = 'bang' | 'nhan-vien' | 'nhom'

/** File nhập Mã TCKT tối đa 1 MB (như máy chủ). */
export const BONUS_IMPORT_MAX_BYTES = 1024 * 1024

/** Sau một thao tác: tải lại bảng tháng, nhóm, nhân viên. */
export function useBonusSaved() {
  const queryClient = useQueryClient()
  return () => void queryClient.invalidateQueries({ queryKey: bonusKeys.all })
}

/** Mức hưởng (0 đến 1) sang phần trăm cho ô nhập và ngược lại (tránh sai số dấu phẩy động: 0,07 × 100). */
export const rateToPercent = (rate: number) => Math.round(rate * 100)
export const percentToRate = (percent: number) => Math.round(percent) / 100

/** Chữ trống hoặc toàn khoảng trắng thành null. */
export const textOrNull = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)
