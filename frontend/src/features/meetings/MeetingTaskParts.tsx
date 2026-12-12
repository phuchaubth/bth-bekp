import { CheckCircleOutlined, CheckOutlined, EditOutlined, PlusOutlined, RollbackOutlined, StopOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  DatePicker,
  Descriptions,
  Drawer,
  Empty,
  Flex,
  Form,
  Input,
  Modal,
  Result,
  Skeleton,
  Space,
  Table,
  Tag,
  Timeline,
  Typography,
  type DescriptionsProps,
  type TableColumnsType,
} from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import {
  MEETING_LIMITS,
  MEETING_TASK_EVENT_LABELS,
  MEETING_TASK_STATUS_COLORS,
  MEETING_TASK_STATUS_LABELS,
  meetingKeys,
  meetingsApi,
  useMeetingTask,
  type Meeting,
  type MeetingTask,
} from '../../api/meetings'
import { useAuth } from '../../auth/authContext'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { dueDateText, isDueDateDisabled } from './meetingAfter'
import { API_DATE, meetingPath, personOption, SHOW_DATE } from './meetingHelpers'
import { MeetingFileList, MeetingFileUpload } from './MeetingFiles'
import { meetingFormErrors, useMeetingSaved } from './meetingMutations'
import { ReasonModal } from './MeetingModals'
import { PersonSelect } from './MeetingParts'

/** Trạng thái của việc, kèm quá hạn hoặc sắp đến hạn; việc người nhận chưa mở: "Mới" (với người nhận) hoặc "Người nhận chưa xem". */
export function TaskStatusTags({ task }: { task: MeetingTask }) {
  const { user } = useAuth()
  return (
    <Space size={4} wrap>
      <Tag color={MEETING_TASK_STATUS_COLORS[task.status]}>{MEETING_TASK_STATUS_LABELS[task.status]}</Tag>
      {task.overdue ? <Tag color="error">Quá hạn</Tag> : task.dueSoon ? <Tag color="orange">Sắp đến hạn</Tag> : null}
      {task.unseen ? task.assigneeUserId === user?.id ? <Tag color="red">Mới</Tag> : <Tag>Người nhận chưa xem</Tag> : null}
    </Space>
  )
}

const shortNote = (note: string) => (note.length > 140 ? `${note.slice(0, 140)}…` : note)

interface TaskTableProps {
  tasks: MeetingTask[]
  loading?: boolean
  /** Ghi tên cuộc họp dưới tên việc (trang Việc sau họp). */
  showMeeting?: boolean
  showAssignee?: boolean
  /** Xếp theo hạn hoàn thành (gần hạn lên trước). */
  sortByDue?: boolean
  emptyText: string
  onOpen: (taskId: string) => void
}

