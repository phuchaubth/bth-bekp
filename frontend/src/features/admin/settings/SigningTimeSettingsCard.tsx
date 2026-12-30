import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, InputNumber, Segmented, Typography } from 'antd'
import { useState } from 'react'
import { SIGNING_TIME_MAX_MINUTES, settingsKeys, signingTimeSettingsApi, useSigningTimeSettings, type SigningOrderMode, type SigningTimeSettings } from '../../../api/settings'
import { errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'

type OrderRule = 'registrationBeforeReception' | 'nurseBeforeExamination' | 'doctorBeforeExamination'

const ORDER_RULES: [OrderRule, string][] = [
  ['registrationBeforeReception', 'Người bệnh ký phiếu đăng ký khám bệnh trước giờ tiếp nhận'],
  ['nurseBeforeExamination', 'Điều dưỡng ký phiếu nhận định trước giờ khám và trước phiếu của bác sĩ'],
  ['doctorBeforeExamination', 'Bác sĩ ký phiếu nhận định trước giờ khám'],
]

const ORDER_MODES: { value: SigningOrderMode; label: string }[] = [
  { value: 'Off', label: 'Tắt' },
  { value: 'Warn', label: 'Cảnh báo' },
  { value: 'Block', label: 'Chặn' },
]

/** Hạn ký của nhân viên và thời gian lùi khi đề xuất giờ ký (quyết định 178), thứ tự thời gian các phiếu ngoại trú (quyết định 185, 186). Có hiệu lực ngay sau khi lưu; 0 là không giới hạn. */
export function SigningTimeSettingsCard() {
  const settings = useSigningTimeSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [draft, setDraft] = useState<{ limitMinutes?: number | null; backdateMinutes?: number | null } & Partial<Pick<SigningTimeSettings, OrderRule>>>({})
  const saved = settings.data
  const limitMinutes = draft.limitMinutes !== undefined ? draft.limitMinutes : (saved?.limitMinutes ?? 0)
  const backdateMinutes = draft.backdateMinutes !== undefined ? draft.backdateMinutes : (saved?.backdateMinutes ?? 0)
  const save = useMutation({
    mutationFn: signingTimeSettingsApi.update,
    onSuccess: (result) => {
      queryClient.setQueryData(settingsKeys.signingTimes, result)
      setDraft({})
      message.success(
        result.limitMinutes > 0 ? `Đã lưu: quá ${result.limitMinutes} phút từ lúc tiếp nhận thì phải duyệt mới ký được.` : 'Đã lưu: không giới hạn thời gian ký.',
      )
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const rule = (key: OrderRule) => draft[key] ?? saved?.[key] ?? 'Off'
  const orderChanged = ORDER_RULES.some(([key]) => rule(key) !== (saved?.[key] ?? 'Off'))
  const anyBlock = ORDER_RULES.some(([key]) => rule(key) === 'Block')
  const changed = orderChanged || limitMinutes !== saved?.limitMinutes || backdateMinutes !== saved?.backdateMinutes

  return (
    <Card title="Thời gian ký của nhân viên" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {saved && (
        <Flex vertical gap={12}>
          <div>
            <Typography.Text>Không được ký khi quá số phút này kể từ lúc tiếp nhận (0 là không giới hạn)</Typography.Text>
            <InputNumber
              min={0}
              max={SIGNING_TIME_MAX_MINUTES}
              precision={0}
              value={limitMinutes}
              onChange={(value) => setDraft((d) => ({ ...d, limitMinutes: value }))}
              suffix="phút"
              aria-label="Hạn ký (phút)"
              style={{ width: 180, display: 'flex', marginTop: 4 }}
            />
          </div>
          <div>
            <Typography.Text>Giờ ký đề xuất được lùi tối đa (0 là không giới hạn)</Typography.Text>
            <InputNumber
              min={0}
              max={SIGNING_TIME_MAX_MINUTES}
              precision={0}
              value={backdateMinutes}
              onChange={(value) => setDraft((d) => ({ ...d, backdateMinutes: value }))}
              suffix="phút"
              aria-label="Thời gian lùi tối đa (phút)"
              style={{ width: 180, display: 'flex', marginTop: 4 }}
            />
          </div>
          <Flex vertical gap={12}>
            <Typography.Text strong>Ký sai thứ tự thời gian</Typography.Text>
            {ORDER_RULES.map(([key, label]) => (
              <Flex key={key} vertical gap={4} align="flex-start">
                <Typography.Text>{label}</Typography.Text>
                <Segmented<SigningOrderMode>
                  aria-label={label}
                  options={ORDER_MODES}
                  value={rule(key)}
                  onChange={(mode) => setDraft((d) => ({ ...d, [key]: mode }))}
                />
              </Flex>
            ))}
            <Typography.Text type="secondary">
              Cảnh báo: người ký xác nhận chịu trách nhiệm thì ký được. Chặn: phải được duyệt thời gian ký mới ký được. Giờ khám lấy từ
              HIS; HIS lỗi hoặc chưa cấu hình câu truy vấn giờ khám thì không xét giờ khám.
            </Typography.Text>
          </Flex>
          {(!!limitMinutes || anyBlock) && (
            <Alert
              type="warning"
              showIcon
              title="Cấp quyền trước khi áp dụng"
              description="Quá hạn hoặc bị chặn thì nhân viên phải đề xuất, Trưởng khoa rồi Phòng KHTH duyệt mới ký được. Vai trò chưa có quyền “Đề xuất thời gian ký” (Quản trị → Vai trò và quyền) thì không đề xuất được."
            />
          )}
          <div>
            <Button
              type="primary"
              loading={save.isPending}
              disabled={!changed || limitMinutes === null || backdateMinutes === null}
              onClick={() =>
                save.mutate({
                  limitMinutes: limitMinutes ?? 0,
                  backdateMinutes: backdateMinutes ?? 0,
                  registrationBeforeReception: rule('registrationBeforeReception'),
                  nurseBeforeExamination: rule('nurseBeforeExamination'),
                  doctorBeforeExamination: rule('doctorBeforeExamination'),
                })
              }
            >
              Lưu
            </Button>
          </div>
          <Typography.Text type="secondary">
            Áp dụng cho chữ ký nhân viên trên phiếu đăng ký khám bệnh, phiếu người bệnh ký khác và phiếu nhận định ban đầu; phiếu không
            gắn lượt tiếp nhận thì tính từ lúc lập phiếu.
            {saved.updatedAtUtc ? ` Đổi lần cuối ${formatDateTime(saved.updatedAtUtc)}.` : ''}
          </Typography.Text>
        </Flex>
      )}
    </Card>
  )
}
