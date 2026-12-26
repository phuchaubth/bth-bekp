import { Alert, Card, Flex, Input, Segmented, Select, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { Link, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import {
  LEAVE_STATUS_LABELS,
  LEAVE_STEP_LABELS,
  LEAVE_TRACK_LABELS,
  formatDays,
  leaveRequestPath,
  useLeaveCounts,
  useLeaveRequests,
  type LeaveRequestListItem,
  type LeaveStatus,
  type LeaveView,
} from '../../api/leave'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateRange } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { leaveYears } from './leaveDays'
import { LeaveStatusTag } from './LeaveParts'

const PAGE_SIZE = 20
const STATUSES = Object.keys(LEAVE_STATUS_LABELS) as LeaveStatus[]

/**
 * Duyệt nghỉ phép (quyết định 78): đơn chờ người xem quyết định ở đúng cấp (Ban phụ trách khoa/phòng với khoa mình, Phòng Điều dưỡng
 * với điều dưỡng trưởng, Phòng TCCB, Giám đốc) và mọi đơn trong phạm vi được xem.
 */
export function LeaveApprovalsPage() {
  const [params, setParams] = useSearchParams()
  const { hasPermission } = useAuth()
  const seesAll = hasPermission(Permissions.LeaveManage) || hasPermission(Permissions.LeaveDirector)
  const years = leaveYears(dayjs())
  const view: LeaveView = params.get('xem') === 'All' ? 'All' : 'AwaitingMe'
  const yearParam = Number(params.get('nam'))
  const year = years.includes(yearParam) ? yearParam : undefined
  const search = params.get('q') ?? ''
  const departmentId = params.get('khoa') ?? undefined
  const rawStatus = params.get('trangthai') as LeaveStatus | null
  const status = rawStatus && STATUSES.includes(rawStatus) ? rawStatus : undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const requests = useLeaveRequests({ view, year, departmentId, status: view === 'All' ? status : undefined, search: search || undefined, page, pageSize: PAGE_SIZE })
  const counts = useLeaveCounts()
  const departments = useDepartments(true)
  const awaiting = counts.data?.awaitingMe ?? 0

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  // Vừa màn hình 1366 px: ngày làm đơn dưới số đơn, khoa/phòng và đối tượng dưới họ tên; lý do dài xuống dòng.
  const columns: TableColumnsType<LeaveRequestListItem> = [
    {
      title: 'Số đơn',
      width: 170,
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <Link to={leaveRequestPath(row.id)}>{row.number}</Link>
          {row.canDecide ? (
            <Tag color="gold">Cần bạn quyết định</Tag>
          ) : (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Làm đơn {formatDate(row.requestedOn)}
            </Typography.Text>
          )}
        </Space>
      ),
    },
    {
      title: 'Người làm đơn',
      width: 230,
      render: (_, row) => (
        <>
          <div>{row.fullName}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.departmentName ?? '—'} · {LEAVE_TRACK_LABELS[row.track]}
          </Typography.Text>
        </>
      ),
    },
    {
      title: 'Ngày nghỉ',
      width: 150,
      render: (_, row) => (
        <>
          <div>{formatDateRange(row.fromDate, row.toDate)}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {formatDays(row.days)} ngày
          </Typography.Text>
        </>
      ),
    },
    { title: 'Lý do', dataIndex: 'reason', width: 220 },
    {
      title: 'Trạng thái',
      width: 200,
      render: (_, row) => (
        <Space size={4} wrap>
          <LeaveStatusTag status={row.status} />
          {row.needsDirector && row.currentStep !== 'Director' && row.status !== 'Approved' && row.status !== 'Rejected' ? <Tag>Trình Giám đốc</Tag> : null}
          {row.currentStep && !row.canDecide ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Chờ {LEAVE_STEP_LABELS[row.currentStep]}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
  ]

  return (
    <>
      <PageHeader title="Duyệt nghỉ phép" />
      <Typography.Paragraph type="secondary">
        Mỗi cấp quyết định đơn đang chờ đúng cấp của mình; không đồng ý phải ghi lý do. Người làm đơn không tự duyệt đơn của mình.
      </Typography.Paragraph>
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }} align="center">
          <Segmented
            value={view}
            options={[
              { value: 'AwaitingMe', label: awaiting > 0 ? `Chờ tôi quyết định (${awaiting})` : 'Chờ tôi quyết định' },
              { value: 'All', label: 'Tất cả đơn' },
            ]}
            onChange={(value) => setParam({ xem: value === 'All' ? 'All' : undefined, trangthai: undefined })}
          />
          <Select
            allowClear
            aria-label="Năm"
            placeholder="Mọi năm"
            style={{ width: 130 }}
            value={year}
            options={years.map((y) => ({ value: y, label: `Năm ${y}` }))}
            onChange={(value: number | undefined) => setParam({ nam: value ? String(value) : undefined })}
          />
          {view === 'All' ? (
            <Select
              allowClear
              aria-label="Trạng thái"
              placeholder="Mọi trạng thái"
              style={{ width: 210 }}
              value={status}
              options={STATUSES.map((s) => ({ value: s, label: LEAVE_STATUS_LABELS[s] }))}
              onChange={(value: LeaveStatus | undefined) => setParam({ trangthai: value })}
            />
          ) : null}
          {seesAll ? (
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              aria-label="Khoa/phòng"
              placeholder="Mọi khoa/phòng"
              style={{ minWidth: 200 }}
              value={departmentId}
              options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))}
              onChange={(value: string | undefined) => setParam({ khoa: value })}
            />
          ) : null}
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder="Số đơn, họ tên, lý do"
            style={{ width: 260, maxWidth: '100%' }}
            onSearch={(value) => setParam({ q: value.trim() || undefined })}
            aria-label="Tìm đơn"
          />
        </Flex>
        {requests.isError ? <Alert type="error" showIcon title={errorMessage(requests.error)} style={{ marginBottom: 16 }} /> : null}
        <Table
          rowKey="id"
          columns={columns}
          dataSource={requests.data?.items}
          loading={requests.isFetching}
          scroll={{ x: 900 }}
          pagination={{
            current: page,
            pageSize: PAGE_SIZE,
            total: requests.data?.totalCount ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total} đơn`,
            onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
          }}
          locale={{ emptyText: view === 'AwaitingMe' ? 'Không có đơn chờ bạn quyết định.' : 'Không có đơn nào.' }}
        />
      </Card>
    </>
  )
}
