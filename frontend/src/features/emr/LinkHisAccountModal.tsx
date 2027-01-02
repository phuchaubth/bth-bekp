import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Form, Input, Modal, Typography } from 'antd'
import { useState } from 'react'
import { emrApi, emrKeys, type EmrTarget } from '../../api/emr'
import { ApiError } from '../../api/http'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'

interface LinkValues {
  username: string
  password: string
}

/**
 * Liên kết tài khoản HIS của người đang dùng (quyết định 196): mật khẩu gửi đi một lần để HIS xác nhận, phần mềm chỉ giữ mã và tên
 * nhân viên HIS trả về. Mật khẩu chỉ nằm trong hộp này, đóng hộp là mất.
 */
export function LinkHisAccountModal({ target, onClose }: { target: EmrTarget | null; onClose: () => void }) {
  const [form] = Form.useForm<LinkValues>()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  // Lỗi đứng yên trong hộp cho tới lần bấm sau: câu báo có lý do để đọc hoặc chép gửi phòng CNTT.
  const [problem, setProblem] = useState<string | null>(null)
  const link = useMutation({
    mutationFn: (values: LinkValues) => emrApi.link(values.username.trim(), values.password),
    onMutate: () => setProblem(null),
    onSuccess: (account) => {
      queryClient.setQueryData(emrKeys.account, account)
      void queryClient.invalidateQueries({ queryKey: emrKeys.all })
      message.success(`Đã liên kết tài khoản HIS${account.employeeName ? ` của ${account.employeeName}` : ''}.`)
      onClose()
    },
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) {
        setProblem(
          error instanceof ApiError && error.status === 429 ? 'Đã thử nhiều lần. Chờ khoảng một phút rồi thử lại.' : errorMessage(error),
        )
      }
    },
  })

  return (
    <Modal
      open
      title="Liên kết tài khoản HIS"
      okText="Liên kết"
      cancelText="Hủy"
      onOk={() => form.submit()}
      onCancel={onClose}
      confirmLoading={link.isPending}
      mask={{ closable: false }}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">
        Chỉ làm một lần. Mật khẩu chỉ dùng lần này để HIS kiểm tra tài khoản; phần mềm chỉ lưu mã và tên nhân viên, không lưu mật khẩu. Phiếu
        bạn ký mà phần mềm tự gửi, hoặc phiếu bạn bấm gửi, sẽ đứng tên bạn trên HIS.
      </Typography.Paragraph>
      {target === 'Simulated' && (
        <Alert
          type="warning"
          showIcon
          title="Đang dùng HIS giả lập: nhập tên và mật khẩu bất kỳ, đừng nhập mật khẩu HIS thật."
          style={{ marginBottom: 16 }}
        />
      )}
      {problem && <Alert type="error" showIcon title={problem} style={{ marginBottom: 16 }} />}
      <Form<LinkValues> form={form} layout="vertical" requiredMark={false} disabled={link.isPending} onFinish={(values) => link.mutate(values)}>
        <Form.Item name="username" label="Tài khoản HIS" rules={[{ required: true, whitespace: true, message: 'Nhập tài khoản HIS.' }]}>
          <Input maxLength={100} autoComplete="off" spellCheck={false} />
        </Form.Item>
        <Form.Item name="password" label="Mật khẩu HIS" rules={[{ required: true, message: 'Nhập mật khẩu HIS.' }]}>
          <Input.Password maxLength={200} autoComplete="off" />
        </Form.Item>
      </Form>
    </Modal>
  )
}
