import { useMutation } from '@tanstack/react-query'
import { Alert, App, Form, Input, InputNumber, Modal, Typography } from 'antd'
import { useState } from 'react'
import { BONUS_NOTE_MAX_LENGTH, bonusApi, formatBonusDays, formatBonusRate, type BonusRow } from '../../api/bonus'
import { ApiError } from '../../api/http'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import type { PeriodMonth } from '../attendance/attendanceHelpers'
import { percentToRate, rateToPercent, textOrNull, useBonusSaved } from './bonusHelpers'

interface RowValues {
  rate: number
  rateNote?: string
  excludedDays: number
  excludedReason?: string
  note?: string
}

/**
 * Sửa một dòng của bảng tháng: mức hưởng khác số phần mềm tự tính phải ghi lý do; số ngày không tính khác số tự tính phải ghi lý do;
 * ghi chú sửa tay được giữ khi lập lại.
 */
export function BonusRowModal({ month, row, onClose }: { month: PeriodMonth; row: BonusRow; onClose: () => void }) {
  const [form] = Form.useForm<RowValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useBonusSaved()
  const { message } = App.useApp()
  const percent = Form.useWatch('rate', form)
  const days = Form.useWatch('excludedDays', form)
  const rateChanged = percent !== undefined && percent !== null && percentToRate(percent) !== row.autoRate
  const daysChanged = days !== undefined && days !== null && days !== row.autoExcludedDays
  const save = useMutation({
    mutationFn: (values: RowValues) =>
      bonusApi.updateRow(month.year, month.month, row.id, {
        rate: percentToRate(values.rate),
        rateNote: textOrNull(values.rateNote),
        excludedDays: values.excludedDays,
        excludedReason: textOrNull(values.excludedReason),
        note: textOrNull(values.note),
      }),
    onSuccess: () => {
      saved()
      void message.success(`Đã lưu dòng của ${row.fullName}.`)
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError && applyServerFieldErrors(form, e) ? null : errorMessage(e)),
  })
  return (
    <Modal
      open
      title={`Sửa dòng: ${row.fullName}`}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph type="secondary">
        {row.departmentName ?? 'Chưa có khoa/phòng'}
        {row.fullPeriod ? ' · Nghỉ cả kỳ: mức hưởng tự tính theo ký hiệu nghỉ, không trừ ngày.' : ''}
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={{
          rate: rateToPercent(row.rate),
          rateNote: row.rateNote ?? undefined,
          excludedDays: row.excludedDays,
          excludedReason: row.excludedReason ?? undefined,
          note: row.note ?? undefined,
        }}
      >
        <Form.Item
          name="rate"
          label="Mức hưởng (%)"
          extra={`Phần mềm tự tính: ${formatBonusRate(row.autoRate)}.`}
          rules={[{ required: true, message: 'Nhập mức hưởng từ 0 đến 100.' }]}
        >
          <InputNumber min={0} max={100} precision={0} style={{ width: 140 }} />
        </Form.Item>
        <Form.Item
          name="rateNote"
          label="Lý do đổi mức hưởng"
          rules={[{ required: rateChanged, whitespace: true, message: 'Ghi lý do đổi mức hưởng khác số tự tính.' }]}
        >
          <Input maxLength={BONUS_NOTE_MAX_LENGTH} />
        </Form.Item>
        <Form.Item
          name="excludedDays"
          label="Số ngày không tính thu nhập tăng thêm"
          extra={`Phần mềm tự tính từ bảng chấm công: ${formatBonusDays(row.autoExcludedDays)} ngày.`}
          rules={[{ required: true, message: 'Nhập số ngày không tính (0 nếu không có).' }]}
        >
          <InputNumber min={0} max={31} step={0.5} precision={1} decimalSeparator="," style={{ width: 140 }} />
        </Form.Item>
        <Form.Item
          name="excludedReason"
          label="Lý do sửa số ngày"
          rules={[{ required: daysChanged, whitespace: true, message: 'Ghi lý do sửa số ngày khác số tự tính.' }]}
        >
          <Input maxLength={BONUS_NOTE_MAX_LENGTH} />
        </Form.Item>
        <Form.Item
          name="note"
          label="Ghi chú"
          extra={row.autoNote ? `Phần mềm tự ghi: ${row.autoNote}` : 'Phần mềm không tự ghi ghi chú cho dòng này.'}
        >
          <Input.TextArea rows={2} maxLength={BONUS_NOTE_MAX_LENGTH} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Mở chốt bảng đã chốt: bắt buộc ghi lý do (lưu cùng bảng). */
export function BonusUnlockModal({ month, onClose }: { month: PeriodMonth; onClose: () => void }) {
  const [form] = Form.useForm<{ reason: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useBonusSaved()
  const { message } = App.useApp()
  const unlock = useMutation({
    mutationFn: (values: { reason: string }) => bonusApi.unlock(month.year, month.month, values.reason.trim()),
    onSuccess: () => {
      saved()
      void message.success('Đã mở chốt bảng thu nhập tăng thêm.')
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError && applyServerFieldErrors(form, e) ? null : errorMessage(e)),
  })
  return (
    <Modal
      open
      title="Mở chốt bảng thu nhập tăng thêm"
      okText="Mở chốt"
      cancelText="Đóng"
      confirmLoading={unlock.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph>
        Mở chốt để sửa hoặc lập lại. Trong lúc mở chốt, file Excel bảng chấm công toàn viện không có trang TH1, TH2; sửa xong nhớ chốt lại.
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          unlock.mutate(values)
        }}
      >
        <Form.Item name="reason" label="Lý do mở chốt" rules={[{ required: true, whitespace: true, message: 'Ghi lý do mở chốt.' }]}>
          <Input.TextArea rows={3} maxLength={BONUS_NOTE_MAX_LENGTH} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
