import { Button, Flex, Typography } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { Link } from 'react-router'
import { useEmrFormStatus, useHisAccountLink, type EmrFormKind, type EmrFormStatus } from '../../api/emr'
import { useFeatures } from '../../api/features'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { formatDateTime } from '../../utils/format'
import { EMR_FILING_PATH } from './emrAccess'
import { formStates } from './emrStates'
import { LinkHisAccountModal } from './LinkHisAccountModal'

/** Trong hôm nay thì chỉ cần giờ; phiếu ký gần nửa đêm thì lúc gửi rơi vào hôm sau nên phải ghi cả ngày. */
const plannedTime = (at: string) => (dayjs(at).isSame(dayjs(), 'day') ? dayjs(at).format('HH:mm') : formatDateTime(at))

function describe(status: EmrFormStatus): { text: string; type?: 'success' | 'warning' | 'danger' } | null {
  const because = (text: string) => (status.note ? `${text}: ${status.note}` : text)
  switch (status.state) {
    case 'Sent': {
      const sender = status.sentByName ? `, ${status.sentByName}` : ''
      return { text: `Đã lên HIS lúc ${formatDateTime(status.sentAtUtc)}${sender}${status.automatic ? ' (tự gửi)' : ''}`, type: 'success' }
    }
    case 'Waiting': {
      const planned = status.plannedAtUtc ? `, dự kiến từ ${plannedTime(status.plannedAtUtc)}` : ''
      return { text: `Chờ gửi lên HIS${planned}${status.note ? `. ${status.note}` : ''}` }
    }
    case 'AwaitingLink':
      return { text: status.note ?? 'Chờ người ký liên kết tài khoản HIS.', type: 'warning' }
    case 'Ready':
      // Có lý do khi phần mềm không tự gửi phiếu này (ví dụ phiếu vào bệnh án nội trú).
      return { text: because('Chưa gửi lên HIS') }
    case 'Sending':
      return { text: 'Đang gửi lên HIS' }
    case 'Failed':
      return { text: because('Gửi lên HIS lỗi'), type: 'danger' }
    case 'NotReady':
      return { text: because('Chưa gửi được lên HIS'), type: 'warning' }
    case 'Skipped':
      return { text: because('Không gửi lên HIS') }
    case null:
      return null
  }
}

/** Mở đúng mục, đúng ngày ký của phiếu: trang tự mở thì chỉ hiện phiếu chờ gửi của hôm nay, thường không có phiếu đang xem. */
function filingPath(status: EmrFormStatus, completedAtUtc: string | null) {
  if (status.earlierVersionOnHis) {
    return `${EMR_FILING_PATH}?tab=can-go`
  }
  const view = status.state && formStates[status.state]?.view
  const day = dayjs(completedAtUtc).format('YYYY-MM-DD')
  return view && completedAtUtc ? `${EMR_FILING_PATH}?xem=${view}&tu=${day}&den=${day}` : EMR_FILING_PATH
}

interface HisStatusLineProps {
  kind: EmrFormKind
  formId: string
  /** Phiếu đã từng ký hoàn tất. */
  enabled: boolean
  /** Lúc ký hoàn tất bản hiện tại. */
  completedAtUtc: string | null
}

/**
 * Một dòng cho biết PDF của phiếu đã lên HIS chưa (quyết định 206), ở trang chi tiết hai loại phiếu. Đang tải, lỗi hoặc không có gì để báo thì
 * không hiện, để dòng này không làm hỏng hay chậm trang phiếu.
 */
export function HisStatusLine({ kind, formId, enabled, completedAtUtc }: HisStatusLineProps) {
  const [linking, setLinking] = useState(false)
  const { hasPermission } = useAuth()
  const active = Boolean(useFeatures().emrFiling) && enabled
  const { data: status, isSuccess } = useEmrFormStatus(kind, formId, active)
  const canLink = active && status?.state === 'AwaitingLink' && status.canLink
  const { data: account } = useHisAccountLink(canLink)
  if (!active || !isSuccess || (status.state === null && !status.earlierVersionOnHis)) {
    return null
  }

  const line = describe(status)
  return (
    <Flex gap="4px 12px" wrap align="center">
      {line && <Typography.Text type={line.type}>{line.text}</Typography.Text>}
      {canLink && account && (
        <Button size="small" type="primary" onClick={() => setLinking(true)}>
          Liên kết tài khoản HIS
        </Button>
      )}
      {status.earlierVersionOnHis && <Typography.Text type="warning">HIS còn bản cũ của phiếu này, cần gỡ trên HIS.</Typography.Text>}
      {hasPermission(Permissions.EmrSend) && <Link to={filingPath(status, completedAtUtc)}>Mở trang Đẩy lên HIS</Link>}
      {linking && account && <LinkHisAccountModal target={account.target} onClose={() => setLinking(false)} />}
    </Flex>
  )
}
