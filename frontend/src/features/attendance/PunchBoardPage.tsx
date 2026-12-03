import { Alert, Button, Card, DatePicker, Select, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import {
  ATTENDANCE_EXPLANATION_KIND_LABELS,
  ATTENDANCE_OWN_REQUEST_HINT,
  useAttendanceBoard,
  useAttendanceDepartmentRules,
  useAttendanceExplanations,
  type AttendanceExplanation,
  type AttendancePunchBoardRow,
} from '../../api/attendance'
import { accountDepartments } from '../../api/auth'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { ExplanationDecisionModal } from './PunchModals'
import { ExplanationStatusTag, LateEarly, PunchDayTag, PunchItemText, PunchTimes } from './PunchParts'

/**
 * Theo dõi điểm danh (quyết định 81b): người chấm công xem điểm danh trong ngày của nhân viên khoa/phòng mình (Phòng TCCB: mọi khoa/phòng),
 * giờ vào/ra, đi trễ, về sớm, thiếu điểm danh; chấp nhận hoặc không chấp nhận giải trình của nhân viên khoa/phòng mình.
 */
export function PunchBoardPage() {
  const [params, setParams] = useSearchParams()
  const { user } = useAuth()
  // Khoa/phòng được xem: Phòng TCCB mọi khoa/phòng, người chấm công khoa/phòng của mình.
  const rules = useAttendanceDepartmentRules()
  const departments = (rules.data ?? []).filter((d) => d.isActive).map((d) => ({ id: d.departmentId, name: d.departmentName }))
  // Mặc định khoa/phòng chính của tài khoản (như trang Bảng chấm công), rồi khoa khác của tài khoản, rồi khoa đầu danh sách. Trước
  // đây trang mở khoa đầu danh sách theo tên: Phòng TCCB, người xem nhiều khoa không thấy tên mình vì đang xem khoa khác.
  const mine = accountDepartments(user).map((d) => d.id)
  const departmentId = params.get('khoa') ?? mine.find((id) => departments.some((d) => d.id === id)) ?? departments[0]?.id ?? null
  const date = params.get('ngay') && dayjs(params.get('ngay')).isValid() ? params.get('ngay')! : dayjs().format('YYYY-MM-DD')
  const board = useAttendanceBoard(departmentId, date)
  const pending = useAttendanceExplanations('Pending')
  const [deciding, setDeciding] = useState<{ explanation: AttendanceExplanation; accept: boolean } | null>(null)

  const update = (next: { khoa?: string; ngay?: string }) =>
    setParams({ khoa: next.khoa ?? departmentId ?? '', ngay: next.ngay ?? date }, { replace: true })

  const columns: TableColumnsType<AttendancePunchBoardRow> = [
    {
      title: 'Nhân viên',
      width: 220,
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <span>{row.fullName}</span>
          {row.title ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.title}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    { title: 'Vào – ra', width: 120, render: (_, row) => <PunchTimes day={row.day} /> },
    {
      title: 'Tình trạng',
      width: 170,
      render: (_, row) => (row.exempt ? <Tag>Miễn điểm danh</Tag> : <PunchDayTag day={row.day} />),
    },
    { title: 'Trễ, sớm', width: 260, render: (_, row) => <LateEarly day={row.day} /> },
    {
      title: 'Các lần điểm danh',
      width: 300,
      render: (_, row) =>
        row.punches.length === 0 ? (
          <Typography.Text type="secondary">—</Typography.Text>
        ) : (
          <Space orientation="vertical" size={0}>
            {row.punches.map((p) => (
              <PunchItemText key={p.occurredAtUtc} punch={p} />
            ))}
          </Space>
        ),
    },
  ]

  const explanationColumns: TableColumnsType<AttendanceExplanation> = [
    { title: 'Ngày', width: 100, render: (_, e) => formatDate(e.date) },
    { title: 'Nhân viên', dataIndex: 'requestedByName', width: 200 },
    { title: 'Khoa/Phòng', dataIndex: 'departmentName', width: 180 },
    { title: 'Loại', width: 140, render: (_, e) => `${ATTENDANCE_EXPLANATION_KIND_LABELS[e.kind]} ${e.minutes} phút` },
    { title: 'Lý do', dataIndex: 'reason', width: 260 },
    { title: 'Gửi lúc', width: 140, render: (_, e) => formatDateTime(e.createdAtUtc) },
    {
      title: '',
      width: 240,
      fixed: 'right',
      render: (_, e) =>
        e.canDecide ? (
          <Space size={4}>
            <Button size="small" type="primary" onClick={() => setDeciding({ explanation: e, accept: true })}>
              Chấp nhận
            </Button>
            <Button size="small" danger onClick={() => setDeciding({ explanation: e, accept: false })}>
              Không chấp nhận
            </Button>
          </Space>
        ) : (
          <Space orientation="vertical" size={0}>
            <ExplanationStatusTag explanation={e} />
            {e.status === 'Pending' && e.userId === user?.id ? (
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {ATTENDANCE_OWN_REQUEST_HINT}
              </Typography.Text>
            ) : null}
          </Space>
        ),
    },
  ]

  return (
    <>
      <PageHeader
        title="Theo dõi điểm danh"
        extra={
          <Space wrap>
            <Select
              aria-label="Khoa/Phòng"
              showSearch
              optionFilterProp="label"
              style={{ minWidth: 240 }}
              value={departmentId ?? undefined}
              placeholder="Chọn khoa/phòng"
              loading={rules.isLoading}
              onChange={(value) => update({ khoa: value })}
              options={departments.map((d) => ({ value: d.id, label: d.name }))}
            />
            <DatePicker
              aria-label="Ngày"
              format="DD/MM/YYYY"
              allowClear={false}
              value={dayjs(date)}
              onChange={(value) => value && update({ ngay: value.format('YYYY-MM-DD') })}
            />
          </Space>
        }
      />
      {departments.length === 0 && rules.isSuccess ? (
        <Alert type="warning" showIcon style={{ marginBottom: 16 }} title="Tài khoản chưa có khoa/phòng để theo dõi điểm danh." />
      ) : null}
      {board.isError ? <Alert type="error" showIcon style={{ marginBottom: 16 }} title={errorMessage(board.error)} /> : null}
      {board.data?.punchFromDate === null ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title="Phòng TCCB chưa chọn ngày bắt đầu tính công theo điểm danh: điểm danh đang ghi lại để làm quen, bảng chấm công vẫn điền sẵn như trước."
        />
      ) : null}
      <Card
        size="small"
        title={board.data ? `${board.data.departmentName}, ngày ${formatDate(board.data.date)}` : 'Điểm danh trong ngày'}
        style={{ marginBottom: 16 }}
      >
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
          Gồm nhân viên có khoa/phòng chính là khoa/phòng này. Người khoa khác được thêm vào bảng chấm công của khoa xem ở khoa/phòng chính
          của họ.
        </Typography.Paragraph>
        <Table
          rowKey="userId"
          size="small"
          loading={board.isFetching}
          columns={columns}
          dataSource={board.data?.rows ?? []}
          pagination={false}
          scroll={{ x: 1070 }}
          locale={{ emptyText: 'Khoa/phòng chưa có nhân viên.' }}
        />
      </Card>
      <Card size="small" title="Giải trình chờ duyệt">
        {pending.isError ? <Alert type="error" showIcon title={errorMessage(pending.error)} style={{ marginBottom: 12 }} /> : null}
        <Table
          rowKey="id"
          size="small"
          loading={pending.isFetching}
          columns={explanationColumns}
          dataSource={pending.data ?? []}
          pagination={false}
          scroll={{ x: 1260 }}
          locale={{ emptyText: 'Không có giải trình chờ duyệt.' }}
        />
      </Card>
      {deciding ? (
        <ExplanationDecisionModal explanation={deciding.explanation} accept={deciding.accept} onClose={() => setDeciding(null)} />
      ) : null}
    </>
  )
}