/** Bảng việc sau họp: bấm tên việc mở ngăn chi tiết. */
export function TaskTable({ tasks, loading = false, showMeeting = false, showAssignee = true, sortByDue = false, emptyText, onOpen }: TaskTableProps) {
  const columns: TableColumnsType<MeetingTask> = [
    {
      title: 'Việc',
      render: (_, row) => (
        <Space orientation="vertical" size={2}>
          <Button type="link" onClick={() => onOpen(row.id)} style={{ padding: 0, height: 'auto', whiteSpace: 'normal', textAlign: 'left', fontWeight: 500 }}>
            {row.title}
          </Button>
          {showMeeting ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Cuộc họp: {row.meetingTitle} ({dayjs(row.meetingStartsAtUtc).format(SHOW_DATE)})
            </Typography.Text>
          ) : null}
          {row.lastNote ? (
            <Typography.Text type="secondary" style={{ fontSize: 12, whiteSpace: 'pre-line' }}>
              Ghi chú gần nhất: {shortNote(row.lastNote)}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    ...(showAssignee
      ? [
          {
            title: 'Người thực hiện',
            width: 200,
            render: (_: unknown, row: MeetingTask) => (
              <>
                {row.assigneeName}
                {row.assigneeDepartmentName ? (
                  <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
                    {row.assigneeDepartmentName}
                  </Typography.Text>
                ) : null}
              </>
            ),
          },
        ]
      : []),
    {
      title: 'Hạn',
      width: 120,
      ...(sortByDue ? { sorter: (a: MeetingTask, b: MeetingTask) => a.dueDate.localeCompare(b.dueDate), defaultSortOrder: 'ascend' as const } : {}),
      render: (_, row) => dueDateText(row.dueDate),
    },
    { title: 'Trạng thái', width: 230, render: (_, row) => <TaskStatusTags task={row} /> },
  ]
  return (
    <Table
      rowKey="id"
      size="small"
      columns={columns}
      dataSource={tasks}
      loading={loading}
      pagination={tasks.length > 20 ? { pageSize: 20, showSizeChanger: false } : false}
      scroll={{ x: showAssignee ? 760 : 560 }}
      locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={emptyText} /> }}
    />
  )
}

/**
 * Việc giao sau họp ở trang chi tiết cuộc họp (quyết định 85c): người có tên trong cuộc họp xem danh sách việc; người tổ chức, chủ trì,
 * thư ký giao việc (từ giờ họp).
 */
export function TasksCard({ meeting }: { meeting: Meeting }) {
  const tasks = meeting.tasks ?? []
  const [assigning, setAssigning] = useState(false)
  const [openTask, setOpenTask] = useState<string | null>(null)
  if (!meeting.actions.assignTasks && tasks.length === 0) {
    return null
  }
  const done = tasks.filter((t) => t.status === 'Done').length
  const open = tasks.filter((t) => t.status !== 'Done' && t.status !== 'Cancelled').length
  return (
    <Card
      size="small"
      title={`Việc sau họp (${tasks.length})`}
      extra={
        <Space wrap>
          {tasks.length > 0 ? (
            <Typography.Text type="secondary">
              {done} đã hoàn thành · {open} chưa xong
            </Typography.Text>
          ) : null}
          {meeting.actions.assignTasks ? (
            <Button icon={<PlusOutlined />} onClick={() => setAssigning(true)}>
              Giao việc
            </Button>
          ) : null}
        </Space>
      }
      styles={{ body: { padding: 0 } }}
    >
      <TaskTable tasks={tasks} emptyText="Chưa giao việc nào." onOpen={setOpenTask} />
      {assigning ? <AssignTaskModal meeting={meeting} onClose={() => setAssigning(false)} /> : null}
      {openTask ? <TaskDrawer taskId={openTask} onClose={() => setOpenTask(null)} /> : null}
    </Card>
  )
}

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

interface AssignValues {
  title: string
  detail?: string
  assigneeUserIds: string[]
  dueDate: Dayjs | null
}

/**
 * Giao việc (người tổ chức, chủ trì, thư ký): nội dung, yêu cầu chi tiết, một hoặc nhiều người thực hiện (trong hoặc ngoài cuộc họp, mỗi
 * người một việc), hạn hoàn thành (từ hôm nay đến 2 năm).
 */
export function AssignTaskModal({ meeting, onClose }: { meeting: Meeting; onClose: () => void }) {
  const [form] = Form.useForm<AssignValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const known = meeting.invitees
    .filter((i) => i.response !== 'Replaced')
    .map((i) => personOption({ userId: i.userId, fullName: i.fullName, title: null, departmentName: i.departmentName }))
  const mutation = useMutation({
    mutationFn: (v: AssignValues) =>
      meetingsApi.assignTasks(meeting.summary.id, {
        title: v.title.trim(),
        detail: v.detail?.trim() ? v.detail.trim() : null,
        assigneeUserIds: v.assigneeUserIds,
        dueDate: v.dueDate ? v.dueDate.format(API_DATE) : '',
      }),
    onMutate: () => setErrors([]),
    onSuccess: (tasks) => {
      saved()
      void message.success(tasks.length === 1 ? `Đã giao việc cho ${tasks[0].assigneeName}.` : `Đã giao việc cho ${tasks.length} người.`)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title="Giao việc sau họp"
      okText="Giao việc"
      cancelText="Đóng"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Mỗi người nhận một việc riêng: tự ghi tiến độ, báo xong; người tổ chức, chủ trì, thư ký xác nhận hoàn thành hoặc trả lại.
      </Typography.Paragraph>
      <Form<AssignValues> form={form} layout="vertical" requiredMark={false} onFinish={(v) => mutation.mutate(v)}>
        <Form.Item name="title" label="Nội dung công việc" rules={[{ required: true, whitespace: true, message: 'Nhập nội dung công việc.' }]}>
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 6 }} maxLength={MEETING_LIMITS.taskTitle} showCount />
        </Form.Item>
        <Form.Item name="detail" label="Yêu cầu chi tiết">
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 8 }} maxLength={MEETING_LIMITS.taskDetail} showCount />
        </Form.Item>
        <Form.Item
          name="assigneeUserIds"
          label="Người thực hiện"
          rules={[{ required: true, type: 'array', min: 1, message: 'Chọn người thực hiện.' }]}
          extra="Chọn người có tên trong cuộc họp, hoặc gõ họ tên để tìm người ngoài cuộc họp."
        >
          <PersonSelect multiple known={known} placeholder="Chọn hoặc gõ họ tên để tìm" />
        </Form.Item>
        <Form.Item name="dueDate" label="Hạn hoàn thành" rules={[{ required: true, message: 'Chọn hạn hoàn thành.' }]}>
          <DatePicker format={SHOW_DATE} disabledDate={(date) => isDueDateDisabled(date)} style={{ width: 200 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface EditValues {
  title: string
  detail?: string
  dueDate: Dayjs | null
}

/** Sửa nội dung, hạn của việc chưa xong (người tổ chức, chủ trì, thư ký); đổi hạn thì lịch sử việc ghi hạn cũ, hạn mới. */
export function EditTaskModal({ task, onClose }: { task: MeetingTask; onClose: () => void }) {
  const [form] = Form.useForm<EditValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: EditValues) =>
      meetingsApi.updateTask(task.id, {
        title: v.title.trim(),
        detail: v.detail?.trim() ? v.detail.trim() : null,
        dueDate: v.dueDate ? v.dueDate.format(API_DATE) : '',
      }),
    onMutate: () => setErrors([]),
    onSuccess: () => {
      saved()
      void message.success('Đã sửa việc.')
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title="Sửa việc"
      okText="Lưu"
      cancelText="Đóng"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form<EditValues>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ title: task.title, detail: task.detail ?? '', dueDate: dayjs(task.dueDate) }}
        onFinish={(v) => mutation.mutate(v)}
      >
        <Form.Item name="title" label="Nội dung công việc" rules={[{ required: true, whitespace: true, message: 'Nhập nội dung công việc.' }]}>
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 6 }} maxLength={MEETING_LIMITS.taskTitle} showCount />
        </Form.Item>
        <Form.Item name="detail" label="Yêu cầu chi tiết">
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 8 }} maxLength={MEETING_LIMITS.taskDetail} showCount />
        </Form.Item>
        <Form.Item
          name="dueDate"
          label="Hạn hoàn thành"
          rules={[{ required: true, message: 'Chọn hạn hoàn thành.' }]}
          extra={`Người thực hiện: ${task.assigneeName}. Đổi hạn thì lịch sử việc ghi hạn cũ và hạn mới.`}
        >
          <DatePicker format={SHOW_DATE} disabledDate={(date) => isDueDateDisabled(date)} style={{ width: 200 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

type TaskDialog = 'progress' | 'report' | 'confirm' | 'return' | 'cancel' | 'edit'

/** Người nhận mở việc lần đầu: báo máy chủ đã xem (một lần), cập nhật số trên menu, danh sách việc. */
function useSeenOnOpen(task: MeetingTask | undefined) {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const sent = useRef<string | null>(null)
  const id = task?.id
  const meetingId = task?.meetingId
  const unseen = task !== undefined && task.unseen && task.assigneeUserId === user?.id
  useEffect(() => {
    if (!id || !meetingId || !unseen || sent.current === id) return
    sent.current = id
    void meetingsApi
      .seeTask(id)
      .then((seen) => {
        queryClient.setQueryData(meetingKeys.task(id), seen)
        void queryClient.invalidateQueries({ queryKey: meetingKeys.counts })
        void queryClient.invalidateQueries({ queryKey: ['meetings', 'tasks'] })
        void queryClient.invalidateQueries({ queryKey: meetingKeys.detail(meetingId) })
      })
      .catch(() => undefined)
  }, [id, meetingId, unseen, queryClient])
}

/**
 * Chi tiết một việc (quyết định 85c): nội dung, người thực hiện, hạn, trạng thái, file, lịch sử. Người nhận ghi tiến độ, báo xong (kèm
 * kết quả, file); người tổ chức, chủ trì, thư ký xác nhận hoàn thành, trả lại việc đã báo xong, sửa, hủy việc (ghi lý do).
 */
export function TaskDrawer({ taskId, onClose }: { taskId: string; onClose: () => void }) {
  const query = useMeetingTask(taskId)
  useSeenOnOpen(query.data)
  const [dialog, setDialog] = useState<TaskDialog | null>(null)
  const close = () => setDialog(null)
  const task = query.data
  return (
    <Drawer open onClose={onClose} size={Math.min(720, window.innerWidth)} title="Việc sau họp" destroyOnHidden>
      {query.isPending ? (
        <Skeleton active />
      ) : query.isError ? (
        <Result status="warning" title={errorMessage(query.error)} />
      ) : (
        <TaskView task={query.data} onAction={setDialog} />
      )}
      {task && dialog === 'progress' ? (
        <ReasonModal
          title="Ghi tiến độ"
          label="Tiến độ"
          okText="Lưu"
          maxLength={MEETING_LIMITS.taskNote}
          description="Người giao việc thấy tiến độ trong lịch sử việc."
          success="Đã ghi tiến độ."
          submit={(text) => meetingsApi.progressTask(task.id, text)}
          onClose={close}
        />
      ) : null}
      {task && dialog === 'report' ? (
        <ReasonModal
          title="Báo xong"
          label="Kết quả thực hiện"
          okText="Báo xong"
          maxLength={MEETING_LIMITS.taskNote}
          description="Có file kết quả thì đính kèm trước khi báo xong. Người giao việc xác nhận hoàn thành hoặc trả lại để làm tiếp."
          success="Đã báo xong, chờ xác nhận."
          submit={(text) => meetingsApi.reportTask(task.id, text)}
          onClose={close}
        />
      ) : null}
      {task && dialog === 'confirm' ? (
        <ReasonModal
          title="Xác nhận hoàn thành"
          label="Ghi chú"
          okText="Xác nhận"
          required={false}
          maxLength={MEETING_LIMITS.taskNote}
          description={
            task.status === 'Reported'
              ? 'Việc được ghi đã hoàn thành.'
              : 'Người thực hiện chưa báo xong: xác nhận thì việc được ghi đã hoàn thành.'
          }
          success="Đã xác nhận hoàn thành."
          submit={(text) => meetingsApi.confirmTask(task.id, text)}
          onClose={close}
        />
      ) : null}
      {task && dialog === 'return' ? (
        <ReasonModal
          title="Trả lại việc"
          label="Lý do trả lại"
          okText="Trả lại"
          danger
          maxLength={MEETING_LIMITS.taskNote}
          description="Người thực hiện thấy lý do và làm tiếp, rồi báo xong lại."
          success="Đã trả lại việc."
          submit={(text) => meetingsApi.returnTask(task.id, text)}
          onClose={close}
        />
      ) : null}
      {task && dialog === 'cancel' ? (
        <ReasonModal
          title="Hủy việc"
          label="Lý do hủy việc"
          okText="Hủy việc"
          danger
          maxLength={MEETING_LIMITS.taskNote}
          success="Đã hủy việc."
          submit={(text) => meetingsApi.cancelTask(task.id, text)}
          onClose={close}
        />
      ) : null}
      {task && dialog === 'edit' ? <EditTaskModal task={task} onClose={close} /> : null}
    </Drawer>
  )
}

function TaskView({ task, onAction }: { task: MeetingTask; onAction: (dialog: TaskDialog) => void }) {
  const actions = task.actions
  const last = task.events.length > 0 ? task.events[task.events.length - 1] : null
  const items: NonNullable<DescriptionsProps['items']> = [
    {
      key: 'meeting',
      label: 'Cuộc họp',
      children: task.meetingHidden ? (
        'Họp kín'
      ) : (
        <Link to={meetingPath(task.meetingId)}>
          {task.meetingTitle} ({dayjs(task.meetingStartsAtUtc).format(SHOW_DATE)})
        </Link>
      ),
    },
    {
      key: 'assignee',
      label: 'Người thực hiện',
      children: `${task.assigneeName}${task.assigneeDepartmentName ? ` – ${task.assigneeDepartmentName}` : ''}`,
    },
    { key: 'due', label: 'Hạn hoàn thành', children: dueDateText(task.dueDate) },
    { key: 'status', label: 'Trạng thái', children: <TaskStatusTags task={task} /> },
    { key: 'assigned', label: 'Người giao', children: `${task.assignedByName}, ${formatDateTime(task.assignedAtUtc)}` },
    ...(task.confirmedByName
      ? [{ key: 'confirmed', label: 'Xác nhận hoàn thành', children: `${task.confirmedByName}, ${formatDateTime(task.completedAtUtc)}` }]
      : []),
    ...(task.detail
      ? [
          {
            key: 'detail',
            label: 'Yêu cầu chi tiết',
            children: <Typography.Paragraph style={{ whiteSpace: 'pre-line', margin: 0 }}>{task.detail}</Typography.Paragraph>,
          },
        ]
      : []),
  ]
  items[items.length - 1] = { ...items[items.length - 1], span: 'filled' }
  const hasActions = actions.progress || actions.report || actions.confirm || actions.return || actions.edit || actions.cancel
  return (
    <Flex vertical gap={16}>
      <Typography.Title level={5} style={{ margin: 0, whiteSpace: 'pre-line' }}>
        {task.title}
      </Typography.Title>
      {task.status === 'Reported' && actions.confirm ? (
        <Alert
          type="info"
          showIcon
          title="Người thực hiện đã báo xong, chờ bạn xác nhận."
          description={task.lastNote ? `Kết quả: ${task.lastNote}` : undefined}
        />
      ) : null}
      {last?.kind === 'Returned' && actions.report ? (
        <Alert type="warning" showIcon title={`Người giao trả lại việc: ${last.note ?? ''}`} description={`${last.byName}, ${formatDateTime(last.atUtc)}`} />
      ) : null}
      {task.status === 'Cancelled' && last?.kind === 'Cancelled' ? (
        <Alert type="error" showIcon title={`Việc đã hủy: ${last.note ?? ''}`} description={`${last.byName}, ${formatDateTime(last.atUtc)}`} />
      ) : null}
      <Descriptions column={1} size="small" bordered items={items} />
      {hasActions ? (
        <Space wrap>
          {actions.progress ? (
            <Button icon={<EditOutlined />} onClick={() => onAction('progress')}>
              Ghi tiến độ
            </Button>
          ) : null}
          {actions.report ? (
            <Button type="primary" icon={<CheckOutlined />} onClick={() => onAction('report')}>
              Báo xong
            </Button>
          ) : null}
          {actions.confirm ? (
            <Button type="primary" icon={<CheckCircleOutlined />} onClick={() => onAction('confirm')}>
              Xác nhận hoàn thành
            </Button>
          ) : null}
          {actions.return ? (
            <Button danger icon={<RollbackOutlined />} onClick={() => onAction('return')}>
              Trả lại
            </Button>
          ) : null}
          {actions.edit ? (
            <Button icon={<EditOutlined />} onClick={() => onAction('edit')}>
              Sửa việc
            </Button>
          ) : null}
          {actions.cancel ? (
            <Button danger icon={<StopOutlined />} onClick={() => onAction('cancel')}>
              Hủy việc
            </Button>
          ) : null}
        </Space>
      ) : null}
      <Flex vertical gap={8}>
        <Typography.Text strong>File đính kèm ({task.files.length})</Typography.Text>
        <MeetingFileList files={task.files} empty="Chưa có file đính kèm." />
        {actions.attach ? <MeetingFileUpload meetingId={task.meetingId} taskId={task.id} count={task.files.length} /> : null}
      </Flex>
      <Flex vertical gap={8}>
        <Typography.Text strong>Lịch sử</Typography.Text>
        <Timeline
          items={task.events.map((event, index) => ({
            key: `${event.atUtc}-${index}`,
            title: formatDateTime(event.atUtc),
            content: (
              <>
                <div>
                  <Typography.Text strong>{MEETING_TASK_EVENT_LABELS[event.kind]}</Typography.Text> – {event.byName}
                </div>
                {event.note ? <div style={{ whiteSpace: 'pre-line' }}>{event.note}</div> : null}
              </>
            ),
          }))}
        />
      </Flex>
    </Flex>
  )
}
