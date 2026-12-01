import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Form, Input, Switch, Tag, Typography } from 'antd'
import { useState } from 'react'
import { networkAccessApi, settingsKeys, useNetworkAccessSettings, type NetworkAccessInput, type NetworkAccessSettings } from '../../../api/settings'
import { applyServerFieldErrors, errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'

interface NetworkAccessForm {
  enabled: boolean
  /** Các dải, mỗi dòng một dải. */
  networks: string
}

/** Địa chỉ máy chủ tự gọi chính nó: IIS chưa chuyển địa chỉ máy người dùng tới phần mềm. */
const isLoopback = (address: string | null) => address !== null && (address === '::1' || address.startsWith('127.'))

const toInput = (values: NetworkAccessForm): NetworkAccessInput => ({
  enabled: values.enabled,
  networks: values.networks.split(/\r?\n/),
})

/**
 * Truy cập từ ngoài bệnh viện (quyết định 80): quản trị nhập các dải địa chỉ mạng của bệnh viện và bật giới hạn. Khi bật, tài khoản không
 * có quyền dùng từ ngoài chỉ dùng được trên máy có địa chỉ trong các dải đó. Thẻ hiện địa chỉ máy đang mở trang (máy chủ thấy) để
 * kiểm tra IIS đã chuyển đúng địa chỉ máy người dùng; máy chủ chỉ cho bật trên máy thuộc các dải vừa nhập.
 */
export function NetworkAccessCard() {
  const settings = useNetworkAccessSettings()
  return (
    <Card title="Truy cập từ ngoài bệnh viện" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {settings.data && <NetworkAccessEditor key={settings.data.updatedAtUtc ?? 'new'} data={settings.data} />}
    </Card>
  )
}

function NetworkAccessEditor({ data }: { data: NetworkAccessSettings }) {
  const [form] = Form.useForm<NetworkAccessForm>()
  const queryClient = useQueryClient()
  const { message, modal } = App.useApp()
  const [problem, setProblem] = useState<string | null>(null)

  const save = useMutation({
    mutationFn: (values: NetworkAccessForm) => networkAccessApi.update(toInput(values)),
    onSuccess: (saved) => {
      queryClient.setQueryData(settingsKeys.networkAccess, saved)
      setProblem(null)
      message.success(
        saved.enabled
          ? 'Đã lưu: tài khoản không có quyền dùng từ ngoài chỉ dùng được trong mạng bệnh viện.'
          : 'Đã lưu: không giới hạn, mọi tài khoản dùng được từ bất cứ đâu.',
      )
    },
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) {
        setProblem(errorMessage(error))
      }
    },
  })

  const submit = (values: NetworkAccessForm) => {
    setProblem(null)
    if (values.enabled && !data.enabled) {
      modal.confirm({
        title: 'Bật giới hạn truy cập theo mạng?',
        content:
          'Ngay sau khi lưu, tài khoản không có quyền dùng từ ngoài đang mở phần mềm ở ngoài các dải này sẽ bị đăng xuất và không đăng nhập lại được từ ngoài.',
        okText: 'Bật giới hạn',
        cancelText: 'Hủy',
        onOk: () => save.mutateAsync(values).catch(() => undefined),
      })
      return
    }
    save.mutate(values)
  }

  return (
    <Flex vertical gap={12}>
      <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
        Bật giới hạn thì tài khoản chỉ dùng được trên máy tính, điện thoại kết nối <strong>mạng của bệnh viện</strong> (các dải địa chỉ dưới
        đây). Người cần dùng từ ngoài (lãnh đạo, quản lý theo dõi, giám sát) được gán thêm vai trò <strong>Truy cập từ ngoài bệnh viện</strong>{' '}
        ở Quản trị → Người dùng. Người bệnh ký qua mã QR trên điện thoại riêng không bị giới hạn.
      </Typography.Paragraph>
      <Flex align="center" gap={8} wrap>
        <Typography.Text>Máy bạn đang dùng:</Typography.Text>
        <Typography.Text strong>{data.clientAddress ?? 'không rõ'}</Typography.Text>
        {data.networks.length > 0 &&
          (data.clientInside ? <Tag color="green">Trong mạng bệnh viện</Tag> : <Tag color="orange">Ngoài các dải đã lưu</Tag>)}
      </Flex>
      {isLoopback(data.clientAddress) && (
        <Alert
          type="warning"
          showIcon
          title="Máy chủ đang thấy địa chỉ của chính nó."
          description="Mở trang này từ một máy tính khác trong bệnh viện. Nếu vẫn thấy 127.0.0.1 hoặc ::1 thì IIS chưa chuyển địa chỉ máy người dùng tới phần mềm (tài liệu triển khai, mục 5.26) và chưa bật được giới hạn."
        />
      )}
      <Form<NetworkAccessForm>
        form={form}
        layout="vertical"
        initialValues={{ enabled: data.enabled, networks: data.networks.join('\n') }}
        onFinish={submit}
        onValuesChange={() => setProblem(null)}
      >
        <Flex align="center" gap={12} style={{ marginBottom: 16 }}>
          <Form.Item name="enabled" valuePropName="checked" noStyle>
            <Switch aria-label="Chỉ cho dùng trong mạng bệnh viện" />
          </Form.Item>
          <Typography.Text strong>Chỉ cho dùng trong mạng bệnh viện (trừ tài khoản được dùng từ ngoài)</Typography.Text>
        </Flex>
        <Form.Item
          label="Dải địa chỉ mạng của bệnh viện"
          name="networks"
          extra="Mỗi dòng một dải: 192.168.0.0/16 (cả dải 192.168.x.x), 10.10.5.0/24, hoặc một máy 10.10.5.7. Gồm cả mạng Wi-Fi nội bộ, kiosk, màn hình theo dõi."
        >
          <Input.TextArea rows={4} placeholder={'192.168.0.0/16\n10.10.0.0/16'} spellCheck={false} />
        </Form.Item>
        {problem && <Alert type="error" showIcon title={problem} style={{ marginBottom: 16 }} />}
        <Flex justify="space-between" align="center" wrap gap={8}>
          <Typography.Text type="secondary">
            {data.enabled ? 'Đang giới hạn' : 'Chưa giới hạn: mọi tài khoản dùng được từ bất cứ đâu'}
            {data.updatedAtUtc ? ` · lưu lần cuối ${formatDateTime(data.updatedAtUtc)}${data.updatedBy ? ` bởi ${data.updatedBy}` : ''}` : ''}.
          </Typography.Text>
          <Button type="primary" htmlType="submit" loading={save.isPending}>
            Lưu cấu hình truy cập
          </Button>
        </Flex>
      </Form>
    </Flex>
  )
}
