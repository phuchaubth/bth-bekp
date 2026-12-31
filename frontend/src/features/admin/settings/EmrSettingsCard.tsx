import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Card, Flex, Switch, Typography } from 'antd'
import { emrKeys } from '../../../api/emr'
import { emrSettingsApi, settingsKeys, useEmrSettings } from '../../../api/settings'
import { errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'
import { emrTargetLabels } from '../../emr/emrAccess'

/** Bật/tắt đẩy PDF phiếu đã ký lên HIS (quyết định 196). Mặc định tắt; máy chủ chưa cấu hình HIS thì không bật được. */
export function EmrSettingsCard() {
  const settings = useEmrSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (enabled: boolean) => emrSettingsApi.update(enabled),
    onSuccess: (saved) => {
      queryClient.setQueryData(settingsKeys.emr, saved)
      void queryClient.invalidateQueries({ queryKey: emrKeys.forms })
      message.success(saved.enabled ? 'Đã bật đẩy PDF lên HIS.' : 'Đã tắt đẩy PDF lên HIS.')
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const data = settings.data

  return (
    <Card title="Đẩy PDF phiếu đã ký lên HIS" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {data && (
        <Flex vertical gap={12}>
          <Flex align="center" gap={12}>
            <Switch
              checked={data.enabled}
              disabled={!data.target && !data.enabled}
              loading={save.isPending}
              aria-label="Cho đẩy PDF lên HIS"
              onChange={(checked) => save.mutate(checked)}
            />
            <Typography.Text strong>Cho đẩy PDF lên HIS</Typography.Text>
          </Flex>
          <Typography.Text>
            {data.target ? `Đang nối: ${emrTargetLabels[data.target]}.` : 'Máy chủ chưa cấu hình HIS để đẩy PDF nên chưa bật được.'}
          </Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
            Khi bật, nhân viên có quyền “Đẩy PDF phiếu đã ký lên HIS” gửi được PDF phiếu đăng ký khám, phiếu nhận định ban đầu vào hồ sơ ngoại
            trú và giấy cam kết nhập viện vào bệnh án nội trú trên HIS. Trước đó cần chọn nơi lưu cho từng mẫu ở trang Mẫu phiếu. File đã lên
            HIS không gỡ được từ phần mềm này.
          </Typography.Paragraph>
          <Typography.Text type="secondary">
            {data.updatedAtUtc ? `Đổi lần cuối ${formatDateTime(data.updatedAtUtc)}.` : 'Chưa bật lần nào.'} Mọi thay đổi được ghi nhật ký hệ
            thống.
          </Typography.Text>
        </Flex>
      )}
    </Card>
  )
}
