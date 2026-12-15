import { DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  Checkbox,
  DatePicker,
  Form,
  Input,
  InputNumber,
  Modal,
  Popconfirm,
  Select,
  Space,
  Switch,
  Table,
  Tabs,
  Tag,
  Typography,
  type TableColumnsType,
} from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  ATTENDANCE_BONUS_EXCLUDED_CATEGORIES,
  ATTENDANCE_CATEGORY_LABELS,
  ATTENDANCE_DAY_KIND_LABELS,
  attendanceApi,
  useAttendanceHolidays,
  useAttendanceSettings,
  useAttendanceSymbols,
  type AttendanceCategory,
  type AttendanceDayKind,
  type AttendanceHoliday,
  type AttendanceSymbol,
  type AttendanceSymbolInput,
} from '../../api/attendance'
import { formatBonusRate } from '../../api/bonus'
import { ApiError } from '../../api/http'
import { PageHeader } from '../../components/PageHeader'
import { formatDate } from '../../utils/format'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { useAttendanceSaved } from './attendanceHelpers'

/**
 * Danh mục chấm công của Phòng TCCB (quyết định 81a): ký hiệu (cột tổng được tính vào, độc hại, biến thể theo ngày), ngày lễ (ô mặc định
 * L, ký hiệu trực đổi sang biến thể ngày lễ), kỳ chấm công (ngày bắt đầu kỳ).
 */
export function AttendanceCatalogPage() {
  return (
    <>
      <PageHeader title="Danh mục chấm công" />
      <Card size="small">
        <Tabs
          items={[
            { key: 'symbols', label: 'Ký hiệu', children: <SymbolsTab /> },
            { key: 'holidays', label: 'Ngày lễ', children: <HolidaysTab /> },
            { key: 'settings', label: 'Kỳ chấm công', children: <SettingsTab /> },
          ]}
        />
      </Card>
    </>
  )
}

