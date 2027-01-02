import { useMutation } from '@tanstack/react-query'
import { Alert, Form, Input, Modal, Typography } from 'antd'
import { useState } from 'react'
import { remoteAccessApi } from '../api/settings'
import { applyServerFieldErrors, errorMessage } from '../utils/formErrors'

interface RequestValues {
  userName: string
  password: string
  reason: string
}

interface Props {
  initialUserName: string
  initialPassword: string
  onClose: () => void
}

/**
 * Gửi yêu cầu dùng phần mềm từ ngoài mạng bệnh viện (quyết định 92), mở từ khung "Đang ở ngoài mạng của bệnh viện" ở trang đăng
 * nhập. Máy chủ tự ghi địa chỉ máy và trả lời như nhau dù tên đăng nhập, mật khẩu đúng hay sai, nên câu báo ở đây không khẳng định
 * yêu cầu đã được ghi.
 */
export function RemoteAccessRequestModal({ initialUserName, initialPassword, onClose }: Props) {
  const [form] = Form.useForm<RequestValues>()
  const [problem, setProblem] = useState<string | null>(null)
  const submit = useMutation({
    mutationFn: (values: RequestValues) => remoteAccessApi.submit(values),
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) {
        setProblem(errorMessage(error))
      }
    },
  })
  const sent = submit.data

  return (
    <Modal
      open
      title="Gửi yêu cầu dùng từ ngoài"
      okText={sent ? 'Xong' : 'Gửi yêu cầu'}
      cancelText="Hủy"
      cancelButtonProps={sent ? { style: { display: 'none' } } : undefined}
      confirmLoading={submit.isPending}
      onOk={() => (sent ? onClose() : form.submit())}
      onCancel={onClose}
      destroyOnHidden
    >
      {sent ? (
        <Alert
          type="success"
          showIcon
          title="Đã gửi yêu cầu"
          description={
            <>
              <div>
                Địa chỉ máy bạn đang dùng: <strong>{sent.clientAddress}</strong>
              </div>
              <div>
                Nếu tên đăng nhập và mật khẩu đúng, quản trị hệ thống sẽ thấy yêu cầu này. Sau khi được duyệt, đăng nhập lại trên chính
                máy và mạng này. Đổi mạng (Wi-Fi khác, 4G) thì địa chỉ đổi, phải gửi lại.
              </div>
            </>
          }
        />
      ) : (
        <Form<RequestValues>
          form={form}
          // Tên biểu mẫu làm tiền tố id các ô: trang đăng nhập phía sau cũng có ô userName, password.
          name="remoteAccess"
          layout="vertical"
          requiredMark={false}
          initialValues={{ userName: initialUserName, password: initialPassword, reason: '' }}
          onFinish={(values) => {
            setProblem(null)
            submit.mutate(values)
          }}
        >
          <Typography.Paragraph type="secondary">
            Phần mềm gửi địa chỉ máy bạn đang dùng tới quản trị hệ thống. Khi được duyệt, tài khoản của bạn dùng được trên máy này trong
            thời hạn quản trị cho phép.
          </Typography.Paragraph>
          <Form.Item label="Tên đăng nhập" name="userName" rules={[{ required: true, message: 'Vui lòng nhập tên đăng nhập.' }]}>
            <Input autoComplete="username" />
          </Form.Item>
          <Form.Item label="Mật khẩu" name="password" rules={[{ required: true, message: 'Vui lòng nhập mật khẩu.' }]}>
            <Input.Password autoComplete="current-password" />
          </Form.Item>
          <Form.Item
            label="Lý do cần dùng từ ngoài"
            name="reason"
            rules={[{ required: true, whitespace: true, message: 'Vui lòng ghi lý do.' }]}
          >
            <Input.TextArea rows={3} maxLength={300} showCount placeholder="Ví dụ: trực từ xa tối nay, đi công tác đến hết tuần" />
          </Form.Item>
          {problem && <Alert type="error" showIcon title={problem} role="alert" />}
        </Form>
      )}
    </Modal>
  )
}
