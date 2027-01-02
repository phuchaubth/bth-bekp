import { DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, DatePicker, Popconfirm, Segmented, Select, Space, Table, Tabs, Typography, type TableColumnsType } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  ATTENDANCE_DEVICE_STATUS_LABELS,
  ATTENDANCE_SATURDAY_LABELS,
  attendanceApi,
  useAttendanceCampuses,
  useAttendanceDepartmentRules,
  useAttendanceDevices,
  useAttendanceExemptions,
  useAttendancePunchSettings,
  type AttendanceCampus,
  type AttendanceDepartmentRule,
  type AttendanceDevice,
  type AttendanceDeviceStatus,
  type AttendanceExemption,
  type AttendanceSaturday,
} from '../../api/attendance'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useAttendanceSaved } from './attendanceHelpers'
import { CampusModal, DeviceDecisionModal, ExemptionModal } from './PunchModals'
import { DeviceStatusTag } from './PunchParts'

/**
 * Cài đặt điểm danh (quyết định 81b), Phòng TCCB: ngày bắt đầu tính công theo điểm danh; cơ sở và giờ làm việc; cơ sở và thứ Bảy của
 * từng khoa/phòng; người được miễn điểm danh; duyệt điện thoại nhân viên đăng ký.
 */
export function PunchSettingsPage() {
  return (
    <>
      <PageHeader title="Cài đặt điểm danh" />
      <Card size="small">
        <Tabs
          items={[
            { key: 'devices', label: 'Duyệt điện thoại', children: <DevicesTab /> },
            { key: 'settings', label: 'Ngày áp dụng', children: <SettingsTab /> },
            { key: 'campuses', label: 'Cơ sở, giờ làm việc', children: <CampusesTab /> },
            { key: 'departments', label: 'Khoa/phòng', children: <DepartmentsTab /> },
            { key: 'exemptions', label: 'Miễn điểm danh', children: <ExemptionsTab /> },
          ]}
        />
      </Card>
    </>
  )
}

