import { Alert, Button, Card, Col, Row, Space, Table, Tag, Typography, theme, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useState, type KeyboardEvent, type ReactNode } from 'react'
import {
  ATTENDANCE_DASHBOARD_REFRESH_MS,
  ATTENDANCE_PUNCH_METHOD_LABELS,
  describeAbsenceReasons,
  formatPresenceRate,
  formatPunchTime,
  useAttendanceDashboard,
  useAttendanceDashboardTrend,
  useAttendanceExplanations,
  type AttendanceDashboardDepartment,
  type AttendanceDashboardLogEntry,
  type AttendanceDashboardPerson,
  type AttendanceDashboardTotals,
  type AttendanceDashboardTrend,
} from '../../api/attendance'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { Busy, ChartCard } from '../../components/DashboardCards'
import { SERIES_COLORS, formatNumber } from '../../components/chartUtils'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { PendingExplanationsCard } from './PunchExplanations'

type GroupKey = 'missing' | 'late' | 'early' | 'excused' | 'present' | 'notRequired'

/** Các nhóm nhân viên của khoa/phòng theo thứ tự trên trang; đi trễ, về sớm nằm trong đã vào. */
const GROUPS: { key: GroupKey; label: string; match: (person: AttendanceDashboardPerson) => boolean }[] = [
  { key: 'missing', label: 'Chưa điểm danh', match: (p) => p.group === 'Missing' },
  { key: 'late', label: 'Đi trễ', match: (p) => p.late },
  { key: 'early', label: 'Về sớm', match: (p) => p.early },
  { key: 'excused', label: 'Vắng có lý do', match: (p) => p.group === 'Excused' },
  { key: 'present', label: 'Đã vào', match: (p) => p.group === 'Present' },
  { key: 'notRequired', label: 'Không phải điểm danh', match: (p) => p.group === 'NotRequired' },
]

/**
 * Thẻ Dashboard của trang Theo dõi điểm danh (quyết định 89): ô số liệu, xu hướng 7 ngày, bảng các khoa/phòng (toàn viện) hoặc nhân
 * viên theo nhóm (một khoa/phòng, bấm ô số liệu để lọc), giải trình chờ duyệt, nhật ký điểm danh. Hôm nay tự làm mới mỗi 15 giây.
 */
