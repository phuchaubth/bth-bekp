import { Alert, Card, DatePicker, Select, Space, Table, Tabs, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useSearchParams } from 'react-router'
import {
  describeAbsenceReasons,
  useAttendanceBoard,
  useAttendanceDepartmentRules,
  useAttendanceExplanations,
  type AttendancePunchBoardRow,
} from '../../api/attendance'
import { accountDepartments } from '../../api/auth'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { PunchDashboard } from './PunchDashboard'
import { PendingExplanationsCard } from './PunchExplanations'
import { LateEarly, PunchDayTag, PunchItemText, PunchTimes } from './PunchParts'

/** Giá trị "khoa" trên địa chỉ trang khi xem toàn viện. */
const HOSPITAL = 'toan-vien'
/** Giá trị "the" trên địa chỉ trang khi mở thẻ Bảng điểm danh; không có là thẻ Dashboard. */
const BOARD_TAB = 'bang'

/**
 * Theo dõi điểm danh. Thẻ Dashboard (mở sẵn, quyết định 89): số liệu trong ngày, xu hướng 7 ngày, nhật ký điểm danh của khoa/phòng;
 * Phòng TCCB và Ban Giám đốc xem thêm toàn viện. Thẻ Bảng điểm danh (quyết định 81b): giờ vào/ra từng nhân viên; người chấm công,
 * Phòng TCCB duyệt giải trình. Ban Giám đốc chỉ có thẻ Dashboard.
 */
export function PunchBoardPage() {
  const [params, setParams] = useSearchParams()
  const { user, hasPermission } = useAuth()
  const canBoard = hasPermission(Permissions.AttendanceDepartment) || hasPermission(Permissions.AttendanceManage)
  const seesHospital = hasPermission(Permissions.AttendanceManage) || hasPermission(Permissions.AttendanceOverview)
  const tab = canBoard && params.get('the') === BOARD_TAB ? 'board' : 'dashboard'
  // Khoa/phòng được xem: Phòng TCCB, Ban Giám đốc mọi khoa/phòng; người chấm công khoa/phòng của mình.
  const rules = useAttendanceDepartmentRules()
  const departments = (rules.data ?? []).filter((d) => d.isActive).map((d) => ({ id: d.departmentId, name: d.departmentName }))
  // Mặc định khoa/phòng chính của tài khoản (như trang Bảng chấm công), rồi khoa khác của tài khoản, rồi khoa đầu danh sách (quyết
  // định 87). Dashboard của Phòng TCCB, Ban Giám đốc mở sẵn toàn viện; Bảng điểm danh luôn xem một khoa/phòng.
  const mine = accountDepartments(user).map((d) => d.id)
  const fallback = mine.find((id) => departments.some((d) => d.id === id)) ?? departments[0]?.id ?? null
  const khoa = params.get('khoa') || null
  const hospital = seesHospital && tab === 'dashboard' && (khoa === null || khoa === HOSPITAL)
  const departmentId = hospital ? null : khoa && khoa !== HOSPITAL ? khoa : fallback
  // Ngày tương lai chưa có số liệu: không chọn được, địa chỉ trang ghi ngày tương lai thì xem hôm nay.
  const today = dayjs().format('YYYY-MM-DD')
  const ngay = params.get('ngay')
  const date = ngay && dayjs(ngay).isValid() && ngay <= today ? ngay : today

  const update = (next: { khoa?: string; ngay?: string; tab?: 'dashboard' | 'board' }) => {
    const search: Record<string, string> = {}
    const selected = next.khoa ?? khoa ?? (hospital ? HOSPITAL : departmentId)
    if (selected) {
      search.khoa = selected
    }
    search.ngay = next.ngay ?? date
    if ((next.tab ?? tab) === 'board') {
      search.the = BOARD_TAB
    }
    setParams(search, { replace: true })
  }

  const dashboard =
    hospital || departmentId !== null ? (
      <PunchDashboard
        key={departmentId ?? HOSPITAL}
        departmentId={departmentId}
        date={date}
        live={date === today}
        onOpenDepartment={(id) => update({ khoa: id, tab: 'dashboard' })}
        onOpenHospital={seesHospital ? () => update({ khoa: HOSPITAL, tab: 'dashboard' }) : undefined}
      />
    ) : rules.isLoading ? (
      <Card size="small" loading />
    ) : null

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
              value={hospital ? HOSPITAL : (departmentId ?? undefined)}
              placeholder="Chọn khoa/phòng"
              loading={rules.isLoading}
              onChange={(value) => update({ khoa: value })}
              options={[
                ...(seesHospital && tab === 'dashboard' ? [{ value: HOSPITAL, label: 'Toàn viện' }] : []),
                ...departments.map((d) => ({ value: d.id, label: d.name })),
              ]}
            />
            <DatePicker
              aria-label="Ngày"
              format="DD/MM/YYYY"
              allowClear={false}
              value={dayjs(date)}
              disabledDate={(day) => day.isAfter(dayjs(), 'day')}
              onChange={(value) => value && update({ ngay: value.format('YYYY-MM-DD') })}
            />
          </Space>
        }
      />
      {departments.length === 0 && rules.isSuccess && !seesHospital ? (
        <Alert type="warning" showIcon style={{ marginBottom: 16 }} title="Tài khoản chưa có khoa/phòng để theo dõi điểm danh." />
      ) : null}
      {canBoard ? (
        <Tabs
          activeKey={tab}
          onChange={(key) => update({ tab: key === 'board' ? 'board' : 'dashboard' })}
          destroyOnHidden
          items={[
            { key: 'dashboard', label: 'Dashboard', children: dashboard },
            { key: 'board', label: 'Bảng điểm danh', children: <PunchBoard departmentId={departmentId} date={date} /> },
          ]}
        />
      ) : (
        dashboard
      )}
    </>
  )
}

