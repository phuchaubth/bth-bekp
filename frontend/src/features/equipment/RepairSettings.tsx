import { DeleteOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  Checkbox,
  DatePicker,
  Flex,
  Form,
  Input,
  InputNumber,
  Popconfirm,
  Select,
  Space,
  Switch,
  Table,
  Typography,
  type TableColumnsType,
} from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { useDepartments } from '../../api/admin'
import {
  equipmentApi,
  equipmentKeys,
  useCriticalDepartments,
  useHolidays,
  type EquipmentSettings,
  type EquipmentSettingsValues,
  type Holiday,
} from '../../api/equipment'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors } from './equipmentAccess'

const SHOW_DATE = 'DD/MM/YYYY'
const WEEKDAYS = ['Thứ Hai', 'Thứ Ba', 'Thứ Tư', 'Thứ Năm', 'Thứ Sáu', 'Thứ Bảy', 'Chủ nhật']
/** Giờ làm việc chọn theo bước 15 phút (00:00 … 23:45). */
const TIMES = Array.from({ length: 96 }, (_, i) => `${String(Math.floor(i / 4)).padStart(2, '0')}:${String((i % 4) * 15).padStart(2, '0')}`)
const PRIORITY_HOURS = [
  { name: 'slaEmergencyHours', label: 'Khẩn cấp', max: 720 },
  { name: 'slaHighHours', label: 'Cao', max: 720 },
  { name: 'slaMediumHours', label: 'Trung bình', max: 720 },
  { name: 'slaLowHours', label: 'Thấp', max: 2160 },
] as const

type SlaKeys =
  | 'slaEmergencyHours'
  | 'slaHighHours'
  | 'slaMediumHours'
  | 'slaLowHours'
  | 'slaCriticalFactor'
  | 'slaCritical24h'
  | 'workdayStart'
  | 'workdayEnd'
  | 'pauseSlaOnWait'
  | 'autoAcceptDays'

type SlaFormValues = Pick<EquipmentSettingsValues, SlaKeys> & { workDays: number[] }

/** "1,2,3,4,5,6" (1 là thứ Hai … 7 là Chủ nhật) ↔ danh sách số. */
const parseWorkDays = (value: string) =>
  value
    .split(',')
    .map((d) => Number(d.trim()))
    .filter((d) => Number.isInteger(d) && d >= 1 && d <= 7)
const weekdayOf = (date: string) => WEEKDAYS[(dayjs(date).day() + 6) % 7]

