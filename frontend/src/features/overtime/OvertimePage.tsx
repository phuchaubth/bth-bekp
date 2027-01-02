import { PlusOutlined } from '@ant-design/icons'
import { useMutation, type UseQueryResult } from '@tanstack/react-query'
import { Alert, App, Badge, Button, Empty, Flex, Select, Space, Spin, Tabs, Typography } from 'antd'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { formatPeriodMonth } from '../../api/attendance'
import { accountDepartments } from '../../api/auth'
import {
  OVERTIME_STATUS_LABELS,
  describeOvertimeLimits,
  overtimeApi,
  useOvertimeList,
  useOvertimeOptions,
  useOvertimePending,
  type OvertimeDepartment,
  type OvertimeOptions,
  type OvertimeRequest,
  type OvertimeStatus,
} from '../../api/overtime'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { monthParam, parseMonth, type PeriodMonth } from '../attendance/attendanceHelpers'
import { MonthPicker, SheetStatusTag } from '../attendance/AttendanceParts'
import { HOSPITAL_WIDE, earliestOvertimeDate, pickDepartment, useOvertimeSaved, type OvertimeTab } from './overtimeHelpers'
import { OvertimeLimitsTab } from './OvertimeLimitsTab'
import { CreateOvertimeModal, OvertimeDecisionModal } from './OvertimeModals'
import { OvertimeRequestTable } from './OvertimeParts'
import { OvertimeSummaryTab } from './OvertimeSummaryTab'

const STATUSES = Object.keys(OVERTIME_STATUS_LABELS) as OvertimeStatus[]

type Deciding = { requests: OvertimeRequest[]; approve: boolean; onDone?: () => void }

/**
 * Làm thêm giờ (quyết định 81d), theo địa chỉ: <c>thang</c> (kỳ chấm công YYYY-MM), <c>tab</c> (de-nghi, cho-duyet, tong-hop,
 * muc-canh-bao), <c>khoa</c> (khoa/phòng đang xem; bảng tổng hợp thêm <c>toan-vien</c>). Khoa/phòng lập đề nghị, Trưởng khoa/phòng duyệt
 * (làm thêm giờ của Trưởng khoa do Ban Giám đốc duyệt), Phòng TCCB và Ban Giám đốc xem, in bảng tổng hợp; Phòng TCCB đặt mức cảnh báo.
 */