function SymbolsTab() {
  const symbols = useAttendanceSymbols()
  const [editing, setEditing] = useState<AttendanceSymbol | 'new' | null>(null)
  const columns: TableColumnsType<AttendanceSymbol> = [
    { title: 'Ký hiệu', dataIndex: 'code', width: 90, render: (code: string) => <strong>{code}</strong> },
    { title: 'Nội dung', dataIndex: 'name', width: 260 },
    { title: 'Tính vào cột tổng', width: 240, render: (_, s) => ATTENDANCE_CATEGORY_LABELS[s.category] },
    { title: 'Độc hại', width: 80, align: 'center', render: (_, s) => (s.hazard ? 'Có' : '') },
    {
      title: 'Biến thể theo ngày',
      width: 170,
      render: (_, s) => (s.family ? `Nhóm ${s.family}: ${ATTENDANCE_DAY_KIND_LABELS[s.dayKind].toLocaleLowerCase('vi')}` : ''),
    },
    {
      title: 'Mức hưởng TNTT khi nghỉ cả kỳ',
      width: 150,
      align: 'right',
      render: (_, s) => (s.fullPeriodBonusRate === null ? '' : formatBonusRate(s.fullPeriodBonusRate)),
    },
    { title: 'Thứ tự', dataIndex: 'sortOrder', width: 80, align: 'right' },
    { title: 'Trạng thái', width: 120, render: (_, s) => (s.isActive ? <Tag color="green">Đang dùng</Tag> : <Tag>Ngưng dùng</Tag>) },
    {
      title: '',
      width: 80,
      render: (_, s) => (
        <Button size="small" icon={<EditOutlined />} aria-label={`Sửa ký hiệu ${s.code}`} onClick={() => setEditing(s)}>
          Sửa
        </Button>
      ),
    },
  ]
  return (
    <>
      <Space style={{ marginBottom: 12 }} wrap>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>
          Thêm ký hiệu
        </Button>
        <Typography.Text type="secondary">
          Cột tổng quyết định công thức đếm trong file Excel. Ký hiệu ngưng dùng không ghi được vào ô mới, ô cũ vẫn giữ.
        </Typography.Text>
      </Space>
      {symbols.isError ? <Alert type="error" showIcon title={errorMessage(symbols.error)} style={{ marginBottom: 12 }} /> : null}
      <Table rowKey="id" size="small" columns={columns} dataSource={symbols.data} loading={symbols.isLoading} pagination={false} scroll={{ x: 1200 }} />
      {editing ? <SymbolModal symbol={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
    </>
  )
}

interface SymbolValues {
  code?: string
  name: string
  category: AttendanceCategory
  hazard: boolean
  family?: string
  dayKind: AttendanceDayKind
  sortOrder: number
  isActive: boolean
  /** Phần trăm (0 đến 100); trống là không áp dụng. */
  fullPeriodBonusRate?: number | null
}

function SymbolModal({ symbol, onClose }: { symbol: AttendanceSymbol | null; onClose: () => void }) {
  const [form] = Form.useForm<SymbolValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const category = Form.useWatch('category', form)
  const bonusExcluded = category !== undefined && ATTENDANCE_BONUS_EXCLUDED_CATEGORIES.includes(category)
  const save = useMutation({
    mutationFn: (values: SymbolValues) => {
      const percent = ATTENDANCE_BONUS_EXCLUDED_CATEGORIES.includes(values.category) ? values.fullPeriodBonusRate : null
      const input: AttendanceSymbolInput = {
        code: symbol ? null : (values.code ?? null),
        name: values.name,
        category: values.category,
        hazard: values.hazard,
        family: values.family?.trim() ? values.family.trim() : null,
        dayKind: values.family?.trim() ? values.dayKind : 'Any',
        sortOrder: values.sortOrder,
        isActive: values.isActive,
        fullPeriodBonusRate: percent === null || percent === undefined ? null : Math.round(percent) / 100,
      }
      return symbol ? attendanceApi.updateSymbol(symbol.id, input) : attendanceApi.createSymbol(input)
    },
    onSuccess: () => {
      saved()
      void message.success(symbol ? 'Đã lưu ký hiệu.' : 'Đã thêm ký hiệu.')
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError && applyServerFieldErrors(form, e) ? null : errorMessage(e)),
  })
  return (
    <Modal
      open
      title={symbol ? `Sửa ký hiệu ${symbol.code}` : 'Thêm ký hiệu'}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => save.mutate(values)}
        initialValues={
          symbol
            ? {
                ...symbol,
                family: symbol.family ?? undefined,
                fullPeriodBonusRate: symbol.fullPeriodBonusRate === null ? null : Math.round(symbol.fullPeriodBonusRate * 100),
              }
            : { category: 'TimeWork', hazard: false, dayKind: 'Any', sortOrder: 1000, isActive: true }
        }
      >
        {symbol ? null : (
          <Form.Item
            name="code"
            label="Ký hiệu"
            extra="Chữ (có thể có dấu), chữ số, tối đa 10 ký tự; không đổi được sau khi thêm."
            rules={[{ required: true, whitespace: true, message: 'Nhập ký hiệu.' }]}
          >
            <Input maxLength={10} />
          </Form.Item>
        )}
        <Form.Item name="name" label="Nội dung" rules={[{ required: true, whitespace: true, message: 'Nhập nội dung ký hiệu.' }]}>
          <Input maxLength={200} />
        </Form.Item>
        <Form.Item name="category" label="Tính vào cột tổng" rules={[{ required: true }]}>
          <Select
            options={(Object.keys(ATTENDANCE_CATEGORY_LABELS) as AttendanceCategory[]).map((c) => ({ value: c, label: ATTENDANCE_CATEGORY_LABELS[c] }))}
          />
        </Form.Item>
        {bonusExcluded ? (
          <Form.Item
            name="fullPeriodBonusRate"
            label="Mức hưởng thu nhập tăng thêm khi nghỉ cả kỳ (%)"
            extra="Người nghỉ ký hiệu này trọn kỳ chấm công hưởng mức này và không trừ ngày (ví dụ thai sản: 50). Để trống: trừ ngày như thường."
          >
            <InputNumber min={0} max={100} precision={0} style={{ width: 140 }} />
          </Form.Item>
        ) : null}
        <Form.Item name="hazard" valuePropName="checked">
          <Checkbox>Làm việc có độc hại (tính thêm cột phụ cấp độc hại)</Checkbox>
        </Form.Item>
        <Space align="start" wrap>
          <Form.Item name="family" label="Nhóm biến thể" extra="Mã gốc (T, N, Đ, HC) nếu ký hiệu đổi theo ngày.">
            <Input maxLength={10} style={{ width: 160 }} />
          </Form.Item>
          <Form.Item name="dayKind" label="Dùng cho ngày">
            <Select
              style={{ width: 160 }}
              options={(Object.keys(ATTENDANCE_DAY_KIND_LABELS) as AttendanceDayKind[]).map((k) => ({ value: k, label: ATTENDANCE_DAY_KIND_LABELS[k] }))}
            />
          </Form.Item>
          <Form.Item name="sortOrder" label="Thứ tự" rules={[{ required: true, message: 'Nhập thứ tự.' }]}>
            <InputNumber min={0} max={100000} style={{ width: 120 }} />
          </Form.Item>
        </Space>
        <Form.Item name="isActive" label="Đang dùng" valuePropName="checked">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  )
}

function HolidaysTab() {
  const [year, setYear] = useState(dayjs().year())
  const holidays = useAttendanceHolidays(year)
  const [adding, setAdding] = useState(false)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const remove = useMutation({
    mutationFn: (id: string) => attendanceApi.deleteHoliday(id),
    onSuccess: () => {
      saved()
      void message.success('Đã xóa ngày lễ.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const columns: TableColumnsType<AttendanceHoliday> = [
    { title: 'Ngày', width: 140, render: (_, h) => formatDate(h.date) },
    { title: 'Tên ngày lễ', dataIndex: 'name' },
    {
      title: '',
      width: 90,
      render: (_, h) => (
        <Popconfirm title={`Xóa ngày lễ ${formatDate(h.date)}?`} okText="Xóa" cancelText="Không" onConfirm={() => remove.mutate(h.id)}>
          <Button size="small" danger icon={<DeleteOutlined />} aria-label={`Xóa ngày lễ ${formatDate(h.date)}`} />
        </Popconfirm>
      ),
    },
  ]
  return (
    <>
      <Space style={{ marginBottom: 12 }} wrap>
        <Select
          aria-label="Năm"
          value={year}
          onChange={setYear}
          options={[year - 1, year, year + 1].map((y) => ({ value: y, label: `Năm ${y}` }))}
        />
        <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)}>
          Thêm ngày lễ
        </Button>
        <Typography.Text type="secondary">
          Ngày lễ: ô mặc định là L, ký hiệu trực tự đổi sang biến thể ngày lễ (T2, N2, Đ2, HC1). Bảng đã tạo cũng tính theo ngày lễ mới.
        </Typography.Text>
      </Space>
      {holidays.isError ? <Alert type="error" showIcon title={errorMessage(holidays.error)} style={{ marginBottom: 12 }} /> : null}
      <Table
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={holidays.data}
        loading={holidays.isLoading}
        pagination={false}
        locale={{ emptyText: 'Chưa khai báo ngày lễ trong năm.' }}
      />
      {adding ? <HolidayModal onClose={() => setAdding(false)} /> : null}
    </>
  )
}

function HolidayModal({ onClose }: { onClose: () => void }) {
  const [form] = Form.useForm<{ date: Dayjs; name: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const add = useMutation({
    mutationFn: (values: { date: Dayjs; name: string }) => attendanceApi.addHoliday(values.date.format('YYYY-MM-DD'), values.name),
    onSuccess: () => {
      saved()
      void message.success('Đã thêm ngày lễ.')
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError && applyServerFieldErrors(form, e) ? null : errorMessage(e)),
  })
  return (
    <Modal
      open
      title="Thêm ngày lễ"
      okText="Thêm"
      cancelText="Đóng"
      confirmLoading={add.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => add.mutate(values)}>
        <Form.Item name="date" label="Ngày" rules={[{ required: true, message: 'Chọn ngày.' }]}>
          <DatePicker format="DD/MM/YYYY" />
        </Form.Item>
        <Form.Item name="name" label="Tên ngày lễ" rules={[{ required: true, whitespace: true, message: 'Nhập tên ngày lễ.' }]}>
          <Input maxLength={200} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

function SettingsTab() {
  const settings = useAttendanceSettings()
  const [value, setValue] = useState<number | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const current = value ?? settings.data?.periodStartDay ?? null
  const save = useMutation({
    mutationFn: (day: number) => attendanceApi.updateSettings({ periodStartDay: day }),
    onSuccess: () => {
      saved()
      setValue(null)
      void message.success('Đã lưu kỳ chấm công.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  return (
    <>
      {settings.isError ? <Alert type="error" showIcon title={errorMessage(settings.error)} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph>
        Kỳ chấm công tháng m: từ ngày bắt đầu kỳ của tháng m-1 đến ngày trước đó của tháng m. Mặc định 21 (từ ngày 21 tháng trước đến ngày 20
        tháng này, như mẫu của Phòng TCCB); 1 là tháng dương lịch. Đổi kỳ chỉ áp dụng cho bảng tạo sau, bảng đã tạo giữ kỳ cũ.
      </Typography.Paragraph>
      <Space wrap>
        <span>Ngày bắt đầu kỳ</span>
        <InputNumber aria-label="Ngày bắt đầu kỳ" min={1} max={28} value={current} onChange={(v) => setValue(v)} />
        <Button
          type="primary"
          disabled={current === null || current === settings.data?.periodStartDay}
          loading={save.isPending}
          onClick={() => current !== null && save.mutate(current)}
        >
          Lưu
        </Button>
      </Space>
    </>
  )
}
