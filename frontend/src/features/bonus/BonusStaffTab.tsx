import { EditOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Checkbox, DatePicker, Flex, Form, Input, InputNumber, Modal, Select, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { BONUS_FINANCE_CODE_MAX_LENGTH, bonusApi, formatBonusRate, useBonusGroups, useBonusStaff, type BonusGroup, type BonusStaff } from '../../api/bonus'
import { ApiError } from '../../api/http'
import { formatDate } from '../../utils/format'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { BonusFinanceImportModal } from './BonusFinanceImportModal'
import { percentToRate, rateToPercent, textOrNull, useBonusSaved } from './bonusHelpers'

const NO_DEPARTMENT = 'chua-co-khoa'

/**
 * Phần thu nhập tăng thêm của hồ sơ nhân viên: Mã TCKT (sửa từng người hoặc nhập từ Excel), mức hưởng mặc định, ngày nghỉ việc, nhóm
 * riêng (để trống là theo nhóm của khoa/phòng chính). Ngày vào làm sửa ở hồ sơ phép năm.
 */
export function BonusStaffTab({ canManage }: { canManage: boolean }) {
  const staff = useBonusStaff()
  const groups = useBonusGroups()
  const [search, setSearch] = useState('')
  const [department, setDepartment] = useState<string | undefined>()
  const [missing, setMissing] = useState(false)
  const [editing, setEditing] = useState<BonusStaff | null>(null)
  const [importing, setImporting] = useState(false)

  const all = staff.data ?? []
  const departments = [...new Map(all.map((s) => [s.departmentId ?? NO_DEPARTMENT, s.departmentName ?? 'Chưa có khoa/phòng'])).entries()]
    .map(([value, label]) => ({ value, label }))
    .sort((a, b) => a.label.localeCompare(b.label, 'vi'))
  const needle = search.trim().toLocaleLowerCase('vi')
  const rows = all.filter(
    (s) =>
      (!department || (s.departmentId ?? NO_DEPARTMENT) === department) &&
      (!missing || !s.financeCode) &&
      (!needle ||
        s.fullName.toLocaleLowerCase('vi').includes(needle) ||
        (s.employeeCode ?? '').toLocaleLowerCase('vi').includes(needle) ||
        (s.financeCode ?? '').toLocaleLowerCase('vi').includes(needle)),
  )
  const missingCount = all.filter((s) => s.isActive && !s.financeCode).length

  const columns: TableColumnsType<BonusStaff> = [
    {
      title: 'Họ và tên',
      width: 220,
      render: (_, s) => (
        <>
          {s.fullName} {s.isActive ? null : <Tag>Ngưng sử dụng</Tag>}
          {s.title ? (
            <div>
              <Typography.Text type="secondary">{s.title}</Typography.Text>
            </div>
          ) : null}
        </>
      ),
    },
    { title: 'Khoa/phòng chính', width: 200, render: (_, s) => s.departmentName ?? '—' },
    { title: 'Mã nhân viên', width: 120, render: (_, s) => s.employeeCode ?? '—' },
    { title: 'Mã TCKT', width: 120, render: (_, s) => s.financeCode ?? <Typography.Text type="warning">Chưa có</Typography.Text> },
    { title: 'Mức hưởng', width: 110, align: 'right', render: (_, s) => formatBonusRate(s.bonusRate) },
    { title: 'Ngày vào làm', width: 120, render: (_, s) => (s.hireDate ? formatDate(s.hireDate) : '—') },
    { title: 'Ngày nghỉ việc', width: 130, render: (_, s) => (s.terminationDate ? formatDate(s.terminationDate) : '—') },
    {
      title: 'Nhóm riêng',
      width: 170,
      render: (_, s) => s.bonusGroupName ?? <Typography.Text type="secondary">Theo khoa/phòng</Typography.Text>,
    },
    ...(canManage
      ? [
          {
            title: '',
            width: 90,
            fixed: 'right' as const,
            render: (_: unknown, s: BonusStaff) => (
              <Button size="small" icon={<EditOutlined />} aria-label={`Sửa hồ sơ ${s.fullName}`} onClick={() => setEditing(s)}>
                Sửa
              </Button>
            ),
          },
        ]
      : []),
  ]

  return (
    <>
      <Flex gap={8} wrap align="center" style={{ marginBottom: 12 }}>
        <Input.Search
          allowClear
          aria-label="Tìm nhân viên"
          placeholder="Tìm họ tên, mã nhân viên, Mã TCKT"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          style={{ width: 300 }}
        />
        <Select
          aria-label="Lọc khoa/phòng"
          allowClear
          showSearch
          optionFilterProp="label"
          placeholder="Mọi khoa/phòng"
          value={department}
          onChange={setDepartment}
          style={{ minWidth: 240 }}
          options={departments}
        />
        <Checkbox checked={missing} onChange={(e) => setMissing(e.target.checked)}>
          Chỉ người chưa có Mã TCKT ({missingCount})
        </Checkbox>
        {canManage ? (
          <Button icon={<UploadOutlined />} onClick={() => setImporting(true)}>
            Nhập Mã TCKT từ Excel
          </Button>
        ) : null}
      </Flex>
      {staff.isError ? <Alert type="error" showIcon title={errorMessage(staff.error)} style={{ marginBottom: 12 }} /> : null}
      <Table
        rowKey="userId"
        size="small"
        columns={columns}
        dataSource={rows}
        loading={staff.isLoading}
        scroll={{ x: 1200 }}
        pagination={{ pageSize: 50, showSizeChanger: false, hideOnSinglePage: true, showTotal: (total) => `${total} người` }}
      />
      {editing ? <StaffModal staff={editing} groups={groups.data ?? []} onClose={() => setEditing(null)} /> : null}
      {importing ? <BonusFinanceImportModal onClose={() => setImporting(false)} /> : null}
    </>
  )
}

interface StaffValues {
  financeCode?: string
  bonusRate: number
  terminationDate?: Dayjs | null
  bonusGroupId?: string
}

function StaffModal({ staff, groups, onClose }: { staff: BonusStaff; groups: BonusGroup[]; onClose: () => void }) {
  const [form] = Form.useForm<StaffValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useBonusSaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: StaffValues) =>
      bonusApi.updateStaff(staff.userId, {
        financeCode: textOrNull(values.financeCode),
        bonusRate: percentToRate(values.bonusRate),
        terminationDate: values.terminationDate ? values.terminationDate.format('YYYY-MM-DD') : null,
        bonusGroupId: values.bonusGroupId ?? null,
      }),
    onSuccess: () => {
      saved()
      void message.success(`Đã lưu hồ sơ của ${staff.fullName}.`)
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError && applyServerFieldErrors(form, e) ? null : errorMessage(e)),
  })
  // Nhóm đã ngưng dùng chỉ còn trong danh sách khi người này đang chọn nhóm đó.
  const options = groups
    .filter((g) => g.isActive || g.id === staff.bonusGroupId)
    .map((g) => ({ value: g.id, label: g.isActive ? `${g.name} (${g.page.toUpperCase()})` : `${g.name} (ngưng dùng)` }))
  return (
    <Modal
      open
      title={`Thu nhập tăng thêm: ${staff.fullName}`}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph type="secondary">
        {staff.departmentName ?? 'Chưa có khoa/phòng'} · Mã nhân viên: {staff.employeeCode ?? 'chưa có'} · Ngày vào làm:{' '}
        {staff.hireDate ? formatDate(staff.hireDate) : 'chưa có'} (sửa ở hồ sơ phép năm).
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={{
          financeCode: staff.financeCode ?? undefined,
          bonusRate: rateToPercent(staff.bonusRate),
          terminationDate: staff.terminationDate ? dayjs(staff.terminationDate) : null,
          bonusGroupId: staff.bonusGroupId ?? undefined,
        }}
      >
        <Form.Item name="financeCode" label="Mã TCKT" extra="Chữ không dấu, chữ số, dấu - _ . /; mỗi người một mã.">
          <Input maxLength={BONUS_FINANCE_CODE_MAX_LENGTH} style={{ width: 220 }} />
        </Form.Item>
        <Form.Item
          name="bonusRate"
          label="Mức hưởng mặc định (%)"
          extra="Thường là 100; ví dụ bác sĩ hợp đồng hưởng 70 thì ghi 70."
          rules={[{ required: true, message: 'Nhập mức hưởng từ 0 đến 100.' }]}
        >
          <InputNumber min={0} max={100} precision={0} style={{ width: 140 }} />
        </Form.Item>
        <Form.Item
          name="terminationDate"
          label="Ngày nghỉ việc"
          extra="Ngày đầu tiên không còn làm việc. Kỳ có ngày này ghi “Nghỉ việc từ …”; các kỳ sau không còn tên trên bảng."
        >
          <DatePicker format="DD/MM/YYYY" />
        </Form.Item>
        <Form.Item name="bonusGroupId" label="Nhóm riêng" extra="Để trống: theo nhóm của khoa/phòng chính.">
          <Select allowClear showSearch optionFilterProp="label" placeholder="Theo khoa/phòng" options={options} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
