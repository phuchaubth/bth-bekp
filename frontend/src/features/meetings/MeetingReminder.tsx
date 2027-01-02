import { Alert, Space } from 'antd'
import { Link } from 'react-router'
import { useMeetingCounts } from '../../api/meetings'
import { useAuth } from '../../auth/authContext'
import { Permissions, STAFF_ACCESS } from '../../auth/permissions'
import { MEETING_TASKS_PATH } from './meetingAfter'
import { MEETINGS_PATH } from './meetingHelpers'

/**
 * Nhắc phòng họp ở trang Tổng quan (quyết định 85a): cuộc họp hôm nay, lời mời chưa trả lời, đề nghị cử người thay chờ tôi duyệt, phòng
 * không được duyệt, cuộc họp có thay đổi chưa xem; Phòng HCQT thêm đặt phòng chờ duyệt. Quyết định 85c: cuộc họp chưa chốt điểm danh,
 * biên bản chờ tôi duyệt, việc sau họp mới giao, sắp đến hạn, quá hạn và việc đã báo xong chờ tôi xác nhận. Không có gì thì không hiện.
 */
export function MeetingReminder() {
  const { hasPermission } = useAuth()
  const enabled = hasPermission(Permissions.MeetingsUse) || hasPermission(Permissions.MeetingsManage) || hasPermission(STAFF_ACCESS)
  const counts = useMeetingCounts(enabled).data
  if (!enabled || !counts) {
    return null
  }
  const mine = [
    counts.today > 0 ? `${counts.today} cuộc họp hôm nay` : null,
    counts.pendingInvitations > 0 ? `${counts.pendingInvitations} lời mời chưa trả lời` : null,
    counts.substitutesToDecide > 0 ? `${counts.substitutesToDecide} đề nghị cử người thay chờ bạn duyệt` : null,
    counts.roomsRejected > 0 ? `${counts.roomsRejected} cuộc họp không được duyệt phòng` : null,
    counts.changed > 0 ? `${counts.changed} cuộc họp có thay đổi` : null,
    counts.attendanceToLock > 0 ? `${counts.attendanceToLock} cuộc họp chưa chốt điểm danh` : null,
    counts.minutesToApprove > 0 ? `${counts.minutesToApprove} biên bản chờ bạn duyệt` : null,
  ].filter(Boolean)
  const tasks = [
    counts.tasksToDo > 0 ? `${counts.tasksToDo} việc sau họp mới giao, sắp đến hạn hoặc quá hạn` : null,
    counts.tasksToConfirm > 0 ? `${counts.tasksToConfirm} việc đã báo xong chờ bạn xác nhận` : null,
  ].filter(Boolean)
  const requests = counts.roomRequests > 0 ? `${counts.roomRequests} đặt phòng chờ duyệt` : null
  if (mine.length === 0 && tasks.length === 0 && !requests) {
    return null
  }
  const urgent =
    counts.pendingInvitations +
      counts.substitutesToDecide +
      counts.roomsRejected +
      counts.roomRequests +
      counts.attendanceToLock +
      counts.minutesToApprove +
      counts.tasksToDo +
      counts.tasksToConfirm >
    0
  return (
    <Alert
      type={urgent ? 'warning' : 'info'}
      showIcon
      title={`Phòng họp: ${[...mine, ...tasks, requests].filter(Boolean).join(', ')}.`}
      action={
        <Space orientation="vertical" size={0} align="end">
          {mine.length > 0 ? <Link to={MEETINGS_PATH}>Cuộc họp của tôi</Link> : null}
          {tasks.length > 0 ? <Link to={MEETING_TASKS_PATH}>Việc sau họp</Link> : null}
          {requests ? <Link to="/phong-hop/duyet-phong">Duyệt đặt phòng</Link> : null}
        </Space>
      }
    />
  )
}
