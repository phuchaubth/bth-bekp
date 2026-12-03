import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Form, InputNumber, Typography } from 'antd'
import { useState } from 'react'
import { OVERTIME_LIMIT_MAX, overtimeApi, type OvertimeLimits } from '../../api/overtime'
import { formError, useOvertimeSaved } from './overtimeHelpers'

const FIELDS: { name: keyof OvertimeLimits; label: string }[] = [
  { name: 'workdayHours', label: 'Mỗi ngày thường (giờ)' },
  { name: 'restDayHours', label: 'Mỗi ngày nghỉ hằng tuần, lễ, Tết (giờ)' },
  { name: 'monthHours', label: 'Mỗi kỳ chấm công (giờ)' },
  { name: 'yearHours', label: 'Mỗi năm (giờ)' },
]

/**
 * Phòng TCCB đặt mức cảnh báo làm thêm giờ (mặc định 4 giờ mỗi ngày thường, 12 giờ mỗi ngày nghỉ, 40 giờ mỗi kỳ, 200 giờ mỗi năm). Vượt mức
 * vẫn lập, duyệt được; người duyệt phải ghi lý do.
 */
export function OvertimeLimitsTab({ limits }: { limits: OvertimeLimits }) {
  const [form] = Form.useForm<OvertimeLimits>()
  const [error, setError] = useState<string | null>(null)
  const saved = useOvertimeSaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: OvertimeLimits) => overtimeApi.updateLimits(values),
    onMutate: () => setError(null),
    onSuccess: (result) => {
      form.setFieldsValue(result)
      saved()
      void message.success('Đã lưu mức cảnh báo làm thêm giờ.')
    },
    onError: (e) => setError(formError(form, e)),
  })
  return (
    <Card size="small" style={{ maxWidth: 760 }}>
      <Typography.Paragraph type="secondary">
        Vượt mức vẫn lập, duyệt được: phần mềm hiện cảnh báo, người duyệt phải ghi lý do duyệt. Mức mỗi ngày so với tổng giờ dự kiến các đề
        nghị chờ duyệt, đã duyệt của người đó trong ngày; mức mỗi kỳ chấm công, mỗi năm cộng mọi đề nghị chờ duyệt, đã duyệt của người đó (mọi
        khoa/phòng lập). Bảng tổng hợp đánh dấu người vượt mức kỳ theo giờ được tính.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form<OvertimeLimits> form={form} layout="vertical" requiredMark={false} initialValues={limits} onFinish={(values) => save.mutate(values)}>
        <Flex gap={16} wrap>
          {FIELDS.map((field) => (
            <Form.Item key={field.name} name={field.name} label={field.label} rules={[{ required: true, message: 'Nhập số giờ.' }]}>
              <InputNumber min={1} max={OVERTIME_LIMIT_MAX[field.name]} precision={0} style={{ width: 150 }} />
            </Form.Item>
          ))}
        </Flex>
        <Button type="primary" htmlType="submit" loading={save.isPending}>
          Lưu mức cảnh báo
        </Button>
      </Form>
    </Card>
  )
}
