import { Alert } from 'antd'
import { Link } from 'react-router'
import { useInspectionSummary } from '../../api/equipmentInspections'
import { useAuth } from '../../auth/authContext'
import { EQUIPMENT_PERMISSIONS } from './equipmentAccess'

/**
 * Nhắc kiểm định, bảo hiểm ở trang Tổng quan (quyết định 74, 77): tài khoản có quyền phân hệ trang thiết bị thấy số lịch quá hạn,
 * không đạt, sắp đến hạn trong phạm vi khoa của mình; không có lịch nào cần xử lý thì không hiện.
 */
export function InspectionReminder() {
  const { hasPermission } = useAuth()
  const enabled = EQUIPMENT_PERMISSIONS.some((p) => hasPermission(p))
  const summary = useInspectionSummary(enabled)
  const s = summary.data
  if (!enabled || !s || s.overdue + s.failed + s.dueSoon === 0) {
    return null
  }

  const parts = [
    s.overdue > 0 ? `${s.overdue} quá hạn` : null,
    s.failed > 0 ? `${s.failed} không đạt` : null,
    s.dueSoon > 0 ? `${s.dueSoon} sắp đến hạn (trong ${s.warnDays} ngày tới)` : null,
  ].filter(Boolean)
  return (
    <Alert
      type={s.overdue + s.failed > 0 ? 'warning' : 'info'}
      showIcon
      title={`Kiểm định, bảo hiểm thiết bị: ${parts.join(', ')}.`}
      action={<Link to="/thiet-bi/kiem-dinh">Xem danh sách</Link>}
    />
  )
}
