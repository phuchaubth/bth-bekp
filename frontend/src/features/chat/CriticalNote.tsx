import { Button, Typography } from 'antd'
import { useNavigate } from 'react-router'
import type { ChatCritical } from '../../api/chat'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { chatTime } from './chatHelpers'

const DONE = { Received: 'Đã nhận', Returned: 'Khoa nhận đã trả lại', Cancelled: 'Hồ sơ đã hủy' }

/** Dưới tin tự gửi cho kết quả nguy cấp (quyết định 156): ai đã nhận, lúc nào; người có quyền thì mở được hồ sơ. */
export function CriticalNote({ critical, onLeave }: { critical: ChatCritical; onLeave: () => void }) {
  const { hasPermission } = useAuth()
  const navigate = useNavigate()
  const { state, by, atUtc } = critical
  const canOpen = [Permissions.CriticalRecord, Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.CriticalMonitor].some(hasPermission)
  return (
    <div style={{ marginTop: 6 }}>
      <Typography.Text strong type={state === 'Waiting' ? 'danger' : state === 'Received' ? 'success' : 'secondary'} style={{ display: 'block', fontSize: 12 }}>
        {state === 'Waiting' ? 'Khoa chưa xác nhận trong hồ sơ. Trả lời ở đây chưa tính là đã nhận.' : `${DONE[state]}${by ? `: ${by}` : ''}${atUtc ? `, ${chatTime(atUtc)}` : ''}`}
      </Typography.Text>
      {canOpen && (
        <Button
          size="small"
          danger={state === 'Waiting'}
          style={{ marginTop: 4 }}
          onClick={() => {
            onLeave()
            void navigate(`/ket-qua-nguy-cap/ho-so/${critical.resultId}`)
          }}
        >
          Mở hồ sơ
        </Button>
      )}
    </div>
  )
}
