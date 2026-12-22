import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Card, Flex, Switch, Typography } from 'antd'
import { dictationFeatureKey } from '../../../api/features'
import { dictationSettingsApi, settingsKeys, useDictationSettings } from '../../../api/settings'
import { errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'

/**
 * Bật/tắt nhập liệu bằng giọng nói tiếng Việt (quyết định 136). Mặc định tắt: trình duyệt nhận giọng nói bằng dịch vụ của hãng
 * trình duyệt nên âm thanh có thể đi ra ngoài bệnh viện; bệnh viện đồng ý thì quản trị mới bật.
 */
export function DictationSettingsCard() {
  const settings = useDictationSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (enabled: boolean) => dictationSettingsApi.update(enabled),
    onSuccess: (saved) => {
      queryClient.setQueryData(settingsKeys.dictation, saved)
      queryClient.setQueryData(dictationFeatureKey, { enabled: saved.enabled })
      message.success(saved.enabled ? 'Đã bật nhập liệu bằng giọng nói.' : 'Đã tắt nhập liệu bằng giọng nói.')
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const data = settings.data

  return (
    <Card title="Nhập liệu bằng giọng nói (tiếng Việt)" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {data && (
        <Flex vertical gap={12}>
          <Flex align="center" gap={12}>
            <Switch
              checked={data.enabled}
              loading={save.isPending}
              aria-label="Cho nhập liệu bằng giọng nói"
              onChange={(checked) => save.mutate(checked)}
            />
            <Typography.Text strong>Cho nhập liệu bằng giọng nói</Typography.Text>
          </Flex>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
            Khi bật, nhân viên đặt con trỏ vào một ô nhập chữ sẽ thấy nút micro ở góc dưới bên phải: bấm rồi đọc tiếng Việt, chữ được điền
            vào ô. Phần mềm tự kiểm tra từng máy: không có micro, micro bị chặn hoặc trình duyệt không hỗ trợ thì nút bị khóa kèm lý do.
            Máy đang mở phần mềm thấy thay đổi sau khi tải lại trang.
          </Typography.Paragraph>
          <Alert
            type="warning"
            showIcon
            title="Âm thanh do trình duyệt nhận dạng, có thể đi qua dịch vụ của hãng trình duyệt (Google, Apple, Microsoft)."
            description="Phần mềm không ghi âm và không gửi âm thanh về máy chủ bệnh viện, nhưng lời đọc có thể chứa thông tin người bệnh. Chỉ bật khi bệnh viện đã đồng ý. Máy trạm cần Internet để nhận giọng nói."
          />
          <Typography.Text type="secondary">
            {data.updatedAtUtc ? `Đổi lần cuối ${formatDateTime(data.updatedAtUtc)}.` : 'Chưa bật lần nào.'} Mọi thay đổi được ghi nhật ký hệ
            thống.
          </Typography.Text>
        </Flex>
      )}
    </Card>
  )
}
