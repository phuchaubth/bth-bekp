import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, DatePicker, Flex, InputNumber, Switch, Typography } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { brandingKeys } from '../../../api/branding'
import { festiveSettingsApi, settingsKeys, useFestiveSettings, type FestiveOccasion, type FestiveSettings } from '../../../api/settings'
import { errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'
import { FestiveBanner } from '../../festive/FestiveDecor'
import { setFestivePreview, useFestivePreview } from '../../festive/festivePreview'

const day = (value: string) => dayjs(value).format('DD/MM/YYYY')

function FestiveForm({ data }: { data: FestiveSettings }) {
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [draft, setDraft] = useState(data)
  const preview = useFestivePreview()
  const save = useMutation({
    mutationFn: () =>
      festiveSettingsApi.update({
        enabled: draft.enabled,
        foundingDate: draft.foundingDate,
        occasions: draft.occasions.map(({ code, enabled, daysBefore, daysAfter }) => ({ code, enabled, daysBefore, daysAfter })),
      }),
    onSuccess: (saved) => {
      setDraft(saved)
      setFestivePreview(null)
      queryClient.setQueryData(settingsKeys.festive, saved)
      void queryClient.invalidateQueries({ queryKey: brandingKeys.festive })
      message.success(saved.enabled ? 'Đã lưu. Đến dịp, giao diện tự đổi.' : 'Đã lưu. Giao diện theo dịp lễ đang tắt.')
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const change = (code: string, patch: Partial<FestiveOccasion>) =>
    setDraft((d) => ({ ...d, occasions: d.occasions.map((o) => (o.code === code ? { ...o, ...patch } : o)) }))

  return (
    <Flex vertical gap={12}>
      <Flex align="center" gap={12}>
        <Switch checked={draft.enabled} aria-label="Tự đổi giao diện theo dịp lễ" onChange={(enabled) => setDraft((d) => ({ ...d, enabled }))} />
        <Typography.Text strong>Tự đổi giao diện theo dịp lễ</Typography.Text>
      </Flex>
      <Typography.Text type="secondary">
        Đến dịp thì menu, trang Tổng quan và trang đăng nhập đổi màu, thêm hình; hết dịp tự về như thường. Màn hình ký, kiosk, phiếu in và màu
        cảnh báo không đổi. Tết Nguyên đán, Trung thu tự tính theo âm lịch.
      </Typography.Text>
      <Flex align="center" gap={8} wrap>
        <span>Ngày thành lập bệnh viện</span>
        <DatePicker
          aria-label="Ngày thành lập bệnh viện"
          format="DD/MM/YYYY"
          value={draft.foundingDate ? dayjs(draft.foundingDate) : null}
          maxDate={dayjs()}
          onChange={(value) => setDraft((d) => ({ ...d, foundingDate: value ? value.format('YYYY-MM-DD') : null }))}
        />
      </Flex>
      {preview && (
        <Flex vertical gap={8}>
          <FestiveBanner />
          <Button size="small" onClick={() => setFestivePreview(null)} style={{ alignSelf: 'flex-start' }}>
            Thôi xem thử
          </Button>
        </Flex>
      )}
      {draft.occasions.map((o) => (
        <Flex key={o.code} align="center" gap={8} wrap style={{ borderTop: '1px solid #e1e6ec', paddingTop: 10 }}>
          <Switch size="small" checked={o.enabled} aria-label={o.name} onChange={(enabled) => change(o.code, { enabled })} />
          <span style={{ flex: '1 1 200px', minWidth: 0 }}>
            <span style={{ display: 'block' }}>{o.name}</span>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {o.date && o.from && o.to ? `Ngày ${day(o.date)}, đổi từ ${day(o.from)} đến ${day(o.to)}` : 'Chưa có ngày: nhập ngày thành lập ở trên'}
            </Typography.Text>
          </span>
          <Flex align="center" gap={6}>
            <span>Trước</span>
            <InputNumber
              size="small"
              min={0}
              max={30}
              precision={0}
              style={{ width: 58 }}
              value={o.daysBefore}
              aria-label={`${o.name}: số ngày trước`}
              onChange={(value) => change(o.code, { daysBefore: value ?? 0 })}
            />
            <span>Sau</span>
            <InputNumber
              size="small"
              min={0}
              max={30}
              precision={0}
              style={{ width: 58 }}
              value={o.daysAfter}
              aria-label={`${o.name}: số ngày sau`}
              onChange={(value) => change(o.code, { daysAfter: value ?? 0 })}
            />
            <Button size="small" aria-label={`Xem thử ${o.name}`} type={preview === o.code ? 'primary' : 'default'} onClick={() => setFestivePreview(o.code)}>
              Xem thử
            </Button>
          </Flex>
        </Flex>
      ))}
      <Button type="primary" loading={save.isPending} onClick={() => save.mutate()} style={{ alignSelf: 'flex-start' }}>
        Lưu giao diện dịp lễ
      </Button>
      <Typography.Text type="secondary">
        Trước, Sau: số ngày đổi giao diện trước và sau ngày chính. Xem thử chỉ đổi trên máy này.
        {data.updatedAtUtc ? ` Đổi lần cuối ${formatDateTime(data.updatedAtUtc)}.` : ''}
      </Typography.Text>
    </Flex>
  )
}

/** Giao diện theo dịp lễ, kỷ niệm (quyết định 159). Mặc định tắt. */
export function FestiveSettingsCard() {
  const settings = useFestiveSettings()
  return (
    <Card title="Giao diện theo dịp lễ, kỷ niệm" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {settings.data && <FestiveForm data={settings.data} />}
    </Card>
  )
}