export function PunchDashboard({
  departmentId,
  date,
  live,
  onOpenDepartment,
  onOpenHospital,
}: {
  /** Khoa/phòng đang xem; null là toàn viện. */
  departmentId: string | null
  date: string
  /** Đang xem hôm nay: tự làm mới. */
  live: boolean
  onOpenDepartment: (departmentId: string) => void
  /** Có thì hiện nút "Xem toàn viện" ở dashboard của khoa/phòng (Phòng TCCB, Ban Giám đốc). */
  onOpenHospital?: () => void
}) {
  const { hasPermission } = useAuth()
  const dashboard = useAttendanceDashboard(departmentId, date, live)
  const trend = useAttendanceDashboardTrend(departmentId, date, live)
  // Ban Giám đốc chỉ xem số liệu: không đọc, không duyệt giải trình.
  const seesExplanations = hasPermission(Permissions.AttendanceDepartment) || hasPermission(Permissions.AttendanceManage)
  const pending = useAttendanceExplanations('Pending', seesExplanations)
  const [filter, setFilter] = useState<GroupKey | null>(null)
  const data = dashboard.data

  if (!data) {
    return dashboard.isError ? <Alert type="error" showIcon title={errorMessage(dashboard.error)} /> : <Card size="small" loading />
  }

  const hospital = data.departmentId === null
  const totals = data.totals
  const updatedAt = dayjs(data.generatedAtUtc).format('HH:mm:ss')
  const groups = GROUPS.map((g) => ({ ...g, people: data.people.filter(g.match) }))
  const select = (key: GroupKey | null) => (hospital ? undefined : () => setFilter((current) => (current === key ? null : key)))
  // Toàn viện: chỉ giải trình mình được duyệt; một khoa/phòng: giải trình của nhân viên khoa/phòng đó.
  const explanations = (pending.data ?? []).filter((e) => (hospital ? e.canDecide : e.departmentId === data.departmentId))

  return (
    <Busy busy={dashboard.isPlaceholderData}>
      <Space orientation="vertical" size={16} style={{ width: '100%' }}>
        {data.punchFromDate === null ? (
          <Alert
            type="info"
            showIcon
            title="Phòng TCCB chưa chọn ngày bắt đầu tính công theo điểm danh: dashboard tính theo các lượt điểm danh đã ghi để theo dõi, bảng chấm công vẫn điền sẵn như trước."
          />
        ) : data.date < data.punchFromDate ? (
          <Alert
            type="info"
            showIcon
            title={`Ngày đang xem trước ngày bắt đầu tính công theo điểm danh (${formatDate(data.punchFromDate)}): số liệu chỉ để theo dõi, bảng chấm công ngày này không tính theo điểm danh.`}
          />
        ) : null}
        {dashboard.isError ? <Alert type="error" showIcon title={errorMessage(dashboard.error)} /> : null}
        <Space wrap size={[12, 4]} style={{ width: '100%' }}>
          <Typography.Text strong>
            {hospital ? 'Toàn viện' : data.departmentName}, ngày {formatDate(data.date)}
          </Typography.Text>
          <Typography.Text type="secondary">
            {live
              ? `Tự cập nhật mỗi ${ATTENDANCE_DASHBOARD_REFRESH_MS / 1000} giây · Cập nhật lúc ${updatedAt}`
              : `Ngày đã qua, không tự cập nhật · Số liệu lúc ${updatedAt}`}
          </Typography.Text>
          {onOpenHospital && !hospital ? (
            <Button size="small" onClick={onOpenHospital}>
              Xem toàn viện
            </Button>
          ) : null}
        </Space>
        <Row gutter={[12, 12]}>
          <Col flex="1 1 150px">
            <Tile label="Phải điểm danh" value={formatNumber(totals.required)} note={`trên ${formatNumber(totals.staff)} nhân viên`} selected={!hospital && filter === null} onSelect={hospital ? undefined : () => setFilter(null)} />
          </Col>
          <Col flex="1 1 150px">
            <Tile label="Đã vào" value={formatNumber(totals.present)} note="có điểm danh trong ngày" selected={filter === 'present'} onSelect={select('present')} />
          </Col>
          <Col flex="1 1 150px">
            <Tile label="Đi trễ" value={formatNumber(totals.late)} note="quá số phút cho phép" selected={filter === 'late'} onSelect={select('late')} />
          </Col>
          <Col flex="1 1 150px">
            <Tile label="Về sớm" value={formatNumber(totals.early)} note="quá số phút cho phép" selected={filter === 'early'} onSelect={select('early')} />
          </Col>
          <Col flex="1 1 150px">
            <Tile
              label="Chưa điểm danh"
              value={formatNumber(totals.missing)}
              note={totals.notDueYet > 0 ? `${formatNumber(totals.notDueYet)} người chưa đến giờ làm` : 'không có lý do vắng'}
              selected={filter === 'missing'}
              onSelect={select('missing')}
            />
          </Col>
          <Col flex="1 1 150px">
            <Tile label="Vắng có lý do" value={formatNumber(totals.excused)} note="nghỉ phép, lịch trực, khoa ghi" selected={filter === 'excused'} onSelect={select('excused')} />
          </Col>
          <Col flex="1 1 150px">
            <Tile label="Tỉ lệ có mặt" value={formatPresenceRate(totals.rate)} note="đã vào ÷ (phải điểm danh − vắng có lý do)" />
          </Col>
        </Row>
        <TrendCharts trend={trend.data} />
        {hospital ? (
          <DepartmentTable departments={data.departments} onOpen={onOpenDepartment} />
        ) : (
          (filter === null ? groups : groups.filter((g) => g.key === filter)).map((g) => (
            <PeopleCard key={g.key} title={`${g.label} (${g.people.length})`} people={g.people} onShowAll={filter === null ? undefined : () => setFilter(null)} />
          ))
        )}
        {seesExplanations ? <PendingExplanationsCard explanations={explanations} loading={pending.isFetching} error={pending.error} /> : null}
        <LogCard log={data.log} total={data.logTotal} hospital={hospital} />
      </Space>
    </Busy>
  )
}

/** Ô số liệu; ở dashboard của khoa/phòng bấm để lọc danh sách nhân viên (bấm lại để bỏ lọc). */
function Tile({ label, value, note, selected, onSelect }: { label: string; value: ReactNode; note: string; selected?: boolean; onSelect?: () => void }) {
  const { token } = theme.useToken()
  const clickable = onSelect !== undefined
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault()
      onSelect?.()
    }
  }
  return (
    <Card
      size="small"
      hoverable={clickable}
      role={clickable ? 'button' : 'group'}
      aria-label={clickable ? undefined : label}
      aria-pressed={clickable ? Boolean(selected) : undefined}
      tabIndex={clickable ? 0 : undefined}
      onClick={onSelect}
      onKeyDown={clickable ? onKeyDown : undefined}
      style={{
        height: '100%',
        cursor: clickable ? 'pointer' : undefined,
        borderColor: selected ? token.colorPrimary : undefined,
        boxShadow: selected ? `0 0 0 1px ${token.colorPrimary}` : undefined,
      }}
    >
      <Typography.Text type="secondary">{label}</Typography.Text>
      <div style={{ fontSize: 28, fontWeight: 600, lineHeight: 1.3, margin: '2px 0 4px' }}>{value}</div>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
        {note}
      </Typography.Text>
    </Card>
  )
}

