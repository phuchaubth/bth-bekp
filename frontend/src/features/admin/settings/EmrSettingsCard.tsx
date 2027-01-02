import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, DatePicker, Flex, Form, InputNumber, Select, Switch, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useEffect } from 'react'
import { emrKeys } from '../../../api/emr'
import {
  emrSettingsApi,
  settingsKeys,
  useEmrSettings,
  type EmrAutoSettings,
  type EmrPerson,
  type EmrSettings,
  type EmrSimulation,
} from '../../../api/settings'
import { applyServerFieldErrors, errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'
import { emrTargetLabels } from '../../emr/emrAccess'
import { autoStartText } from '../../emr/emrStates'

// Giới hạn của máy chủ.
const MAX_DAYS_AHEAD = 60
const MAX_WAIT_MINUTES = 1440
const MAX_ALERT_TO = 10

const DAY = 'YYYY-MM-DD'

/** Tên ô trùng khóa lỗi máy chủ trả, để lỗi hiện đúng ô. */
interface AutoValues {
  'auto.enabled': boolean
  'auto.since': Dayjs
  'auto.waitMinutes': number
  'auto.alertTo': string[]
}

const valuesOf = ({ enabled, since, waitMinutes, alertTo }: EmrAutoSettings): AutoValues => ({
  'auto.enabled': enabled,
  // Đang tự gửi thì giữ ngày đã lưu. Đang tắt mà ngày đã lưu đã qua thì không dùng lại được, bắt đầu từ hôm nay.
  'auto.since': since && (enabled || since > dayjs().format(DAY)) ? dayjs(since) : dayjs(),
  'auto.waitMinutes': waitMinutes,
  'auto.alertTo': alertTo,
})

// Chức danh đứng cuối: ô hẹp cắt bớt thì vẫn thấy ai chưa bật thông báo.
const personLabel = ({ fullName, title, receivesNotices }: EmrPerson) =>
  `${fullName}${receivesNotices ? '' : ' (chưa bật nhận thông báo)'}${title ? ` – ${title}` : ''}`

const simulations: { value: EmrSimulation; label: string }[] = [
  { value: 'Normal', label: 'Bình thường' },
  { value: 'NotResponding', label: 'HIS không trả lời' },
  { value: 'NoPermission', label: 'HIS từ chối quyền' },
  { value: 'LostReply', label: 'HIS ghi xong nhưng mất trả lời' },
]

/**
 * Bật/tắt đẩy PDF phiếu đã ký lên HIS (quyết định 196) và tự gửi phiếu ký xong (quyết định 206). Mặc định tắt; máy chủ chưa cấu hình HIS thì
 * không bật được. Công tắc chính lưu ngay, phần tự gửi lưu bằng nút Lưu.
 */
export function EmrSettingsCard() {
  const settings = useEmrSettings()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [form] = Form.useForm<AutoValues>()
  const store = (saved: EmrSettings) => {
    queryClient.setQueryData(settingsKeys.emr, saved)
    void queryClient.invalidateQueries({ queryKey: emrKeys.all })
  }
  const save = useMutation({
    mutationFn: emrSettingsApi.update,
    onSuccess: (saved, input) => {
      store(saved)
      form.setFieldsValue(valuesOf(saved.auto))
      if ('auto' in input) {
        message.success(saved.auto.enabled ? `Đã lưu: ký xong ${saved.auto.waitMinutes} phút thì tự gửi.` : 'Đã lưu: không tự gửi.')
      } else {
        message.success(saved.enabled ? 'Đã bật đẩy PDF lên HIS.' : 'Đã tắt đẩy PDF lên HIS.')
      }
    },
    onError: (error) => {
      if (!applyServerFieldErrors(form, error)) {
        message.error(errorMessage(error))
        // Có thể người khác vừa đổi cấu hình.
        void queryClient.invalidateQueries({ queryKey: settingsKeys.emr })
      }
    },
  })
  const simulate = useMutation({
    mutationFn: emrSettingsApi.simulate,
    onSuccess: (saved) => {
      store(saved)
      message.success('Đã đổi tình huống diễn thử.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const data = settings.data
  const auto = data?.auto
  // Người khác vừa đổi phần tự gửi thì các ô theo giá trị mới, để bấm Lưu không đảo lại việc họ vừa làm.
  useEffect(() => {
    if (auto) form.setFieldsValue(valuesOf(auto))
  }, [auto, form])
  const savingAuto = save.isPending && 'auto' in save.variables

  return (
    <Card title="Đẩy PDF phiếu đã ký lên HIS" loading={settings.isPending}>
      {settings.isError && <Alert type="error" showIcon title={errorMessage(settings.error)} />}
      {data && (
        <Flex vertical gap={12}>
          <Flex align="center" gap={12}>
            <Switch
              checked={data.enabled}
              disabled={!data.target && !data.enabled}
              loading={save.isPending && !savingAuto}
              aria-label="Cho đẩy PDF lên HIS"
              onChange={(checked) => save.mutate({ enabled: checked })}
            />
            <Typography.Text strong>Cho đẩy PDF lên HIS</Typography.Text>
          </Flex>
          <Typography.Text>
            {data.target ? `Đang nối: ${emrTargetLabels[data.target]}.` : 'Máy chủ chưa cấu hình HIS để đẩy PDF nên chưa bật được.'}
          </Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
            Khi bật, nhân viên có quyền “Đẩy PDF phiếu đã ký lên HIS” gửi được PDF phiếu đăng ký khám, phiếu nhận định ban đầu vào hồ sơ ngoại
            trú và giấy cam kết nhập viện vào bệnh án nội trú trên HIS. Trước đó cần chọn nơi lưu cho từng mẫu ở trang Mẫu phiếu. File đã lên
            HIS không gỡ được từ phần mềm này. Tắt công tắc này thì việc tự gửi dưới đây cũng tắt.
          </Typography.Paragraph>
          <Form<AutoValues>
            form={form}
            layout="vertical"
            disabled={!data.enabled}
            initialValues={valuesOf(data.auto)}
            // Ô không có quy tắc kiểm tra thì lỗi máy chủ trả vẫn nằm lại sau khi sửa, cả khi đã lưu xong.
            onValuesChange={() => form.setFields((Object.keys(form.getFieldsValue()) as (keyof AutoValues)[]).map((name) => ({ name, errors: [] })))}
            onFinish={(values) =>
              save.mutate({
                auto: {
                  enabled: values['auto.enabled'],
                  since: values['auto.since'].format(DAY),
                  waitMinutes: values['auto.waitMinutes'],
                  alertTo: values['auto.alertTo'],
                },
                updatedAtUtc: data.updatedAtUtc,
              })
            }
          >
            <Typography.Paragraph strong>Tự gửi phiếu ký xong</Typography.Paragraph>
            {data.target && data.auto.startsAtUtc && <Typography.Paragraph>{autoStartText(data.auto.startsAtUtc)}.</Typography.Paragraph>}
            <Typography.Paragraph type="secondary">
              Phiếu ký trước khi bật không tự gửi: gửi tay ở trang Đẩy PDF lên HIS. File đứng tên người ký phiếu trên HIS, người ký phải liên kết
              tài khoản HIS một lần ở Tài khoản của tôi. Giấy nằm trong bệnh án nội trú vẫn gửi tay. Nên thử ở hệ thống thử nghiệm trước.
            </Typography.Paragraph>
            <Form.Item name="auto.enabled" label="Tự gửi" valuePropName="checked">
              <Switch />
            </Form.Item>
            <Form.Item name="auto.since" label="Tự gửi phiếu ký từ ngày" extra={`Từ hôm nay đến ${MAX_DAYS_AHEAD} ngày tới.`}>
              <DatePicker
                format="DD/MM/YYYY"
                allowClear={false}
                disabledDate={(day) =>
                  !(data.auto.enabled && day.format(DAY) === data.auto.since) &&
                  (day.isBefore(dayjs(), 'day') || day.isAfter(dayjs().add(MAX_DAYS_AHEAD, 'day'), 'day'))
                }
              />
            </Form.Item>
            <Form.Item
              name="auto.waitMinutes"
              label="Gửi sau khi ký (phút)"
              extra={`Từ 1 đến ${MAX_WAIT_MINUTES} phút.`}
              rules={[{ required: true, message: 'Nhập số phút.' }]}
            >
              <InputNumber min={1} max={MAX_WAIT_MINUTES} precision={0} style={{ width: 120 }} />
            </Form.Item>
            <Form.Item
              name="auto.alertTo"
              label="Người nhận báo lỗi"
              extra={
                data.people.length > 0
                  ? `Báo qua thông báo trên điện thoại, máy tính, loại “Trình ký văn bản, việc sau họp”. Tối đa ${MAX_ALERT_TO} người.`
                  : 'Chưa có ai để chọn: tài khoản phải có quyền “Đẩy PDF phiếu đã ký lên HIS”, “Xem dữ liệu toàn viện” và xem được cả hai loại phiếu.'
              }
            >
              <Select
                mode="multiple"
                showSearch
                optionFilterProp="label"
                maxCount={MAX_ALERT_TO}
                placeholder="Chọn người nhận"
                options={data.people.map((person) => ({ value: person.id, label: personLabel(person) }))}
              />
            </Form.Item>
            <Button type="primary" htmlType="submit" loading={savingAuto}>
              Lưu
            </Button>
          </Form>
          {data.simulation && (
            <Flex vertical gap={4} align="flex-start">
              <Typography.Text strong>Diễn thử với HIS giả lập</Typography.Text>
              <Select<EmrSimulation>
                aria-label="Diễn thử với HIS giả lập"
                value={data.simulation}
                loading={simulate.isPending}
                options={simulations}
                style={{ width: 280, maxWidth: '100%' }}
                onChange={(simulation) => simulate.mutate(simulation)}
              />
              <Typography.Text type="secondary">
                Mục này chỉ có khi máy chủ nối HIS giả lập; máy chủ khởi động lại thì về “Bình thường”.
              </Typography.Text>
            </Flex>
          )}
          <Typography.Text type="secondary">
            {data.updatedAtUtc ? `Đổi lần cuối ${formatDateTime(data.updatedAtUtc)}.` : 'Chưa bật lần nào.'} Mọi thay đổi được ghi nhật ký hệ
            thống.
          </Typography.Text>
        </Flex>
      )}
    </Card>
  )
}
