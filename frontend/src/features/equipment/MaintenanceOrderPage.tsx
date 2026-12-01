import { ArrowLeftOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Checkbox, Descriptions, Flex, Form, Input, InputNumber, Modal, Radio, Space, Spin, Tag, Typography } from 'antd'
import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { equipmentKeys } from '../../api/equipment'
import {
  maintenanceApi,
  maintenanceKeys,
  useMaintenanceOrder,
  type CompleteMaintenanceInput,
  type MaintenanceItemResult,
  type MaintenanceOrder,
} from '../../api/equipmentMaintenance'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors } from './equipmentAccess'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { MaintenanceDue, MaintenanceStatusTag } from './MaintenanceParts'

const orDash = (value: string | null | undefined) => value || '—'

/** Sau khi làm hoặc bỏ qua phiếu: lưu phiếu nhận về, tải lại danh sách, số liệu, kế hoạch, hồ sơ thiết bị, phiếu sửa chữa. */
function useOrderSaved() {
  const queryClient = useQueryClient()
  return (saved: MaintenanceOrder) => {
    queryClient.setQueryData(maintenanceKeys.order(saved.id), saved)
    void queryClient.invalidateQueries({ queryKey: maintenanceKeys.lists })
    void queryClient.invalidateQueries({ queryKey: maintenanceKeys.summary })
    void queryClient.invalidateQueries({ queryKey: maintenanceKeys.plans })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.repairs })
  }
}

interface ChecklistValues {
  results: { result?: MaintenanceItemResult; note?: string }[]
  note?: string
  laborHours?: number | null
  createRepair?: boolean
}

/** Ghi kết quả từng mục (Đạt, Không đạt, ghi chú), ghi chú chung, giờ công; có mục không đạt thì có thể lập phiếu sửa chữa luôn. */
function ChecklistForm({ order }: { order: MaintenanceOrder }) {
  const [form] = Form.useForm<ChecklistValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useOrderSaved()
  const { message } = App.useApp()
  const results = Form.useWatch('results', form)
  const anyFail = (results ?? []).some((r) => r?.result === 'Fail')
  const complete = useMutation({
    mutationFn: (values: ChecklistValues) => {
      const input: CompleteMaintenanceInput = {
        items: values.results.map((r) => ({ result: r.result as MaintenanceItemResult, note: r.note?.trim() || null })),
        note: values.note?.trim() || null,
        laborHours: values.laborHours ?? null,
        createRepair: values.results.some((r) => r.result === 'Fail') && (values.createRepair ?? true),
      }
      return maintenanceApi.complete(order.id, input)
    },
    onMutate: () => setErrors([]),
    onSuccess: (done) => {
      saved(done)
      void message.success(done.repairTicketNumber ? `Đã hoàn thành. Phiếu sửa chữa ${done.repairTicketNumber}.` : 'Đã hoàn thành phiếu bảo trì.')
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Form
      form={form}
      layout="vertical"
      requiredMark={false}
      initialValues={{ results: order.items.map(() => ({})), createRepair: true }}
      onFinish={(values) => complete.mutate(values)}
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      {order.items.map((item, index) => (
        <div key={item.position} style={{ borderBottom: '1px solid var(--ant-color-border-secondary, #f0f0f0)', padding: '8px 0' }}>
          <Typography.Text strong>{`${item.position}. ${item.text}`}</Typography.Text>
          <Flex gap={12} wrap align="start" style={{ marginTop: 8 }}>
            <Form.Item
              name={['results', index, 'result']}
              rules={[{ required: true, message: 'Chọn Đạt hoặc Không đạt.' }]}
              style={{ marginBottom: 0 }}
            >
              <Radio.Group
                optionType="button"
                aria-label={`Kết quả mục ${item.position}`}
                options={[
                  { value: 'Pass', label: 'Đạt' },
                  { value: 'Fail', label: 'Không đạt' },
                ]}
              />
            </Form.Item>
            <Form.Item name={['results', index, 'note']} style={{ flex: '1 1 240px', marginBottom: 0 }}>
              <Input maxLength={500} placeholder="Ghi chú (không bắt buộc)" aria-label={`Ghi chú mục ${item.position}`} />
            </Form.Item>
          </Flex>
        </div>
      ))}
      <Form.Item name="note" label="Ghi chú chung" style={{ marginTop: 16 }}>
        <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 5 }} />
      </Form.Item>
      <Form.Item name="laborHours" label="Giờ công">
        <InputNumber min={0} max={1000} step={0.5} precision={2} style={{ width: 160 }} />
      </Form.Item>
      {anyFail ? (
        <Form.Item name="createRepair" valuePropName="checked">
          <Checkbox>Lập phiếu sửa chữa cho các mục không đạt (thiết bị đang có phiếu chưa xong thì gắn phiếu đó)</Checkbox>
        </Form.Item>
      ) : null}
      <Button type="primary" htmlType="submit" loading={complete.isPending}>
        Hoàn thành
      </Button>
    </Form>
  )
}