/** Hai biểu đồ nhỏ 7 ngày: tỉ lệ có mặt; số người đi trễ, về sớm. Ngày không ai phải điểm danh không có số. */
function TrendCharts({ trend }: { trend: AttendanceDashboardTrend | undefined }) {
  if (!trend) {
    return null
  }
  const days = trend.days
  const labels = days.map((d) => dayjs(d.date).format('DD/MM'))
  const fullLabels = days.map((d) => formatDate(d.date))
  const working = (totals: AttendanceDashboardTotals, value: number) => (totals.required > 0 ? value : null)
  const note = 'Ngày không ai phải điểm danh (Chủ nhật, ngày lễ, thứ Bảy không làm) không có số.'
  return (
    <Row gutter={[12, 12]}>
      <Col xs={24} lg={12}>
        <ChartCard
          title="Tỉ lệ có mặt 7 ngày (%)"
          note={note}
          chart={{
            title: 'Tỉ lệ có mặt 7 ngày',
            labels,
            fullLabels,
            height: 180,
            series: [{ name: 'Tỉ lệ có mặt (%)', color: SERIES_COLORS[0], values: days.map((d) => d.totals.rate) }],
            details: (index) => {
              const t = days[index].totals
              return [`Phải điểm danh: ${t.required}`, `Đã vào: ${t.present}`, `Vắng có lý do: ${t.excused}`, `Chưa điểm danh: ${t.missing}`]
            },
          }}
        />
      </Col>
      <Col xs={24} lg={12}>
        <ChartCard
          title="Đi trễ, về sớm 7 ngày (người)"
          note={note}
          chart={{
            title: 'Đi trễ, về sớm 7 ngày',
            labels,
            fullLabels,
            height: 180,
            series: [
              { name: 'Đi trễ', color: SERIES_COLORS[1], values: days.map((d) => working(d.totals, d.totals.late)) },
              { name: 'Về sớm', color: SERIES_COLORS[2], values: days.map((d) => working(d.totals, d.totals.early)) },
            ],
          }}
        />
      </Col>
    </Row>
  )
}

/** Bảng các khoa/phòng (toàn viện); bấm tên khoa/phòng để xem chi tiết. */
function DepartmentTable({ departments, onOpen }: { departments: AttendanceDashboardDepartment[]; onOpen: (departmentId: string) => void }) {
  const count = (pick: (t: AttendanceDashboardTotals) => number) => ({
    align: 'right' as const,
    sorter: (a: AttendanceDashboardDepartment, b: AttendanceDashboardDepartment) => pick(a.totals) - pick(b.totals),
    render: (_: unknown, d: AttendanceDashboardDepartment) => formatNumber(pick(d.totals)),
  })
  const columns: TableColumnsType<AttendanceDashboardDepartment> = [
    {
      title: 'Khoa/Phòng',
      width: 240,
      sorter: (a, b) => a.departmentName.localeCompare(b.departmentName, 'vi'),
      render: (_, d) => (
        <Button type="link" style={{ padding: 0, height: 'auto', whiteSpace: 'normal', textAlign: 'left' }} onClick={() => onOpen(d.departmentId)}>
          {d.departmentName}
        </Button>
      ),
    },
    { title: 'Phải điểm danh', width: 120, ...count((t) => t.required) },
    { title: 'Đã vào', width: 90, ...count((t) => t.present) },
    { title: 'Đi trễ', width: 90, ...count((t) => t.late) },
    { title: 'Về sớm', width: 90, ...count((t) => t.early) },
    {
      ...count((t) => t.missing),
      title: 'Chưa điểm danh',
      width: 150,
      render: (_, d) =>
        d.totals.notDueYet > 0 ? (
          <span>
            {formatNumber(d.totals.missing)}{' '}
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              ({formatNumber(d.totals.notDueYet)} chưa đến giờ)
            </Typography.Text>
          </span>
        ) : (
          formatNumber(d.totals.missing)
        ),
    },
    { title: 'Vắng có lý do', width: 120, ...count((t) => t.excused) },
    {
      title: '% có mặt',
      width: 100,
      align: 'right',
      sorter: (a, b) => (a.totals.rate ?? -1) - (b.totals.rate ?? -1),
      render: (_, d) => formatPresenceRate(d.totals.rate),
    },
  ]
  return (
    <Card size="small" title="Các khoa/phòng" extra={<Typography.Text type="secondary">Bấm tên khoa/phòng để xem chi tiết</Typography.Text>}>
      <Table
        rowKey="departmentId"
        size="small"
        columns={columns}
        dataSource={departments}
        pagination={false}
        scroll={{ x: 1000 }}
        locale={{ emptyText: 'Chưa có khoa/phòng nào có nhân viên.' }}
      />
    </Card>
  )
}

