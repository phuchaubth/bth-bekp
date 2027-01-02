import type { SampleRegistrationListItem, SampleRegistrationState, SampleRegistrationStatus } from '../../api/sampleRegistrations'
import { formatDateTime } from '../../utils/format'

/** Tên trạng thái của phiếu (quyết định 119), như trên Excel và danh sách PDF. */
export const sampleStatusLabels: Record<SampleRegistrationStatus, string> = {
  Pending: 'Chờ nhận mẫu',
  Expired: 'Quá hạn',
  Received: 'Đã nhận mẫu',
  Cancelled: 'Đã thu hồi',
}

/** Lọc danh sách theo trạng thái: mặc định chưa thu hồi; bỏ chọn là tất cả, kể cả phiếu đã thu hồi. */
export const sampleStateOptions: { value: SampleRegistrationState; label: string }[] = [
  { value: 'Active', label: 'Chưa thu hồi' },
  { value: 'Pending', label: 'Chờ nhận mẫu' },
  { value: 'Expired', label: 'Quá hạn' },
  { value: 'Received', label: 'Đã nhận mẫu' },
  { value: 'Cancelled', label: 'Đã thu hồi' },
]

/** Dòng phụ dưới trạng thái trên danh sách: hạn nhận mẫu, giờ quá hạn, giờ và người nhận mẫu. */
export function sampleStatusNote(item: Pick<SampleRegistrationListItem, 'status' | 'receiveDeadlineUtc' | 'receivedAtUtc' | 'receivedByName'>): string | null {
  switch (item.status) {
    case 'Pending':
      return `Hạn ${formatDateTime(item.receiveDeadlineUtc)}`
    case 'Expired':
      return `Từ ${formatDateTime(item.receiveDeadlineUtc)}`
    case 'Received':
      return `${formatDateTime(item.receivedAtUtc)}${item.receivedByName ? ` · ${item.receivedByName}` : ''}`
    default:
      return null
  }
}

/** "24 giờ kể từ lúc lập phiếu". */
export const validHoursText = (validHours: number) => `${validHours} giờ kể từ lúc lập phiếu`