function SlaSettingsForm({ settings }: { settings: EquipmentSettings }) {
  const [form] = Form.useForm<SlaFormValues>()
  const [errors, setErrors] = useState<string[]>([])
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const v = settings.values
  const save = useMutation({
    // Chỉ gửi tham số SLA: tham số mã tài sản, bảo hành ở tab Tham số giữ nguyên.
    mutationFn: (values: SlaFormValues) =>
      equipmentApi.updateSettings({
        slaEmergencyHours: values.slaEmergencyHours,
        slaHighHours: values.slaHighHours,
        slaMediumHours: values.slaMediumHours,
        slaLowHours: values.slaLowHours,
        slaCriticalFactor: values.slaCriticalFactor,
        slaCritical24h: values.slaCritical24h,
        workdayStart: values.workdayStart,
        workdayEnd: values.workdayEnd,
        workDays: [...values.workDays].sort((a, b) => a - b).join(','),
        pauseSlaOnWait: values.pauseSlaOnWait,
        autoAcceptDays: values.autoAcceptDays,
      }),
    onMutate: () => setErrors([]),
    onSuccess: (saved) => {
      queryClient.setQueryData(equipmentKeys.settings, saved)
      void message.success('Đã lưu tham số sửa chữa. Phiếu báo từ bây giờ tính hạn theo tham số mới.')
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Form
      form={form}
      layout="vertical"
      requiredMark={false}
      style={{ maxWidth: 720 }}
      initialValues={{
        slaEmergencyHours: v.slaEmergencyHours,
        slaHighHours: v.slaHighHours,
        slaMediumHours: v.slaMediumHours,
        slaLowHours: v.slaLowHours,
        slaCriticalFactor: v.slaCriticalFactor,
        slaCritical24h: v.slaCritical24h,
        workdayStart: v.workdayStart,
        workdayEnd: v.workdayEnd,
        workDays: parseWorkDays(v.workDays),
        pauseSlaOnWait: v.pauseSlaOnWait,
        autoAcceptDays: v.autoAcceptDays,
      }}
      onFinish={(values) => save.mutate(values)}
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Typography.Paragraph type="secondary">
        Hạn xử lý tính bằng giờ làm việc từ lúc khoa báo hỏng. Đổi tham số chỉ áp dụng cho phiếu báo sau khi lưu.
      </Typography.Paragraph>
      <Flex gap={16} wrap>
        {PRIORITY_HOURS.map((p) => (
          <Form.Item key={p.name} name={p.name} label={`${p.label} (giờ)`} rules={[{ required: true, message: 'Nhập số giờ.' }]}>
            <InputNumber min={0.25} max={p.max} step={0.5} precision={2} style={{ width: 120 }} />
          </Form.Item>
        ))}
      </Flex>
      <Flex gap={16} wrap>
        <Form.Item name="workdayStart" label="Giờ làm việc từ" rules={[{ required: true, message: 'Chọn giờ.' }]}>
          <Select showSearch options={TIMES.map((t) => ({ value: t, label: t }))} style={{ width: 120 }} />
        </Form.Item>
        <Form.Item name="workdayEnd" label="đến" rules={[{ required: true, message: 'Chọn giờ.' }]}>
          <Select showSearch options={TIMES.map((t) => ({ value: t, label: t }))} style={{ width: 120 }} />
        </Form.Item>
      </Flex>
      <Form.Item name="workDays" label="Ngày làm việc" rules={[{ required: true, type: 'array', min: 1, message: 'Chọn ít nhất một ngày.' }]}>
        <Checkbox.Group options={WEEKDAYS.map((label, i) => ({ value: i + 1, label }))} />
      </Form.Item>
      <Flex gap={16} wrap>
        <Form.Item
          name="slaCriticalFactor"
          label="Hệ số hạn cho khoa trọng yếu"
          extra="0,5 là hạn còn một nửa."
          rules={[{ required: true, message: 'Nhập hệ số.' }]}
        >
          <InputNumber min={0.1} max={1} step={0.05} precision={2} style={{ width: 120 }} />
        </Form.Item>
        <Form.Item name="slaCritical24h" label="Khoa trọng yếu tính hạn 24/7" valuePropName="checked" extra="Không trừ ngoài giờ, ngày nghỉ.">
          <Switch />
        </Form.Item>
      </Flex>
      <Form.Item
        name="pauseSlaOnWait"
        label="Dừng đồng hồ khi chờ linh kiện, gửi hãng"
        valuePropName="checked"
        extra="Làm tiếp thì hạn dời theo phần thời gian còn lại; phiếu đã quá hạn lúc dừng thì giữ hạn cũ."
      >
        <Switch />
      </Form.Item>
      <Form.Item
        name="autoAcceptDays"
        label="Tự nghiệm thu sau (ngày)"
        extra="Khoa không nghiệm thu hay trả lại trong bấy nhiêu ngày thì phiếu tự đóng; 0 là không tự nghiệm thu."
        rules={[{ required: true, message: 'Nhập số ngày.' }]}
      >
        <InputNumber min={0} max={30} precision={0} style={{ width: 120 }} />
      </Form.Item>
      <Button type="primary" htmlType="submit" loading={save.isPending}>
        Lưu tham số sửa chữa
      </Button>
    </Form>
  )
}

function CriticalDepartmentsCard() {
  const critical = useCriticalDepartments()
  const departments = useDepartments(true)
  const [selected, setSelected] = useState<string[] | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (ids: string[]) => equipmentApi.setCriticalDepartments(ids),
    onSuccess: (saved) => {
      queryClient.setQueryData(equipmentKeys.criticalDepartments, saved)
      setSelected(null)
      void message.success('Đã lưu danh sách khoa trọng yếu.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const value = selected ?? critical.data ?? []
  return (
    <Card size="small" title="Khoa trọng yếu" style={{ marginBottom: 16 }}>
      <Typography.Paragraph type="secondary">
        Thiết bị của các khoa này có hạn xử lý ngắn hơn (theo hệ số) hoặc tính 24/7, ví dụ Cấp cứu, Hồi sức, Khám bệnh.
      </Typography.Paragraph>
      {critical.isError ? <Alert type="error" showIcon title={errorMessage(critical.error)} style={{ marginBottom: 12 }} /> : null}
      <Space wrap align="start">
        <Select
          mode="multiple"
          allowClear
          optionFilterProp="label"
          placeholder="Chọn khoa"
          style={{ minWidth: 320, maxWidth: '100%' }}
          loading={critical.isPending || departments.isPending}
          options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` }))}
          value={value}
          onChange={(ids: string[]) => setSelected(ids)}
          aria-label="Khoa trọng yếu"
        />
        <Button type="primary" disabled={selected === null} loading={save.isPending} onClick={() => save.mutate(value)}>
          Lưu khoa trọng yếu
        </Button>
      </Space>
    </Card>
  )
}

interface HolidayFormValues {
  range: [Dayjs, Dayjs | null]
  name: string
}

function HolidaysCard() {
  const holidays = useHolidays()
  const [form] = Form.useForm<HolidayFormValues>()
  const [errors, setErrors] = useState<string[]>([])
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const saved = (list: Holiday[]) => queryClient.setQueryData(equipmentKeys.holidays, list)
  const add = useMutation({
    mutationFn: (values: HolidayFormValues) =>
      equipmentApi.addHolidays({
        from: values.range[0].format('YYYY-MM-DD'),
        to: values.range[1] ? values.range[1].format('YYYY-MM-DD') : null,
        name: values.name.trim(),
      }),
    onMutate: () => setErrors([]),
    onSuccess: (list) => {
      saved(list)
      form.resetFields()
      void message.success('Đã thêm ngày nghỉ.')
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  const remove = useMutation({
    mutationFn: (date: string) => equipmentApi.removeHoliday(date),
    onSuccess: (list) => {
      saved(list)
      void message.success('Đã xóa ngày nghỉ.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const today = dayjs().format('YYYY-MM-DD')
  const columns: TableColumnsType<Holiday> = [
    {
      title: 'Ngày',
      render: (_, row) => <Typography.Text type={row.date < today ? 'secondary' : undefined}>{`${weekdayOf(row.date)}, ${formatDate(row.date)}`}</Typography.Text>,
    },
    { title: 'Tên ngày nghỉ', dataIndex: 'name' },
    {
      title: '',
      render: (_, row) => (
        <Popconfirm title={`Xóa ngày nghỉ ${formatDate(row.date)}?`} okText="Xóa" cancelText="Không" onConfirm={() => remove.mutate(row.date)}>
          <Button size="small" icon={<DeleteOutlined />} aria-label={`Xóa ngày nghỉ ${formatDate(row.date)}`} />
        </Popconfirm>
      ),
    },
  ]
  return (
    <Card size="small" title="Ngày nghỉ lễ, Tết">
      <Typography.Paragraph type="secondary">
        Ngày nghỉ không tính vào hạn xử lý (trừ khoa trọng yếu tính 24/7). Nghỉ nhiều ngày liền thì chọn khoảng ngày (tối đa 31 ngày).
      </Typography.Paragraph>
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="inline" requiredMark={false} onFinish={(values) => add.mutate(values)} style={{ marginBottom: 12, rowGap: 8 }}>
        <Form.Item name="range" rules={[{ required: true, message: 'Chọn ngày.' }]}>
          <DatePicker.RangePicker format={SHOW_DATE} allowEmpty={[false, true]} placeholder={['Từ ngày', 'Đến ngày']} aria-label="Ngày nghỉ" />
        </Form.Item>
        <Form.Item name="name" rules={[{ required: true, whitespace: true, message: 'Nhập tên ngày nghỉ.' }]}>
          <Input maxLength={100} placeholder="Tên, ví dụ Tết Nguyên đán" style={{ width: 240 }} aria-label="Tên ngày nghỉ" />
        </Form.Item>
        <Button type="primary" htmlType="submit" loading={add.isPending}>
          Thêm ngày nghỉ
        </Button>
      </Form>
      {holidays.isError ? <Alert type="error" showIcon title={errorMessage(holidays.error)} /> : null}
      <Table
        rowKey="date"
        size="small"
        columns={columns}
        dataSource={holidays.data}
        loading={holidays.isPending}
        pagination={{ pageSize: 10, hideOnSinglePage: true, showSizeChanger: false }}
        locale={{ emptyText: 'Chưa khai báo ngày nghỉ.' }}
      />
    </Card>
  )
}

/** Tab "Sửa chữa" của Danh mục và tham số (Phòng CNTT): hạn xử lý theo mức, giờ làm việc, khoa trọng yếu, ngày nghỉ, tự nghiệm thu. */
export function RepairSettingsTab({ settings }: { settings: EquipmentSettings }) {
  return (
    <>
      <Card size="small" title="Hạn xử lý và nghiệm thu" style={{ marginBottom: 16 }}>
        <SlaSettingsForm settings={settings} />
      </Card>
      <CriticalDepartmentsCard />
      <HolidaysCard />
    </>
  )
}
