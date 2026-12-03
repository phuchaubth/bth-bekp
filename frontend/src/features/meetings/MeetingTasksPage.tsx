import { Alert, Flex, Select, Tabs, Typography } from 'antd'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { useMeetingCounts, useMeetingTasks } from '../../api/meetings'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { parseTaskFilter, TASK_FILTERS, taskMatches } from './meetingAfter'
import { TaskDrawer, TaskTable } from './MeetingTaskParts'

/**
 * Việc sau họp (quyết định 85c): "Việc của tôi" là việc người khác giao cho tôi (ghi tiến độ, báo xong); "Việc tôi giao, theo dõi" là việc
 * của các cuộc họp tôi tổ chức, chủ trì, làm thư ký (xác nhận hoàn thành, trả lại, sửa, hủy). Lọc theo trạng thái; bấm tên việc mở chi
 * tiết. Số trên menu: việc của tôi mới giao chưa xem, sắp đến hạn, quá hạn và việc đã báo xong chờ tôi xác nhận.
 */
export function MeetingTasksPage() {
  const [params, setParams] = useSearchParams()
  const assigned = params.get('xem') === 'toi-giao'
  const filter = parseTaskFilter(params.get('loc'))
  const tasks = useMeetingTasks(assigned)
  const counts = useMeetingCounts(true).data
  const [openTask, setOpenTask] = useState<string | null>(null)
  const rows = (tasks.data ?? []).filter((task) => taskMatches(task, filter))

  const update = (key: 'xem' | 'loc', value: string | null) => {
    const next = new URLSearchParams(params)
    if (value === null) next.delete(key)
    else next.set(key, value)
    setParams(next, { replace: true })
  }

  const notices = [
    counts && counts.tasksToDo > 0 ? `${counts.tasksToDo} việc của bạn mới giao, sắp đến hạn hoặc quá hạn` : null,
    counts && counts.tasksToConfirm > 0 ? `${counts.tasksToConfirm} việc đã báo xong chờ bạn xác nhận` : null,
  ].filter(Boolean)

  return (
    <>
      <PageHeader title="Việc sau họp" />
      {notices.length > 0 ? <Alert type="warning" showIcon title={`Cần chú ý: ${notices.join('; ')}.`} style={{ marginBottom: 16 }} /> : null}
      <Tabs
        activeKey={assigned ? 'assigned' : 'mine'}
        onChange={(key) => update('xem', key === 'assigned' ? 'toi-giao' : null)}
        items={[
          { key: 'mine', label: `Việc của tôi${counts && counts.tasksToDo > 0 ? ` (${counts.tasksToDo})` : ''}` },
          { key: 'assigned', label: `Việc tôi giao, theo dõi${counts && counts.tasksToConfirm > 0 ? ` (${counts.tasksToConfirm})` : ''}` },
        ]}
      />
      <Flex align="center" gap={8} wrap style={{ marginBottom: 12 }}>
        <Typography.Text>Trạng thái</Typography.Text>
        <Select
          aria-label="Trạng thái"
          value={filter}
          onChange={(value) => update('loc', value === 'open' ? null : value)}
          options={TASK_FILTERS}
          showSearch
          optionFilterProp="label"
          style={{ width: 240 }}
        />
        <Typography.Text type="secondary">
          {assigned
            ? 'Việc của các cuộc họp bạn tổ chức, chủ trì hoặc làm thư ký.'
            : 'Việc người khác giao cho bạn: ghi tiến độ, báo xong kèm kết quả, file.'}
        </Typography.Text>
      </Flex>
      {tasks.isError ? <Alert type="error" showIcon title={errorMessage(tasks.error)} style={{ marginBottom: 16 }} /> : null}
      <TaskTable
        tasks={rows}
        loading={tasks.isFetching}
        showMeeting
        showAssignee={assigned}
        sortByDue
        emptyText={assigned ? 'Không có việc nào bạn giao ở trạng thái này.' : 'Không có việc nào của bạn ở trạng thái này.'}
        onOpen={setOpenTask}
      />
      {openTask ? <TaskDrawer taskId={openTask} onClose={() => setOpenTask(null)} /> : null}
    </>
  )
}