function SettingsTab() {
  const settings = useAttendancePunchSettings()
  const [value, setValue] = useState<Dayjs | null | undefined>(undefined)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const stored = settings.data?.punchFromDate ?? null
  const current = value === undefined ? (stored ? dayjs(stored) : null) : value
  const save = useMutation({
    mutationFn: (date: string | null) => attendanceApi.updatePunchSettings(date),
    onSuccess: (result) => {
      saved()
      setValue(undefined)
      void message.success(result.punchFromDate ? `Tính công theo điểm danh từ ${formatDate(result.punchFromDate)}.` : 'Đã thôi tính công theo điểm danh.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const picked = current ? current.format('YYYY-MM-DD') : null
  return (
    <>
      {settings.isError ? <Alert type="error" showIcon title={errorMessage(settings.error)} style={{ marginBottom: 12 }} /> : null}
      {settings.data && !settings.data.networksConfigured ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title="Chưa khai báo dải mạng của bệnh viện (Quản trị → Cấu hình hệ thống, thẻ Truy cập từ ngoài bệnh viện): nhân viên chưa đăng ký điện thoại, chưa điểm danh được."
        />
      ) : null}
      <Typography.Paragraph>
        Từ ngày áp dụng, ô ngày làm việc của người không được miễn tính theo điểm danh: buổi có điểm danh vào trước giờ ra và điểm danh ra sau
        giờ vào là X; không điểm danh để trống; chỉ một lần điểm danh thì chưa tính công (nhân viên đề nghị sửa công). Trước ngày áp dụng,
        bảng chấm công điền sẵn như trước. Chọn hôm nay hoặc ngày sau; để trống là thôi tính công theo điểm danh.
      </Typography.Paragraph>
      <Space wrap>
        <span>Tính công theo điểm danh từ ngày</span>
        <DatePicker
          aria-label="Ngày áp dụng điểm danh"
          format="DD/MM/YYYY"
          value={current}
          onChange={(v) => setValue(v)}
          disabledDate={(d) => d.isBefore(dayjs(), 'day') && d.format('YYYY-MM-DD') !== stored}
        />
        <Button type="primary" disabled={picked === stored} loading={save.isPending} onClick={() => save.mutate(picked)}>
          Lưu
        </Button>
      </Space>
    </>
  )
}

function CampusesTab() {
  const campuses = useAttendanceCampuses()
  const [editing, setEditing] = useState<AttendanceCampus | 'new' | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const remove = useMutation({
    mutationFn: (id: string) => attendanceApi.deleteCampus(id),
    onSuccess: () => {
      saved()
      void message.success('Đã xóa cơ sở.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const rows = campuses.data ?? []
  const columns: TableColumnsType<AttendanceCampus> = [
    { title: 'Cơ sở', dataIndex: 'name', width: 200 },
    { title: 'Buổi sáng', width: 130, render: (_, c) => `${c.morningStart} – ${c.morningEnd}` },
    { title: 'Buổi chiều', width: 130, render: (_, c) => `${c.afternoonStart} – ${c.afternoonEnd}` },
    { title: 'Cho phép trễ, sớm', width: 140, render: (_, c) => `${c.graceMinutes} phút` },
    { title: 'Số khoa/phòng', dataIndex: 'departmentCount', width: 120, align: 'right' },
    {
      title: '',
      width: 190,
      render: (_, c) => (
        <Space size={4}>
          <Button size="small" icon={<EditOutlined />} onClick={() => setEditing(c)}>
            Sửa
          </Button>
          <Popconfirm title={`Xóa ${c.name}?`} okText="Xóa" cancelText="Không" onConfirm={() => remove.mutate(c.id)}>
            <Button size="small" danger icon={<DeleteOutlined />} loading={remove.isPending && remove.variables === c.id}>
              Xóa
            </Button>
          </Popconfirm>
        </Space>
      ),
    },
  ]
  return (
    <>
      {campuses.isError ? <Alert type="error" showIcon title={errorMessage(campuses.error)} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph>
        Giờ đi trễ, về sớm của nhân viên tính theo cơ sở của khoa/phòng chính (gán ở thẻ Khoa/phòng). Trễ, sớm quá số phút cho phép thì vẫn tính
        công nhưng nhân viên phải giải trình. Thứ Bảy làm theo giờ ngày thường của cơ sở.
      </Typography.Paragraph>
      <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')} style={{ marginBottom: 12 }}>
        Thêm cơ sở
      </Button>
      <Table rowKey="id" size="small" loading={campuses.isFetching} columns={columns} dataSource={rows} pagination={false} scroll={{ x: 910 }} />
      {editing ? (
        <CampusModal
          campus={editing === 'new' ? null : editing}
          nextSortOrder={rows.reduce((max, c) => Math.max(max, c.sortOrder), 0) + 1}
          onClose={() => setEditing(null)}
        />
      ) : null}
    </>
  )
}

function DepartmentsTab() {
  const rules = useAttendanceDepartmentRules()
  const campuses = useAttendanceCampuses()
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const update = useMutation({
    mutationFn: ({ rule, campusId, saturday }: { rule: AttendanceDepartmentRule; campusId: string | null; saturday: AttendanceSaturday }) =>
      attendanceApi.updateDepartmentRule(rule.departmentId, campusId, saturday),
    onSuccess: (result) => {
      saved()
      void message.success(`Đã lưu ${result.departmentName}.`)
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const campusOptions = (campuses.data ?? []).map((c) => ({ value: c.id, label: c.name }))
  const columns: TableColumnsType<AttendanceDepartmentRule> = [
    {
      title: 'Khoa/Phòng',
      width: 260,
      render: (_, r) => (
        <span>
          {r.departmentName}
          {r.isActive ? null : <Typography.Text type="secondary"> (ngưng)</Typography.Text>}
        </span>
      ),
    },
    {
      title: 'Cơ sở',
      width: 220,
      render: (_, r) => (
        <Select
          aria-label={`Cơ sở của ${r.departmentName}`}
          showSearch
          optionFilterProp="label"
          style={{ width: 200 }}
          value={r.campusId ?? undefined}
          placeholder={r.campusName ? `${r.campusName} (mặc định)` : 'Chọn cơ sở'}
          options={campusOptions}
          onChange={(campusId) => update.mutate({ rule: r, campusId, saturday: r.saturday })}
        />
      ),
    },
    {
      title: 'Thứ Bảy',
      width: 220,
      render: (_, r) => (
        <Select
          aria-label={`Thứ Bảy của ${r.departmentName}`}
          showSearch
          optionFilterProp="label"
          style={{ width: 200 }}
          value={r.saturday}
          options={(Object.keys(ATTENDANCE_SATURDAY_LABELS) as AttendanceSaturday[]).map((value) => ({
            value,
            label: ATTENDANCE_SATURDAY_LABELS[value],
          }))}
          onChange={(saturday) => update.mutate({ rule: r, campusId: r.campusId, saturday })}
        />
      ),
    },
  ]
  return (
    <>
      {rules.isError ? <Alert type="error" showIcon title={errorMessage(rules.error)} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph>
        Mỗi khoa/phòng thuộc một cơ sở (chưa chọn thì dùng cơ sở đầu danh mục) và làm thứ Bảy theo khoa/phòng: không làm, buổi sáng hoặc cả
        ngày. Đổi xong có hiệu lực ngay cho cả bảng chấm công còn ở khoa.
      </Typography.Paragraph>
      <Table
        rowKey="departmentId"
        size="small"
        loading={rules.isFetching}
        columns={columns}
        dataSource={rules.data ?? []}
        pagination={false}
        scroll={{ x: 700 }}
      />
    </>
  )
}

function ExemptionsTab() {
  const exemptions = useAttendanceExemptions()
  const [adding, setAdding] = useState(false)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const remove = useMutation({
    mutationFn: (userId: string) => attendanceApi.removeExemption(userId),
    onSuccess: () => {
      saved()
      void message.success('Đã bỏ miễn điểm danh.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const rows = exemptions.data ?? []
  const columns: TableColumnsType<AttendanceExemption> = [
    { title: 'Nhân viên', dataIndex: 'fullName', width: 220 },
    { title: 'Khoa/Phòng', dataIndex: 'departmentName', width: 200 },
    { title: 'Ghi chú', dataIndex: 'note', width: 220 },
    { title: 'Người đánh dấu', width: 220, render: (_, e) => `${e.createdByName}, ${formatDateTime(e.createdAtUtc)}` },
    {
      title: '',
      width: 140,
      render: (_, e) => (
        <Popconfirm title={`Bỏ miễn điểm danh cho ${e.fullName}?`} okText="Bỏ miễn" cancelText="Không" onConfirm={() => remove.mutate(e.userId)}>
          <Button size="small" danger loading={remove.isPending && remove.variables === e.userId}>
            Bỏ miễn
          </Button>
        </Popconfirm>
      ),
    },
  ]
  return (
    <>
      {exemptions.isError ? <Alert type="error" showIcon title={errorMessage(exemptions.error)} style={{ marginBottom: 12 }} /> : null}
      <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)} style={{ marginBottom: 12 }}>
        Thêm người được miễn
      </Button>
      <Table
        rowKey="userId"
        size="small"
        loading={exemptions.isFetching}
        columns={columns}
        dataSource={rows}
        pagination={false}
        scroll={{ x: 1000 }}
        locale={{ emptyText: 'Chưa có người được miễn điểm danh.' }}
      />
      {adding ? <ExemptionModal existing={rows.map((e) => e.userId)} onClose={() => setAdding(false)} /> : null}
    </>
  )
}

const STATUS_FILTERS: { value: AttendanceDeviceStatus | 'all'; label: string }[] = [
  { value: 'Pending', label: 'Chờ duyệt' },
  { value: 'Approved', label: ATTENDANCE_DEVICE_STATUS_LABELS.Approved },
  { value: 'all', label: 'Tất cả' },
]

function DevicesTab() {
  const [status, setStatus] = useState<AttendanceDeviceStatus | 'all'>('Pending')
  const devices = useAttendanceDevices(status === 'all' ? null : status)
  const [deciding, setDeciding] = useState<{ device: AttendanceDevice; reject: boolean } | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const approve = useMutation({
    mutationFn: (id: string) => attendanceApi.approveDevice(id),
    onSuccess: (result) => {
      saved()
      void message.success(`Đã duyệt điện thoại của ${result.fullName}.`)
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const columns: TableColumnsType<AttendanceDevice> = [
    { title: 'Nhân viên', dataIndex: 'fullName', width: 200 },
    { title: 'Khoa/Phòng', dataIndex: 'departmentName', width: 180 },
    { title: 'Điện thoại', dataIndex: 'name', width: 180 },
    {
      title: 'Đăng ký',
      width: 200,
      render: (_, d) => (
        <Space orientation="vertical" size={0}>
          <span>{formatDateTime(d.registeredAtUtc)}</span>
          {d.registeredFromAddress ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Mạng {d.registeredFromAddress}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    {
      title: 'Trạng thái',
      width: 220,
      render: (_, d) => (
        <Space size={4} wrap>
          <DeviceStatusTag status={d.status} />
          {d.decisionNote ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {d.decisionNote}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    {
      title: '',
      width: 190,
      fixed: 'right',
      render: (_, d) =>
        d.status === 'Pending' ? (
          <Space size={4}>
            <Button size="small" type="primary" loading={approve.isPending && approve.variables === d.id} onClick={() => approve.mutate(d.id)}>
              Duyệt
            </Button>
            <Button size="small" danger onClick={() => setDeciding({ device: d, reject: true })}>
              Không duyệt
            </Button>
          </Space>
        ) : d.status === 'Approved' ? (
          <Button size="small" danger onClick={() => setDeciding({ device: d, reject: false })}>
            Gỡ
          </Button>
        ) : null,
    },
  ]
  return (
    <>
      {devices.isError ? <Alert type="error" showIcon title={errorMessage(devices.error)} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph>
        Nhân viên đăng ký điện thoại khi đang dùng Wi-Fi của bệnh viện. Mỗi người một điện thoại: duyệt điện thoại mới thì điện thoại cũ của
        người đó hết hiệu lực. Nghi đăng ký hộ (cùng một máy cho nhiều người, tên máy lạ) thì không duyệt và ghi lý do.
      </Typography.Paragraph>
      <Segmented
        aria-label="Trạng thái điện thoại"
        value={status}
        onChange={(value) => setStatus(value)}
        options={STATUS_FILTERS}
        style={{ marginBottom: 12 }}
      />
      <Table
        rowKey="id"
        size="small"
        loading={devices.isFetching}
        columns={columns}
        dataSource={devices.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        scroll={{ x: 1200 }}
        locale={{ emptyText: status === 'Pending' ? 'Không có điện thoại chờ duyệt.' : 'Không có điện thoại.' }}
      />
      {deciding ? <DeviceDecisionModal device={deciding.device} reject={deciding.reject} onClose={() => setDeciding(null)} /> : null}
    </>
  )
}
