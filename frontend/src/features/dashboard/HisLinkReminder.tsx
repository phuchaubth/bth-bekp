import { Alert } from 'antd'
import { Link } from 'react-router'
import { useHisAccountLink } from '../../api/emr'
import { useFeatures } from '../../api/features'
import { useAuth } from '../../auth/authContext'
import { hasAnyPermission } from '../../auth/permissions'
import { HIS_SIGNER_PERMISSIONS } from '../emr/emrAccess'

/**
 * Nhắc người ký liên kết tài khoản HIS ở trang Tổng quan (quyết định 206): phiếu tự gửi đứng tên người ký, người ký chưa liên kết thì phiếu
 * đã ký đứng chờ. Không có phiếu nào chờ thì không hiện.
 */
export function HisLinkReminder() {
  const { hasPermission } = useAuth()
  const enabled = Boolean(useFeatures().emrFiling) && hasAnyPermission(HIS_SIGNER_PERMISSIONS, hasPermission)
  const account = useHisAccountLink(enabled).data
  if (!enabled || !account || account.linked || account.waitingForms === 0) {
    return null
  }
  return (
    <Alert
      type="warning"
      showIcon
      title={`Bạn có ${account.waitingForms} phiếu đã ký đang chờ liên kết tài khoản HIS.`}
      action={<Link to="/tai-khoan">Liên kết ngay</Link>}
    />
  )
}
