import { LockOutlined, UserOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Flex, Form, Input, Typography } from 'antd'
import { useState } from 'react'
import { Navigate, useNavigate, useSearchParams } from 'react-router'
import { ApiError } from '../api/http'
import { useMaintenanceState } from '../api/maintenanceStore'
import { OUTSIDE_NETWORK_ERROR_CODE, useNetworkAccessNotice } from '../api/networkAccessStore'
import { APP_NAME, APP_NAME_EN, APP_TAGLINE } from '../app/product'
import { BRAND } from '../app/theme'
import { useAuth } from '../auth/authContext'
import { BrandMark } from '../components/layout/BrandMark'
import { FullPageSpinner } from '../auth/guards'
import { RemoteAccessRequestModal } from './RemoteAccessRequestModal'
import { FestiveFall } from '../features/festive/FestiveDecor'
import { useFestive } from '../features/festive/festivePreview'
import { festiveBackground } from '../features/festive/festiveThemes'
import { safeRedirectPath } from '../auth/paths'
import { errorMessage } from '../utils/formErrors'

interface LoginValues {
  userName: string
  password: string
}

export function LoginPage() {
  const { status, user, login } = useAuth()
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const redirect = safeRedirectPath(searchParams.get('redirect'))
  // Đang bảo trì (quyết định 53): trang này chỉ hiện khi đã chọn "Đăng nhập bằng tài khoản quản trị".
  const { notice } = useMaintenanceState()
  // Ngoài mạng bệnh viện (quyết định 80): lý do phiên vừa đóng hoặc lần đăng nhập vừa bị từ chối.
  const outsideNotice = useNetworkAccessNotice()
  const festive = useFestive()
  const [form] = Form.useForm<LoginValues>()
  const [requesting, setRequesting] = useState(false)

  if (status === 'loading') {
    return <FullPageSpinner />
  }

  if (status === 'authenticated' && user) {
    return <Navigate to={redirect} replace />
  }

  const onFinish = async (values: LoginValues) => {
    setSubmitting(true)
    setError(null)
    try {
      await login(values.userName, values.password)
      navigate(redirect, { replace: true })
    } catch (e) {
      // Bị chặn vì ở ngoài mạng bệnh viện: lý do đã hiện ở khung cảnh báo phía trên, không lặp lại.
      setError(e instanceof ApiError && e.code === OUTSIDE_NETWORK_ERROR_CODE ? null : errorMessage(e))
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <Flex
      align="center"
      justify="center"
      // Cùng màu xanh ngọc của giao diện chính (nền đậm dần về màu chủ đạo).
      style={{
        position: 'relative',
        minHeight: '100vh',
        padding: 16,
        background: festive ? festiveBackground(festive.theme) : `linear-gradient(135deg, #073b37 0%, ${BRAND} 100%)`,
      }}
    >
      {festive && <FestiveFall theme={festive.theme} />}
      <Card style={{ position: 'relative', width: '100%', maxWidth: 400 }}>
        <Flex vertical align="center" gap={4} style={{ marginBottom: 24 }}>
          <BrandMark size={48} />
          <Typography.Title level={3} style={{ margin: '8px 0 0', textAlign: 'center' }}>
            {APP_NAME}
          </Typography.Title>
          <Typography.Text type="secondary" style={{ textAlign: 'center' }}>
            {APP_NAME_EN}
          </Typography.Text>
          {/* Quyết định 121: tên đầy đủ in hoa bằng CSS (trình đọc màn hình đọc chữ thường). */}
          <Typography.Text strong style={{ textAlign: 'center', fontSize: 12, letterSpacing: 0.3, textTransform: 'uppercase', color: BRAND }}>
            {APP_TAGLINE}
          </Typography.Text>
          {festive && (
            <Typography.Text strong style={{ marginTop: 12, textAlign: 'center', color: festive.theme.sidebar }}>
              {festive.greeting}
            </Typography.Text>
          )}
          <Typography.Text type="secondary" style={{ marginTop: 12 }}>
            Đăng nhập bằng tài khoản được cấp
          </Typography.Text>
        </Flex>

        {notice?.kind === 'maintenance' && (
          <Alert
            type="warning"
            showIcon
            title="Hệ thống đang bảo trì."
            description="Trong lúc bảo trì chỉ tài khoản có quyền bảo trì hệ thống đăng nhập được."
            style={{ marginBottom: 16 }}
          />
        )}
        {outsideNotice && (
          <Alert
            type="warning"
            showIcon
            title="Đang ở ngoài mạng của bệnh viện"
            description={
              <Flex vertical gap={8} align="flex-start">
                <span>{outsideNotice}</span>
                <span>Cần dùng từ ngoài: gửi yêu cầu để quản trị hệ thống duyệt cho máy này.</span>
                <Button size="small" onClick={() => setRequesting(true)}>
                  Gửi yêu cầu dùng từ ngoài
                </Button>
              </Flex>
            }
            style={{ marginBottom: 16 }}
            role="alert"
          />
        )}
        {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} role="alert" />}

        <Form<LoginValues> form={form} layout="vertical" onFinish={onFinish} requiredMark={false} disabled={submitting}>
          <Form.Item
            label="Tên đăng nhập"
            name="userName"
            rules={[{ required: true, message: 'Vui lòng nhập tên đăng nhập.' }]}
          >
            <Input prefix={<UserOutlined />} autoComplete="username" autoFocus size="large" />
          </Form.Item>
          <Form.Item label="Mật khẩu" name="password" rules={[{ required: true, message: 'Vui lòng nhập mật khẩu.' }]}>
            <Input.Password prefix={<LockOutlined />} autoComplete="current-password" size="large" />
          </Form.Item>
          <Button type="primary" htmlType="submit" block size="large" loading={submitting}>
            Đăng nhập
          </Button>
        </Form>

        <Typography.Paragraph type="secondary" style={{ marginTop: 16, marginBottom: 0, fontSize: 12, textAlign: 'center' }}>
          Hệ thống chỉ dành cho nhân viên bệnh viện. Quên mật khẩu, vui lòng liên hệ bộ phận CNTT.
        </Typography.Paragraph>
      </Card>
      {requesting && (
        <RemoteAccessRequestModal
          initialUserName={(form.getFieldValue('userName') as string | undefined) ?? ''}
          initialPassword={(form.getFieldValue('password') as string | undefined) ?? ''}
          onClose={() => setRequesting(false)}
        />
      )}
    </Flex>
  )
}
