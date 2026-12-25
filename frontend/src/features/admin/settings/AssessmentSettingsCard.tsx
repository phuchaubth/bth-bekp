import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, InputNumber, Typography } from 'antd'
import { useState } from 'react'
import {
  ASSESSMENT_INHERITANCE_DAYS_MAX,
  PEDIATRIC_MONTHS_MAX,
  PEDIATRIC_MONTHS_MIN,
  assessmentSettingsApi,
  settingsKeys,
  useAssessmentSettings,
} from '../../../api/settings'
import { errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'

/** Số tháng tuổi phân nhóm bệnh nhi và người lớn của phiếu nhận định ngoại trú (quyết định 141). */
export function AssessmentSettingsCard() {
  const settings = useAssessmentSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [draft, setDraft] = useState<number | null>()
  const saved = settings.data?.pediatricMonths
  const months = draft === undefined ? saved : draft
  const save = useMutation({
    mutationFn: (value: number) => assessmentSettingsApi.update({ pediatricMonths: value }),
    onSuccess: (result) => {
      queryClient.setQueryData(settingsKeys.assessments, result)
      setDraft(undefined)
      message.success(`Đã lưu: dưới ${result.pediatricMonths} tháng là bệnh nhi.`)
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  return (
    <Card title="Phiếu nhận định ngoại trú: nhóm bệnh nhi" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {settings.data && (
        <Flex vertical gap={12}>
          <Typography.Paragraph style={{ marginBottom: 0 }}>
            Phần mềm đếm số tháng từ tháng sinh đến tháng lập phiếu (không xét ngày). Nhỏ hơn số tháng đặt ở đây thì sàng lọc dinh
            dưỡng theo thang <strong>bệnh nhi (PNST)</strong>, còn lại theo thang <strong>người lớn</strong>.
          </Typography.Paragraph>
          <Flex align="center" gap={8} wrap>
            <Typography.Text>Bệnh nhi khi nhỏ hơn</Typography.Text>
            <InputNumber
              min={PEDIATRIC_MONTHS_MIN}
              max={PEDIATRIC_MONTHS_MAX}
              precision={0}
              value={months}
              onChange={(value) => setDraft(typeof value === 'number' ? value : null)}
              aria-label="Số tháng tuổi phân nhóm bệnh nhi"
              style={{ width: 120 }}
            />
            <Typography.Text>tháng</Typography.Text>
            <Button
              type="primary"
              loading={save.isPending}
              disabled={typeof months !== 'number' || months === saved}
              onClick={() => typeof months === 'number' && save.mutate(months)}
            >
              Lưu
            </Button>
          </Flex>
          <Typography.Text type="secondary">
            Mặc định 192 tháng (16 tuổi), đặt được từ {PEDIATRIC_MONTHS_MIN} đến {PEDIATRIC_MONTHS_MAX}. Áp dụng cho phiếu mới và phiếu
            nháp; phiếu đã ký giữ nguyên.{typeof months === 'number' && ` Phiếu ghi "bệnh nhi < ${Math.floor((months - 1) / 12) + 1} tuổi".`}{' '}
            {settings.data.updatedAtUtc ? `Đổi lần cuối ${formatDateTime(settings.data.updatedAtUtc)}.` : ''}
          </Typography.Text>
        </Flex>
      )}
    </Card>
  )
}

/** Số ngày kế thừa phiếu nhận định lần trước (quyết định 147). */
export function AssessmentInheritanceCard() {
  const settings = useAssessmentSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [draft, setDraft] = useState<number | null>()
  const saved = settings.data?.inheritanceDays
  const days = draft === undefined ? saved : draft
  const save = useMutation({
    mutationFn: (value: { pediatricMonths: number; inheritanceDays: number }) => assessmentSettingsApi.update(value),
    onSuccess: (result) => {
      queryClient.setQueryData(settingsKeys.assessments, result)
      setDraft(undefined)
      message.success(
        result.inheritanceDays === 0 ? 'Đã lưu: không kế thừa phiếu lần trước.' : `Đã lưu: kế thừa phiếu trong ${result.inheritanceDays} ngày.`,
      )
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  return (
    <Card title="Phiếu nhận định ngoại trú: kế thừa phiếu lần trước" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {settings.data && (
        <Flex vertical gap={12}>
          <Typography.Paragraph style={{ marginBottom: 0 }}>
            Phiếu mới điền sẵn dị ứng, trở ngại chăm sóc, tình trạng sinh sống, chiều cao theo phiếu đã hoàn tất gần nhất, nếu phiếu đó
            còn trong số ngày đặt ở đây. <strong>Dị ứng “Có” luôn được kế thừa</strong>. Bệnh nhi không kế thừa chiều cao, phải đo lại.
          </Typography.Paragraph>
          <Flex align="center" gap={8} wrap>
            <Typography.Text>Kế thừa phiếu trong</Typography.Text>
            <InputNumber
              min={0}
              max={ASSESSMENT_INHERITANCE_DAYS_MAX}
              precision={0}
              value={days}
              onChange={(value) => setDraft(typeof value === 'number' ? value : null)}
              aria-label="Số ngày kế thừa phiếu nhận định"
              style={{ width: 120 }}
            />
            <Typography.Text>ngày</Typography.Text>
            <Button
              type="primary"
              loading={save.isPending}
              disabled={typeof days !== 'number' || days === saved}
              onClick={() =>
                typeof days === 'number' && save.mutate({ pediatricMonths: settings.data.pediatricMonths, inheritanceDays: days })
              }
            >
              Lưu
            </Button>
          </Flex>
          <Typography.Text type="secondary">
            Mặc định 365 ngày, đặt được từ 0 đến {ASSESSMENT_INHERITANCE_DAYS_MAX}; 0 là không kế thừa. Áp dụng cho phiếu lập mới.
          </Typography.Text>
        </Flex>
      )}
    </Card>
  )
}
