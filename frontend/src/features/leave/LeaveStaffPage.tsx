import { FileExcelOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Input, Select, Table, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { LEAVE_TRACK_LABELS, formatDays, leaveApi, useStaffLeave, type StaffLeaveRow } from '../../api/leave'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { leaveYears } from './leaveDays'
import { EmployeeProfileModal, LeaveEntitlementModal } from './LeaveModals'

const PAGE_SIZE = 50

/** Số người tối đa của một lần xuất đơn (như máy chủ). */
const MAX_EXPORT_PEOPLE = 100

type Dialog = { kind: 'profile' | 'entitlement'; row: StaffLeaveRow } | null

/**
 * Phép năm (Phòng TCCB, quyết định 78): nhân viên có quyền làm đơn nghỉ phép, hồ sơ (mã nhân viên, vị trí, chức vụ, ngày vào làm, đối
 * tượng duyệt), số phép năm (tạm tính hoặc đã chốt), đã nghỉ, đang chờ, còn lại; sửa hồ sơ, chốt số phép; chọn người để xuất Đơn xin nghỉ
 * phép năm theo mẫu (mỗi người một trang tính). Giám đốc xem và xuất.
 */
export function LeaveStaffPage() {
  const [params, setParams] = useSearchParams()
  const { hasPermission } = useAuth()
  const { message } = App.useApp()
  const manages = hasPermission(Permissions.LeaveManage)
  const years = leaveYears(dayjs())
  const year = years.includes(Number(params.get('nam'))) ? Number(params.get('nam')) : years[1]
  const search = params.get('q') ?? ''
  const departmentId = params.get('khoa') ?? undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const staff = useStaffLeave({ year, departmentId, search: search || undefined, page, pageSize: PAGE_SIZE })
  const departments = useDepartments(true)
  const [selected, setSelected] = useState<string[]>([])
  const [dialog, setDialog] = useState<Dialog>(null)
  const exportForms = useMutation({
    mutationFn: () => leaveApi.exportForms(year, selected),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (error) => void message.error(errorMessage(error)),
  })

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  // Vừa màn hình 1366 px: mã nhân viên, khoa/phòng dưới họ tên; ngày vào làm dưới vị trí; chữ dài xuống dòng.
  const columns: TableColumnsType<StaffLeaveRow> = [
    {
      title: 'Nhân viên',
      width: 210,
      render: (_, row) => (
        <>
          <div>{row.profile.fullName}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {[row.profile.employeeCode ?? row.profile.userName, row.profile.departmentName].filter(Boolean).join(' · ')}
          </Typography.Text>
        </>
      ),
    },
    {
      title: 'Vị trí, chức vụ',
      width: 190,
      render: (_, row) => (
        <>
          <div>{[row.profile.position ?? row.profile.title, row.profile.jobTitle].filter(Boolean).join(', ') || '—'}</div>
          {row.profile.hireDate ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Vào làm {formatDate(row.profile.hireDate)}
            </Typography.Text>
          ) : null}
        </>
      ),
    },
    {
      title: 'Đối tượng',
      width: 150,
      render: (_, row) => (row.profile.hasProfile ? LEAVE_TRACK_LABELS[row.profile.leaveTrack] : <Typography.Text type="secondary">Chưa có hồ sơ</Typography.Text>),
    },
    {
      title: 'Số phép',
      width: 80,
      align: 'right',
      render: (_, row) => (
        <>
          <div>{formatDays(row.balance.entitlement)}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.balance.overridden ? 'đã chốt' : 'tạm tính'}
          </Typography.Text>
        </>
      ),
    },
    { title: 'Đã nghỉ', width: 72, align: 'right', render: (_, row) => formatDays(row.balance.usedDays) },
    { title: 'Đang chờ', width: 80, align: 'right', render: (_, row) => formatDays(row.balance.pendingDays) },
    {
      title: 'Còn lại',
      width: 72,
      align: 'right',
      render: (_, row) => <Typography.Text type={row.balance.remainingDays < 0 ? 'danger' : undefined}>{formatDays(row.balance.remainingDays)}</Typography.Text>,
    },
    ...(manages
      ? [
          {
            title: '',
            key: 'actions',
            width: 96,
            render: (_: unknown, row: StaffLeaveRow) => (
              <Flex vertical gap={4} align="start">
                <Button size="small" onClick={() => setDialog({ kind: 'profile', row })} aria-label={`Hồ sơ ${row.profile.fullName}`}>
                  Hồ sơ
                </Button>
                <Button size="small" onClick={() => setDialog({ kind: 'entitlement', row })} aria-label={`Số phép ${row.profile.fullName}`}>
                  Số phép
                </Button>
              </Flex>
            ),
          },
        ]
      : []),
  ]

  return (
    <>
      <PageHeader
        title="Phép năm"
        extra={
          <Button
            icon={<FileExcelOutlined />}
            disabled={selected.length === 0 || selected.length > MAX_EXPORT_PEOPLE}
            loading={exportForms.isPending}
            onClick={() => exportForms.mutate()}
          >
            {selected.length > 0 ? `Xuất đơn (Excel) – ${selected.length} người` : 'Xuất đơn (Excel)'}
          </Button>
        }
      />
      <Typography.Paragraph type="secondary">
        Số phép tạm tính theo hồ sơ: số ngày phép cơ bản cộng 1 ngày cho mỗi đủ 5 năm làm việc, năm vào làm tính theo số tháng làm việc. Phòng
        TCCB chốt số khác khi cần. Chọn nhân viên rồi bấm Xuất đơn để in Đơn xin nghỉ phép năm theo mẫu (mỗi người một trang tính).
      </Typography.Paragraph>
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }} align="center">
          <Select
            aria-label="Năm"
            value={year}
            style={{ width: 130 }}
            options={years.map((y) => ({ value: y, label: `Năm ${y}` }))}
            onChange={(value: number) => setParam({ nam: value === years[1] ? undefined : String(value) })}
          />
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
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder="Họ tên, tài khoản, mã nhân viên"
            style={{ width: 280, maxWidth: '100%' }}
            onSearch={(value) => setParam({ q: value.trim() || undefined })}
            aria-label="Tìm nhân viên"
          />
        </Flex>
        {staff.isError ? <Alert type="error" showIcon title={errorMessage(staff.error)} style={{ marginBottom: 16 }} /> : null}
        {staff.data && staff.data.totalCount === 0 && !search && !departmentId ? (
          <Alert
            type="info"
            showIcon
            style={{ marginBottom: 16 }}
            title='Chưa có tài khoản nào có quyền "Làm đơn nghỉ phép năm của mình": nhờ quản trị thêm quyền này cho các vai trò của nhân viên (Quản trị → Vai trò và quyền).'
          />
        ) : null}
        <Table
          rowKey={(row) => row.profile.userId}
          columns={columns}
          dataSource={staff.data?.items}
          loading={staff.isFetching}
          scroll={{ x: 900 }}
          rowSelection={{
            selectedRowKeys: selected,
            preserveSelectedRowKeys: true,
            onChange: (keys) => setSelected(keys.map(String)),
          }}
          pagination={{
            current: page,
            pageSize: PAGE_SIZE,
            total: staff.data?.totalCount ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total} nhân viên`,
            onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
          }}
          locale={{ emptyText: 'Không có nhân viên nào.' }}
        />
        {selected.length > MAX_EXPORT_PEOPLE ? (
          <Alert type="warning" showIcon style={{ marginTop: 12 }} title={`Mỗi lần xuất tối đa ${MAX_EXPORT_PEOPLE} người: bỏ chọn bớt.`} />
        ) : null}
      </Card>
      {dialog?.kind === 'profile' ? <EmployeeProfileModal row={dialog.row} year={year} onClose={() => setDialog(null)} /> : null}
      {dialog?.kind === 'entitlement' ? <LeaveEntitlementModal row={dialog.row} year={year} onClose={() => setDialog(null)} /> : null}
    </>
  )
}
