import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Form, Input, InputNumber, Switch, Typography } from 'antd'
import { chatApi, chatKeys } from '../../../api/chat'
import { applyServerFieldErrors, errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'
import { EmergencyTeams } from '../../chat/EmergencyTeams'

interface Values {
  enabled: boolean
  retentionDays: number | null
  teamsDomain: string | null
  allowReveal: boolean
  dayShiftStart: string
  nightShiftStart: string
  escalateMinutes: number | null
  criticalEnabled: boolean
  criticalMinutes: number | null
  officeStart: string
  officeEnd: string
  leaderRoster: string
}

/** Bật/tắt Trao đổi nội bộ, số ngày lưu tin, tên miền email Teams (quyết định 145). */
export function ChatSettingsCard() {
  const settings = useQuery({ queryKey: chatKeys.settings, queryFn: ({ signal }) => chatApi.settings(signal) })
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [form] = Form.useForm<Values>()
  const save = useMutation({
    mutationFn: (values: Values) => chatApi.updateSettings({ ...values, teamsDomain: values.teamsDomain?.trim() || null }),
    onSuccess: (result) => {
      queryClient.setQueryData(chatKeys.settings, result)
      form.setFieldsValue(result)
      void queryClient.invalidateQueries({ queryKey: chatKeys.all })
      message.success(result.enabled ? 'Đã lưu: Trao đổi nội bộ đang bật.' : 'Đã lưu: Trao đổi nội bộ đang tắt.')
    },
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) message.error(errorMessage(error))
    },
  })

  return (
    <Card title="Trao đổi nội bộ" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {settings.data && (
        <Form form={form} layout="vertical" initialValues={settings.data} onFinish={(values) => save.mutate(values)}>
          <Typography.Paragraph>
            Nhân viên nhắn tin với nhau trong phần mềm. Tài khoản đơn vị ngoài, kiosk và màn hình theo dõi không dùng được. Tin được mã
            hóa; quản trị không xem được tin của người khác.
          </Typography.Paragraph>
          <Form.Item name="enabled" label="Bật Trao đổi nội bộ" valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item
            name="retentionDays"
            label="Tự xóa tin sau (ngày)"
            extra="Từ 7 đến 365 ngày. Giảm số ngày thì tin cũ hơn bị xóa hẳn trong vòng 1 giờ."
            rules={[{ required: true, message: 'Nhập số ngày lưu tin.' }]}
          >
            <InputNumber min={7} max={365} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item
            name="teamsDomain"
            label="Tên miền email Teams"
            extra='Ví dụ: benhvien.example. Nút "Mở Teams" hiện cạnh người có email thuộc tên miền này. Để trống thì không có nút.'
          >
            <Input maxLength={200} />
          </Form.Item>
          <Form.Item
            name="allowReveal"
            label="Cho mở phần che của hình"
            valuePropName="checked"
            extra="Bật thì người gửi được chọn “Che, cho mở xem”: hình gốc có thể có thông tin người bệnh, lưu mã hóa trên máy chủ 7 ngày; người xem phải nhập lại mật khẩu, mỗi lần mở đều ghi nhật ký. Máy chủ thật chỉ bật khi lãnh đạo bệnh viện và pháp chế đồng ý."
          >
            <Switch />
          </Form.Item>
          <Form.Item
            name="dayShiftStart"
            label="Ca trực ngày bắt đầu lúc"
            extra="Từ 05:00 đến 09:59. Dùng để biết ai đang trực theo lịch trực đã duyệt; cũng là giờ đổi người trực 24 giờ."
            rules={[{ required: true, message: 'Nhập giờ bắt đầu ca ngày.' }]}
          >
            <Input type="time" style={{ width: 130 }} />
          </Form.Item>
          <Form.Item
            name="nightShiftStart"
            label="Ca trực đêm bắt đầu lúc"
            extra="Từ 16:00 đến 22:59."
            rules={[{ required: true, message: 'Nhập giờ bắt đầu ca đêm.' }]}
          >
            <Input type="time" style={{ width: 130 }} />
          </Form.Item>
          <Form.Item
            name="escalateMinutes"
            label="Tự chuyển tin ưu tiên chưa đọc sau (phút)"
            extra="Tin ưu tiên nhắn riêng: chuyển cho người trực còn lại, chờ thêm từng ấy phút nữa thì chuyển cho Trưởng khoa. Nhập 0 là không chuyển."
            rules={[{ required: true, message: 'Nhập số phút.' }]}
          >
            <InputNumber min={0} max={30} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item
            name="criticalEnabled"
            label="Tự báo kết quả nguy cấp"
            valuePropName="checked"
            extra="Có kết quả nguy cấp thì tự gửi tin vào nhóm của khoa nhận. Khoa chưa bấm đã nhận thì tự chuyển: người đang trực, Trưởng khoa, rồi Phòng KHTH (giờ hành chánh) hoặc trực lãnh đạo (ngoài giờ) cùng người đã báo. Vẫn gọi điện theo quy trình."
          >
            <Switch />
          </Form.Item>
          <Form.Item
            name="criticalMinutes"
            label="Khoa chưa nhận thì chuyển bước sau mỗi (phút)"
            rules={[{ required: true, message: 'Nhập số phút.' }]}
          >
            <InputNumber min={1} max={30} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item name="officeStart" label="Giờ hành chánh bắt đầu lúc" extra="Thứ Hai đến thứ Sáu, trừ ngày lễ trong danh mục chấm công." rules={[{ required: true, message: 'Nhập giờ bắt đầu.' }]}>
            <Input type="time" style={{ width: 130 }} />
          </Form.Item>
          <Form.Item name="officeEnd" label="Giờ hành chánh hết lúc" rules={[{ required: true, message: 'Nhập giờ kết thúc.' }]}>
            <Input type="time" style={{ width: 130 }} />
          </Form.Item>
          <Form.Item
            name="leaderRoster"
            label="Tên lịch trực lãnh đạo"
            extra="Ghi đúng tên lịch trực toàn viện mà Phòng KHTH lập và duyệt hằng tháng."
            rules={[{ required: true, whitespace: true, message: 'Nhập tên lịch trực.' }]}
          >
            <Input maxLength={100} style={{ maxWidth: 320 }} />
          </Form.Item>
          <Button type="primary" htmlType="submit" loading={save.isPending}>
            Lưu
          </Button>
          {settings.data.updatedAtUtc && (
            <Typography.Paragraph type="secondary" style={{ margin: '12px 0 0' }}>
              Đổi lần cuối {formatDateTime(settings.data.updatedAtUtc)}.
            </Typography.Paragraph>
          )}
        </Form>
      )}
      {settings.data?.enabled && <EmergencyTeams />}
    </Card>
  )
}
