import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Form, Input, InputNumber, Switch, Table, Typography } from 'antd'
import {
  examinationAlertSettingsApi,
  settingsKeys,
  useExaminationAlertSettings,
  type ExaminationAlertSettings,
  type ExaminationAlertValues,
} from '../../../api/settings'
import { applyServerFieldErrors, errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'

type Values = Omit<ExaminationAlertValues, 'waitMinutes' | 'pollMinutes'> & { waitMinutes: number | null; pollMinutes: number | null }

/** Bật/tắt và tham số báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181). Có hiệu lực ngay sau khi lưu. */
export function ExaminationAlertSettingsCard() {
  const settings = useExaminationAlertSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [form] = Form.useForm<Values>()
  const save = useMutation({
    mutationFn: examinationAlertSettingsApi.update,
    onSuccess: (result) => {
      queryClient.setQueryData(settingsKeys.examinationAlerts, result)
      form.setFieldsValue(result.settings)
      message.success(
        result.settings.enabled ? `Đã lưu: quá ${result.settings.waitMinutes} phút từ giờ khám thì báo bác sĩ.` : 'Đã lưu: không báo bác sĩ.',
      )
    },
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) message.error(errorMessage(error))
    },
  })
  const data = settings.data

  return (
    <Card title="Báo bác sĩ chưa lập phiếu nhận định" loading={settings.isPending} style={{ marginTop: 16 }}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {data && (
        <Form<Values> form={form} layout="vertical" initialValues={data.settings} onFinish={(values) => save.mutate(values)}>
          <Typography.Paragraph>
            Lượt đã có phiếu điều dưỡng, bác sĩ đã khám mà chưa có phiếu nhận định của bác sĩ thì tự nhắn bác sĩ đó qua Trao đổi nội bộ,
            mỗi lượt một lần. Chỉ hỏi HIS về các lượt đang chờ; hết lượt chờ thì không gọi HIS.
          </Typography.Paragraph>
          {!data.available && <Alert type="info" showIcon title="Chưa cấu hình API thông tin người bệnh nên chưa bật được." style={{ marginBottom: 16 }} />}
          {data.settings.enabled && !data.chatEnabled && (
            <Alert type="warning" showIcon title="Trao đổi nội bộ đang tắt nên chưa báo được." style={{ marginBottom: 16 }} />
          )}
          <Form.Item name="enabled" label="Bật báo bác sĩ" valuePropName="checked">
            <Switch disabled={!data.available && !data.settings.enabled} />
          </Form.Item>
          <Form.Item name="waitMinutes" label="Báo sau giờ khám (phút)" extra="Từ 1 đến 120 phút." rules={[{ required: true, message: 'Nhập số phút.' }]}>
            <InputNumber min={1} max={120} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item
            name="pollMinutes"
            label="Hỏi HIS cách nhau (phút)"
            extra="Từ 1 đến 30 phút. HIS lỗi hoặc trả lời quá 5 giây thì tự giãn ra 5 phút, rồi 15 phút."
            rules={[{ required: true, message: 'Nhập số phút.' }]}
          >
            <InputNumber min={1} max={30} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item name="start" label="Chạy từ lúc" rules={[{ required: true, message: 'Nhập giờ bắt đầu.' }]}>
            <Input type="time" style={{ width: 130 }} />
          </Form.Item>
          <Form.Item name="end" label="Ngưng lúc" rules={[{ required: true, message: 'Nhập giờ ngưng.' }]}>
            <Input type="time" style={{ width: 130 }} />
          </Form.Item>
          <Button type="primary" htmlType="submit" loading={save.isPending}>
            Lưu
          </Button>
          <LastRun run={data.lastRun} />
          {data.unmatchedDoctors.length > 0 && <Unmatched doctors={data.unmatchedDoctors} />}
        </Form>
      )}
    </Card>
  )
}

function LastRun({ run }: { run: ExaminationAlertSettings['lastRun'] }) {
  return (
    <Typography.Paragraph type={run && !run.succeeded ? 'danger' : 'secondary'} style={{ margin: '12px 0 0' }}>
      {!run
        ? 'Chưa hỏi HIS lần nào từ khi máy chủ khởi động.'
        : `Lần hỏi HIS gần nhất ${formatDateTime(run.atUtc)}: ${run.waiting} lượt, ${run.elapsedMs} mili giây${run.succeeded ? '.' : ', không lấy được.'}`}
    </Typography.Paragraph>
  )
}

function Unmatched({ doctors }: { doctors: ExaminationAlertSettings['unmatchedDoctors'] }) {
  return (
    <section aria-label="Bác sĩ chưa khai mã HIS" style={{ marginTop: 16 }}>
      <Alert
        type="warning"
        showIcon
        title="Bác sĩ chưa khai mã HIS nên chưa báo được (30 ngày qua)"
        description="Mở Quản trị → Người dùng, sửa tài khoản của bác sĩ và nhập đúng mã dưới đây vào ô Mã HIS."
        style={{ marginBottom: 8 }}
      />
      <Table
        size="small"
        rowKey="code"
        dataSource={doctors}
        pagination={doctors.length > 10 ? { pageSize: 10, showSizeChanger: false } : false}
        columns={[
          { title: 'Mã HIS', dataIndex: 'code' },
          { title: 'Tên trên HIS', dataIndex: 'name', render: (name: string | null) => name ?? '–' },
          { title: 'Số lượt', dataIndex: 'count', align: 'right' },
        ]}
      />
    </section>
  )
}