export function OvertimePage() {
  const [params, setParams] = useSearchParams()
  const { user } = useAuth()
  const { message } = App.useApp()
  const options = useOvertimeOptions()
  const data = options.data
  const approves = data ? data.canApprove || data.canApproveDirector : false
  const pending = useOvertimePending(approves)
  const saved = useOvertimeSaved()
  const [creating, setCreating] = useState<OvertimeDepartment | null>(null)
  const [deciding, setDeciding] = useState<Deciding | null>(null)
  const cancel = useMutation({
    mutationFn: (id: string) => overtimeApi.cancel(id),
    onSuccess: () => {
      saved()
      void message.success('Đã hủy đề nghị làm thêm giờ.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })

  const update = (changes: Record<string, string | null>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value === null) {
        next.delete(key)
      } else {
        next.set(key, value)
      }
    }
    setParams(next, { replace: true })
  }
  const month: PeriodMonth | null = parseMonth(params.get('thang')) ?? (data ? { year: data.currentYear, month: data.currentMonth } : null)
  const header = (
    <PageHeader title="Làm thêm giờ" extra={month ? <MonthPicker value={month} onChange={(value) => update({ thang: monthParam(value) })} /> : null} />
  )
  if (!data || !month) {
    return (
      <>
        {header}
        {options.isError ? <Alert type="error" showIcon title={errorMessage(options.error)} /> : <Spin />}
      </>
    )
  }

  const requested = params.get('tab')
  const tab: OvertimeTab =
    requested === 'cho-duyet' && approves
      ? 'cho-duyet'
      : requested === 'tong-hop'
        ? 'tong-hop'
        : requested === 'muc-canh-bao' && data.canManage
          ? 'muc-canh-bao'
          : 'de-nghi'
  const khoa = params.get('khoa')
  const department = pickDepartment(
    data.departments,
    khoa,
    accountDepartments(user).map((d) => d.id),
  )
  // Bảng tổng hợp: Phòng TCCB, Ban Giám đốc mặc định xem toàn viện.
  const summaryDepartment = data.seesAll && (khoa === null || khoa === HOSPITAL_WIDE) ? null : (department?.id ?? null)
  const decide = (requests: OvertimeRequest[], approve: boolean, onDone?: () => void) => setDeciding({ requests, approve, onDone })

  return (
    <>
      {header}
      <Typography.Paragraph type="secondary">
        Mức cảnh báo: {describeOvertimeLimits(data.limits)}. Vượt mức vẫn duyệt được, người duyệt ghi lý do.
      </Typography.Paragraph>
      <Tabs
        activeKey={tab}
        destroyOnHidden
        onChange={(key) => update({ tab: key === 'de-nghi' ? null : key })}
        items={[
          {
            key: 'de-nghi',
            label: 'Đề nghị của khoa/phòng',
            children: (
              <RequestsTab
                options={data}
                department={department}
                month={month}
                onDepartment={(id) => update({ khoa: id })}
                onCreate={setCreating}
                onDecide={decide}
                onCancel={(request) => cancel.mutate(request.id)}
              />
            ),
          },
          ...(approves
            ? [
                {
                  key: 'cho-duyet',
                  label: (
                    <Badge count={pending.data?.length ?? 0} size="small" offset={[8, -2]}>
                      Chờ tôi duyệt
                    </Badge>
                  ),
                  children: <PendingTab query={pending} onDecide={decide} />,
                },
              ]
            : []),
          {
            key: 'tong-hop',
            label: 'Bảng tổng hợp',
            children:
              data.seesAll || summaryDepartment ? (
                <OvertimeSummaryTab options={data} month={month} departmentId={summaryDepartment} onDepartment={(id) => update({ khoa: id })} />
              ) : (
                <Empty description="Tài khoản chưa có khoa/phòng." />
              ),
          },
          ...(data.canManage
            ? [{ key: 'muc-canh-bao', label: 'Mức cảnh báo', children: <OvertimeLimitsTab limits={data.limits} /> }]
            : []),
        ]}
      />
      {creating ? (
        <CreateOvertimeModal
          department={creating}
          earliest={earliestOvertimeDate(data.currentYear, data.currentMonth, data.periodStartDay)}
          onClose={() => setCreating(null)}
        />
      ) : null}
      {deciding ? (
        <OvertimeDecisionModal
          requests={deciding.requests}
          approve={deciding.approve}
          onDone={deciding.onDone}
          onClose={() => setDeciding(null)}
        />
      ) : null}
    </>
  )
}

/** Đề nghị của khoa/phòng trong kỳ (mọi trạng thái): lập, duyệt, hủy; khóa theo bảng chấm công của kỳ. */
function RequestsTab({
  options,
  department,
  month,
  onDepartment,
  onCreate,
  onDecide,
  onCancel,
}: {
  options: OvertimeOptions
  department: OvertimeDepartment | null
  month: PeriodMonth
  onDepartment: (id: string) => void
  onCreate: (department: OvertimeDepartment) => void
  onDecide: (requests: OvertimeRequest[], approve: boolean) => void
  onCancel: (request: OvertimeRequest) => void
}) {
  const list = useOvertimeList(department?.id ?? null, month.year, month.month)
  const [status, setStatus] = useState<OvertimeStatus | undefined>()
  if (!department) {
    return <Empty description="Tài khoản chưa có khoa/phòng: nhờ quản trị hệ thống cập nhật khoa/phòng của tài khoản." />
  }
  const data = list.data
  const requests = (data?.requests ?? []).filter((r) => !status || r.status === status)
  return (
    <>
      <Flex gap={8} wrap align="center" style={{ marginBottom: 12 }}>
        {options.departments.length > 1 ? (
          <Select
            aria-label="Khoa/phòng"
            showSearch
            optionFilterProp="label"
            value={department.id}
            onChange={onDepartment}
            style={{ minWidth: 260 }}
            options={options.departments.map((d) => ({ value: d.id, label: d.name }))}
          />
        ) : (
          <strong>{department.name}</strong>
        )}
        <Select
          aria-label="Trạng thái đề nghị"
          allowClear
          placeholder="Mọi trạng thái"
          value={status}
          onChange={setStatus}
          style={{ width: 170 }}
          options={STATUSES.map((s) => ({ value: s, label: OVERTIME_STATUS_LABELS[s] }))}
        />
        {department.canCreate ? (
          <Button type="primary" icon={<PlusOutlined />} onClick={() => onCreate(department)}>
            Lập đề nghị
          </Button>
        ) : null}
      </Flex>
      {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 12 }} /> : null}
      {data ? (
        <Typography.Paragraph type="secondary">
          <Space wrap size={[4, 4]}>
            <span>
              Kỳ chấm công tháng {formatPeriodMonth(data.year, data.month)}: từ {formatDate(data.from)} đến {formatDate(data.to)}. Bảng chấm
              công của khoa:
            </span>
            <SheetStatusTag status={data.sheetStatus} />
          </Space>
        </Typography.Paragraph>
      ) : null}
      {data && department.canCreate && !data.canCreate ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 12 }}
          title="Bảng chấm công của kỳ này đã gửi Phòng TCCB: không lập, hủy đề nghị của kỳ này được nữa (Phòng TCCB trả lại bảng thì làm tiếp được). Đề nghị chờ duyệt vẫn duyệt được đến khi Phòng TCCB duyệt bảng."
        />
      ) : null}
      <OvertimeRequestTable
        requests={requests}
        loading={list.isFetching}
        emptyText={status ? 'Không có đề nghị ở trạng thái này trong kỳ.' : 'Chưa có đề nghị làm thêm giờ trong kỳ.'}
        onDecide={onDecide}
        onCancel={onCancel}
      />
    </>
  )
}