function SkipModal({ order, onClose }: { order: MaintenanceOrder; onClose: () => void }) {
  const [form] = Form.useForm<{ reason: string }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useOrderSaved()
  const { message } = App.useApp()
  const skip = useMutation({
    mutationFn: (values: { reason: string }) => maintenanceApi.skip(order.id, values.reason.trim()),
    onMutate: () => setErrors([]),
    onSuccess: (done) => {
      saved(done)
      void message.success('Đã bỏ qua kỳ bảo trì này.')
      onClose()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Modal open title={`Bỏ qua kỳ bảo trì ${order.number}`} okText="Bỏ qua kỳ này" onOk={() => form.submit()} confirmLoading={skip.isPending} onCancel={onClose} destroyOnHidden>
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Typography.Paragraph type="secondary">Kỳ bị bỏ qua tính là không làm khi tính tỷ lệ tuân thủ.</Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => skip.mutate(values)}>
        <Form.Item name="reason" label="Lý do bỏ qua" rules={[{ required: true, whitespace: true, message: 'Nhập lý do bỏ qua.' }]}>
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} placeholder="Ví dụ: máy mang đi sửa ở hãng, khoa đóng cửa" />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Kết quả đã ghi của từng mục. */
function ChecklistResult({ order }: { order: MaintenanceOrder }) {
  return (
    <ul aria-label="Kết quả mục kiểm tra" style={{ listStyle: 'none', padding: 0, margin: 0 }}>
      {order.items.map((item) => (
        <li key={item.position} style={{ borderBottom: '1px solid var(--ant-color-border-secondary, #f0f0f0)', padding: '8px 0' }}>
          <Space size={8} wrap>
            <span>{`${item.position}. ${item.text}`}</span>
            {item.result === 'Pass' ? <Tag color="success">Đạt</Tag> : item.result === 'Fail' ? <Tag color="error">Không đạt</Tag> : null}
          </Space>
          {item.note ? (
            <div>
              <Typography.Text type="secondary">{item.note}</Typography.Text>
            </div>
          ) : null}
        </li>
      ))}
    </ul>
  )
}

/** Phiếu bảo trì: thông tin, checklist (kỹ thuật viên ghi kết quả, hoàn thành hoặc bỏ qua kỳ), kết quả đã ghi. */
export function MaintenanceOrderPage() {
  const { id = '' } = useParams()
  const order = useMaintenanceOrder(id)
  const [skipping, setSkipping] = useState(false)
  const data = order.data

  if (order.isError) {
    return (
      <>
        <PageHeader title="Phiếu bảo trì" />
        <Alert type="error" showIcon title={errorMessage(order.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const open = data.status === 'Open'
  return (
    <>
      <Link to="/thiet-bi/bao-tri">
        <ArrowLeftOutlined /> Bảo trì định kỳ
      </Link>
      <PageHeader
        title={`Phiếu bảo trì ${data.number}`}
        extra={data.actions.skip ? <Button onClick={() => setSkipping(true)}>Bỏ qua kỳ này</Button> : null}
      />
      <Card size="small" title="Thông tin phiếu" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Thiết bị">
            <Link to={`/thiet-bi/tai-san/${data.assetId}`}>{data.assetCode}</Link> · {data.assetName}
          </Descriptions.Item>
          <Descriptions.Item label="Khoa">{data.departmentName ?? WAREHOUSE_LABEL}</Descriptions.Item>
          <Descriptions.Item label="Kế hoạch">{data.planName}</Descriptions.Item>
          <Descriptions.Item label="Hạn">
            <MaintenanceDue due={data.dueDate} overdue={data.overdue} />
          </Descriptions.Item>
          <Descriptions.Item label="Trạng thái">
            <Space size={4} wrap>
              <MaintenanceStatusTag status={data.status} />
              {data.status === 'Done' ? data.onTime ? <Tag color="success">Đúng hạn</Tag> : <Tag color="warning">Trễ hạn</Tag> : null}
            </Space>
          </Descriptions.Item>
          <Descriptions.Item label="Người làm">
            {data.closedByName ? `${data.closedByName}, ${formatDateTime(data.closedAtUtc)}` : '—'}
          </Descriptions.Item>
          {data.status === 'Done' ? (
            <>
              <Descriptions.Item label="Giờ công">{data.laborHours ? data.laborHours.toLocaleString('vi-VN') : '—'}</Descriptions.Item>
              <Descriptions.Item label="Phiếu sửa chữa">
                {data.repairTicketId ? <Link to={`/thiet-bi/sua-chua/${data.repairTicketId}`}>{data.repairTicketNumber}</Link> : '—'}
              </Descriptions.Item>
              <Descriptions.Item label="Ghi chú" span="filled">
                <span style={{ whiteSpace: 'pre-line' }}>{orDash(data.note)}</span>
              </Descriptions.Item>
            </>
          ) : null}
          {data.status === 'Skipped' ? (
            <Descriptions.Item label="Lý do bỏ qua" span="filled">
              <span style={{ whiteSpace: 'pre-line' }}>{data.skipReason}</span>
            </Descriptions.Item>
          ) : null}
        </Descriptions>
      </Card>
      <Card size="small" title="Mục kiểm tra">
        {open && data.actions.complete ? (
          <ChecklistForm order={data} />
        ) : open ? (
          <>
            <Typography.Paragraph type="secondary">Kỹ thuật viên Phòng CNTT ghi kết quả khi bảo trì.</Typography.Paragraph>
            <ChecklistResult order={data} />
          </>
        ) : (
          <ChecklistResult order={data} />
        )}
      </Card>
      {skipping ? <SkipModal order={data} onClose={() => setSkipping(false)} /> : null}
    </>
  )
}
