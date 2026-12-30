import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Form, Input, InputNumber, Radio, Switch, Typography } from 'antd'
import { nurseAlertSettingsApi, settingsKeys, useNurseAlertSettings, type NurseAlertValues } from '../../../api/settings'
import { applyServerFieldErrors, errorMessage } from '../../../utils/formErrors'

const minutesRule = [{ required: true, message: 'Nhập số phút.' }]

/** Bật/tắt và tham số nhắc điều dưỡng về phiếu nhận định chưa ký, chưa lập (quyết định 184). Có hiệu lực ngay sau khi lưu. */
export function NurseAlertSettingsCard() {
  const settings = useNurseAlertSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [form] = Form.useForm<NurseAlertValues>()
  const save = useMutation({
    mutationFn: nurseAlertSettingsApi.update,
    onSuccess: (result) => {
      queryClient.setQueryData(settingsKeys.nurseAlerts, result)
      form.setFieldsValue(result.settings)
      message.success('Đã lưu cấu hình nhắc điều dưỡng.')
    },
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) message.error(errorMessage(error))
    },
  })
  const data = settings.data

  return (
    <Card title="Nhắc điều dưỡng về phiếu nhận định" loading={settings.isPending} style={{ marginTop: 16 }}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {data && (
        <Form<NurseAlertValues> form={form} layout="vertical" initialValues={data.settings} onFinish={(values) => save.mutate(values)}>
          <Typography.Paragraph>
            Tự nhắn qua Trao đổi nội bộ, mỗi phiếu, mỗi lượt một lần. Chỉ dùng dữ liệu của phần mềm, không gọi HIS.
          </Typography.Paragraph>
          {(data.settings.unsignedEnabled || data.settings.missingEnabled) && !data.chatEnabled && (
            <Alert type="warning" showIcon title="Trao đổi nội bộ đang tắt nên chưa nhắc được." style={{ marginBottom: 16 }} />
          )}
          <Form.Item name="unsignedEnabled" label="Nhắc phiếu đã lập mà chưa ký" valuePropName="checked" extra="Báo điều dưỡng lập phiếu.">
            <Switch />
          </Form.Item>
          <Form.Item name="unsignedMinutes" label="Nhắc sau khi lập phiếu (phút)" extra="Từ 1 đến 480 phút." rules={minutesRule}>
            <InputNumber min={1} max={480} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item
            name="missingEnabled"
            label="Nhắc lượt chưa có phiếu điều dưỡng"
            valuePropName="checked"
            extra="Lượt đã ký xong phiếu đăng ký khám bệnh mà chưa có phiếu nhận định của điều dưỡng."
          >
            <Switch />
          </Form.Item>
          <Form.Item name="missingMinutes" label="Nhắc sau khi đăng ký xong (phút)" extra="Từ 1 đến 480 phút." rules={minutesRule}>
            <InputNumber min={1} max={480} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item name="missingTo" label="Lượt chưa có phiếu thì báo" extra="Theo khoa/phòng ghi trên phiếu đăng ký khám bệnh.">
            <Radio.Group
              options={[
                { value: 'Nurses', label: 'Điều dưỡng của khoa' },
                { value: 'Heads', label: 'Trưởng khoa' },
              ]}
            />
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
        </Form>
      )}
    </Card>
  )
}