/** Đề nghị chờ tôi duyệt (mọi kỳ): chọn nhiều để duyệt, không duyệt cùng lúc. */
function PendingTab({
  query,
  onDecide,
}: {
  query: UseQueryResult<OvertimeRequest[]>
  onDecide: (requests: OvertimeRequest[], approve: boolean, onDone?: () => void) => void
}) {
  const [selected, setSelected] = useState<string[]>([])
  const requests = query.data ?? []
  const chosen = requests.filter((r) => selected.includes(r.id))
  return (
    <>
      <Typography.Paragraph type="secondary">
        Trưởng khoa/phòng duyệt đề nghị của nhân viên khoa/phòng mình; Ban Giám đốc duyệt làm thêm giờ của Trưởng khoa/phòng (và của
        khoa/phòng chưa có Trưởng khoa trên phần mềm). Không ai duyệt đề nghị của chính mình. Đánh dấu nhiều đề nghị để duyệt cùng lúc.
      </Typography.Paragraph>
      <Space wrap style={{ marginBottom: 12 }}>
        <Button type="primary" disabled={chosen.length === 0} onClick={() => onDecide(chosen, true, () => setSelected([]))}>
          Duyệt đề nghị đã chọn ({chosen.length})
        </Button>
        <Button danger disabled={chosen.length === 0} onClick={() => onDecide(chosen, false, () => setSelected([]))}>
          Không duyệt đề nghị đã chọn ({chosen.length})
        </Button>
      </Space>
      {query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} style={{ marginBottom: 12 }} /> : null}
      <OvertimeRequestTable
        requests={requests}
        loading={query.isFetching}
        showDepartment
        emptyText="Không có đề nghị chờ bạn duyệt."
        selectedIds={selected}
        onSelect={setSelected}
        onDecide={(list, approve) => onDecide(list, approve, () => setSelected((ids) => ids.filter((id) => !list.some((r) => r.id === id))))}
      />
    </>
  )
}