/** Thẻ Bảng điểm danh: giờ vào/ra trong ngày của từng nhân viên khoa/phòng, giải trình chờ duyệt. */
function PunchBoard({ departmentId, date }: { departmentId: string | null; date: string }) {
  const board = useAttendanceBoard(departmentId, date)
  const pending = useAttendanceExplanations('Pending')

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
    { title: 'Tình trạng', width: 230, render: (_, row) => <BoardStatus row={row} /> },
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

  return (
    <>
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
          scroll={{ x: 1130 }}
          locale={{ emptyText: 'Khoa/phòng chưa có nhân viên.' }}
        />
      </Card>
      <PendingExplanationsCard explanations={pending.data ?? []} loading={pending.isFetching} error={pending.error} />
    </>
  )
}

/**
 * Tình trạng trong ngày như thẻ Dashboard (quyết định 90): chưa điểm danh và mọi buổi phải làm đều có lý do (nghỉ phép, lịch trực, người
 * chấm công ghi) thì "Vắng có lý do", không ghi "Chưa điểm danh"; hôm nay chưa đến giờ buổi phải làm đầu tiên thì "Chưa đến giờ làm"; kèm
 * lý do từng buổi (ví dụ nghỉ phép buổi sáng, buổi chiều vẫn đi làm).
 */
function BoardStatus({ row }: { row: AttendancePunchBoardRow }) {
  if (row.exempt) {
    return <Tag>Miễn điểm danh</Tag>
  }
  return (
    <Space orientation="vertical" size={2}>
      {row.group === 'Excused' ? <Tag color="blue">Vắng có lý do</Tag> : row.notDueYet ? <Tag>Chưa đến giờ làm</Tag> : <PunchDayTag day={row.day} />}
      {describeAbsenceReasons(row.reasons).map((text) => (
        <Typography.Text key={text} type="secondary" style={{ fontSize: 12 }}>
          {text}
        </Typography.Text>
      ))}
    </Space>
  )
}
