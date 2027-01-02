import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Form, Input, Modal, Radio, Typography } from 'antd'
import { useState } from 'react'
import { emrApi, emrKeys, type EmrFormItem, type EmrSendItem } from '../../api/emr'
import { errorMessageWithDetails } from '../../utils/formErrors'

const REASONS = ['HIS đã có file này', 'Người bệnh không nhập viện']
const OTHER = 'Lý do khác'

/** Giới hạn của máy chủ. */
const REASON_MAX_LENGTH = 200

interface SkipValues {
  reason: string
  /** Chỉ có khi chọn "Lý do khác". */
  other?: string
}

/**
 * Đánh dấu không gửi các phiếu đã chọn (quyết định 206), theo lô `maxBatch` phiếu như lúc gửi. Phiếu nào không đánh dấu được thì giữ hộp để báo
 * vì sao.
 */
export function SkipFormsModal({ items, maxBatch, onClose }: { items: EmrFormItem[]; maxBatch: number; onClose: () => void }) {
  const [form] = Form.useForm<SkipValues>()
  const chosen = Form.useWatch('reason', form)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [results, setResults] = useState<EmrSendItem[]>([])
  // Lỗi giữa chừng rồi bấm lại thì chỉ gửi các phiếu chưa có kết quả.
  const remaining = items.filter((item) => results.every((result) => result.formId !== item.formId))
  const problems = results.filter((result) => result.outcome !== 'Skipped')

  const skip = useMutation({
    mutationFn: async ({ reason, other }: SkipValues) => {
      let done = results
      for (let start = 0; start < remaining.length; start += maxBatch) {
        const batch = remaining.slice(start, start + maxBatch).map(({ kind, formId }) => ({ kind, formId }))
        const result = await emrApi.skip(batch, reason === OTHER ? other!.trim() : reason)
        done = [...done, ...result.items]
        setResults(done)
        if (result.stoppedReason) {
          throw new Error(result.stoppedReason)
        }
      }
      return done
    },
    onSuccess: (done) => {
      if (done.every((result) => result.outcome === 'Skipped')) {
        message.success(`Đã đánh dấu không gửi ${done.length} phiếu.`)
        onClose()
      }
    },
    onSettled: () => void queryClient.invalidateQueries({ queryKey: emrKeys.forms }),
  })

  return (
    <Modal
      open
      title={`Không gửi ${items.length} phiếu lên HIS`}
      onCancel={onClose}
      closable={!skip.isPending}
      keyboard={!skip.isPending}
      mask={{ closable: false }}
      footer={[
        <Button key="close" onClick={onClose} disabled={skip.isPending}>
          {results.length > 0 ? 'Đóng' : 'Hủy'}
        </Button>,
        remaining.length > 0 && (
          <Button key="skip" type="primary" loading={skip.isPending} onClick={() => form.submit()}>
            Không gửi
          </Button>
        ),
      ]}
    >
      {skip.isError && <Alert type="error" showIcon title={errorMessageWithDetails(skip.error)} style={{ marginBottom: 16 }} />}
      {problems.length > 0 && (
        <Alert
          type="warning"
          showIcon
          title={`Đã đánh dấu ${results.length - problems.length}/${items.length} phiếu. Chưa đánh dấu được:`}
          description={
            <ul style={{ margin: 0, paddingInlineStart: 20 }}>
              {problems.map(({ formId, message: why }) => (
                <li key={formId}>
                  {items.find((item) => item.formId === formId)?.formNo}: {why}
                </li>
              ))}
            </ul>
          }
          style={{ marginBottom: 16 }}
        />
      )}
      {remaining.length > 0 && (
        <>
          <Typography.Paragraph type="secondary">
            Phần mềm sẽ không tự gửi các phiếu này, khi cần vẫn chọn rồi gửi tay được; việc đánh dấu có ghi nhật ký.
          </Typography.Paragraph>
          <Form<SkipValues> form={form} layout="vertical" requiredMark={false} disabled={skip.isPending} onFinish={(values) => skip.mutate(values)}>
            <Form.Item name="reason" label="Lý do" rules={[{ required: true, message: 'Chọn lý do.' }]}>
              <Radio.Group vertical options={[...REASONS, OTHER]} />
            </Form.Item>
            {chosen === OTHER && (
              <Form.Item name="other" label="Ghi rõ lý do" rules={[{ required: true, whitespace: true, message: 'Ghi rõ lý do.' }]}>
                <Input.TextArea rows={2} maxLength={REASON_MAX_LENGTH} showCount />
              </Form.Item>
            )}
          </Form>
        </>
      )}
    </Modal>
  )
}