/** Một nhóm nhân viên của khoa/phòng: giờ vào, ra; đi trễ, về sớm; lý do vắng. */
function PeopleCard({ title, people, onShowAll }: { title: string; people: AttendanceDashboardPerson[]; onShowAll?: () => void }) {
  const columns: TableColumnsType<AttendanceDashboardPerson> = [
    {
      title: 'Nhân viên',
      width: 240,
      render: (_, p) => (
        <Space orientation="vertical" size={0}>
          <span>{p.fullName}</span>
          {p.title ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {p.title}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    {
      title: 'Vào – ra',
      width: 120,
      render: (_, p) => (p.in || p.out ? `${formatPunchTime(p.in)} – ${formatPunchTime(p.out)}` : <Typography.Text type="secondary">—</Typography.Text>),
    },
    { title: 'Ghi chú', render: (_, p) => <PersonNotes person={p} /> },
  ]
  return (
    <Card
      size="small"
      title={title}
      extra={
        onShowAll ? (
          <Button size="small" type="link" onClick={onShowAll}>
            Xem tất cả
          </Button>
        ) : null
      }
    >
      <Table rowKey="userId" size="small" columns={columns} dataSource={people} pagination={false} scroll={{ x: 640 }} locale={{ emptyText: 'Không có ai.' }} />
    </Card>
  )
}

function PersonNotes({ person }: { person: AttendanceDashboardPerson }) {
  const reasons = describeAbsenceReasons(person.reasons)
  return (
    <Space size={[4, 2]} wrap>
      {person.late ? <Tag color="red">Trễ {person.lateMinutes} phút</Tag> : null}
      {person.early ? <Tag color="orange">Sớm {person.earlyMinutes} phút</Tag> : null}
      {person.notDueYet ? <Tag>Chưa đến giờ làm</Tag> : null}
      {person.exempt ? <Tag>Miễn điểm danh</Tag> : person.group === 'NotRequired' ? <Tag>Không phải làm ngày này</Tag> : null}
      {reasons.map((text) => (
        <Typography.Text key={text} type="secondary">
          {text}
        </Typography.Text>
      ))}
    </Space>
  )
}

/** Nhật ký điểm danh trong ngày, mới nhất trước. */
function LogCard({ log, total, hospital }: { log: AttendanceDashboardLogEntry[]; total: number; hospital: boolean }) {
  const columns: TableColumnsType<AttendanceDashboardLogEntry> = [
    { title: 'Giờ', width: 70, render: (_, l) => formatPunchTime(l.time) },
    { title: 'Nhân viên', dataIndex: 'fullName', width: 220 },
    ...(hospital
      ? ([{ title: 'Khoa/phòng chính', width: 200, render: (_, l) => l.homeDepartmentName ?? '—' }] satisfies TableColumnsType<AttendanceDashboardLogEntry>)
      : []),
    { title: 'Vào/Ra', width: 80, render: (_, l) => <Tag color={l.isIn ? 'green' : 'blue'}>{l.isIn ? 'Vào' : 'Ra'}</Tag> },
    {
      title: 'Nơi điểm danh',
      width: 260,
      render: (_, l) =>
        l.method === 'Qr' && l.punchDepartmentName ? `${ATTENDANCE_PUNCH_METHOD_LABELS.Qr} tại ${l.punchDepartmentName}` : ATTENDANCE_PUNCH_METHOD_LABELS[l.method],
    },
    {
      title: 'Trễ, sớm',
      width: 140,
      render: (_, l) => (
        <>
          {l.lateMinutes > 0 ? <Tag color="red">Trễ {l.lateMinutes} phút</Tag> : null}
          {l.earlyMinutes > 0 ? <Tag color="orange">Sớm {l.earlyMinutes} phút</Tag> : null}
        </>
      ),
    },
  ]
  return (
    <Card
      size="small"
      title="Nhật ký điểm danh"
      extra={
        <Typography.Text type="secondary">
          {total > log.length ? `${formatNumber(log.length)} lượt mới nhất trên ${formatNumber(total)} lượt` : `${formatNumber(total)} lượt`}
        </Typography.Text>
      }
    >
      <Table
        rowKey={(l) => `${l.userId}-${l.occurredAtUtc}`}
        size="small"
        columns={columns}
        dataSource={log}
        pagination={{ pageSize: 20, hideOnSinglePage: true, showSizeChanger: false }}
        scroll={{ x: hospital ? 1000 : 800 }}
        locale={{ emptyText: 'Chưa có lượt điểm danh nào.' }}
      />
    </Card>
  )
}
