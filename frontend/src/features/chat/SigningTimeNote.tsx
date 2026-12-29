import { Button, Typography } from 'antd'
import { useNavigate } from 'react-router'
import { SIGNING_TIME_STATUS_LABELS, type SigningTimeStatus } from '../../api/signingTimes'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { SIGNING_TIME_PATH } from '../signingTimes/signingTimeAccess'

/** Bước đang chờ và quyền duyệt bước đó. */
const APPROVE_PERMISSION: Partial<Record<SigningTimeStatus, string>> = {
  PendingDepartment: Permissions.SigningTimeApproveDepartment,
  PendingPlanning: Permissions.SigningTimeApprovePlanning,
}

/** Dưới tin đề xuất thời gian ký (quyết định 182): đang ở bước nào; người nhận có quyền duyệt bước đó thì có nút mở trang duyệt. */
export function SigningTimeNote({ status, mine, onLeave }: { status: SigningTimeStatus; mine: boolean; onLeave: () => void }) {
  const { hasPermission } = useAuth()
  const navigate = useNavigate()
  const permission = APPROVE_PERMISSION[status]
  return (
    <div style={{ marginTop: 6 }}>
      <Typography.Text strong style={{ display: 'block', fontSize: 12 }}>
        {SIGNING_TIME_STATUS_LABELS[status]}
      </Typography.Text>
      {!mine && permission && hasPermission(permission) && (
        <Button
          size="small"
          style={{ marginTop: 6 }}
          onClick={() => {
            onLeave()
            void navigate(SIGNING_TIME_PATH)
          }}
        >
          Mở để duyệt
        </Button>
      )}
    </div>
  )
}
