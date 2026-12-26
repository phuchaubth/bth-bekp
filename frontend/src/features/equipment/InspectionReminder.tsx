import { Alert } from 'antd'
import { Link } from 'react-router'
import { useInspectionSummary } from '../../api/equipmentInspections'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { EQUIPMENT_PERMISSIONS } from './equipmentAccess'

/**
 * Nhắc kiểm định, bảo hiểm ở trang Tổng quan (quyết định 74, 77, 82): tài khoản có quyền phân hệ trang thiết bị thấy số lịch hết
 * hạn, đến hạn, gần hạn, không đạt trong phạm vi khoa của mình; phòng quản lý thiết bị thấy thêm số lịch chưa lập (thiết bị thuộc loại
 * cần mà chưa có lịch). Không có gì cần xử lý thì không hiện.
 */
export function InspectionReminder() {
  const { hasPermission } = useAuth()
  const enabled = EQUIPMENT_PERMISSIONS.some((p) => hasPermission(p))
  const summary = useInspectionSummary(enabled)
  const s = summary.data
  const missing = hasPermission(Permissions.EquipmentManage) ? (s?.missing ?? 0) : 0
  const dated = s ? s.overdue + s.due + s.dueSoon + s.failed : 0
  if (!enabled || !s || dated + missing === 0) {
    return null
  }

  const parts = [
    s.overdue > 0 ? `${s.overdue} hết hạn` : null,
    s.due > 0 ? `${s.due} đến hạn (${s.dueDays > 0 ? `trong ${s.dueDays} ngày tới` : 'hôm nay'})` : null,
    s.dueSoon > 0 ? `${s.dueSoon} gần hạn (trong ${s.warnDays} ngày tới)` : null,
    s.failed > 0 ? `${s.failed} không đạt` : null,
    missing > 0 ? `${missing} chưa lập lịch` : null,
  ].filter(Boolean)
  return (
    <Alert
      type={s.overdue + s.due + s.failed > 0 ? 'warning' : 'info'}
      showIcon
      title={`Kiểm định, bảo hiểm thiết bị: ${parts.join(', ')}.`}
      action={<Link to={dated > 0 ? '/thiet-bi/kiem-dinh' : '/thiet-bi/kiem-dinh?xem=Missing'}>Xem danh sách</Link>}
    />
  )
}
