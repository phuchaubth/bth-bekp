import { useMutation } from '@tanstack/react-query'
import { Alert, Form, Input, Modal, Typography } from 'antd'
import { useState } from 'react'
import { MEETING_LIMITS, type Meeting, type MeetingSignInput } from '../../api/meetings'
import { meetingFormErrors } from './meetingMutations'

/** Máy này nhớ serial chứng thư số người dùng nhập lần trước (serial không bí mật); mã PIN không bao giờ lưu. */
const SERIAL_KEY = 'bekp.meetingSignSerial'

function rememberedSerial(): string {
  try {
    return window.localStorage.getItem(SERIAL_KEY) ?? ''
  } catch {
    return ''
  }
}

function rememberSerial(serial: string) {
  try {
    window.localStorage.setItem(SERIAL_KEY, serial)
  } catch {
    // Trình duyệt chặn lưu: lần sau nhập lại serial.
  }
}

const SERIAL_PATTERN = /^[A-Za-z0-9]+$/

interface SignValues {
  serial?: string
  pin?: string
}

/**
 * Hộp ký số biên bản (quyết định 96): nhập serial và mã PIN chứng thư số rồi ký. Máy chủ gửi PDF biên bản sang dịch vụ ký số; ký được thì
 * mới đổi trạng thái biên bản. Mã PIN chỉ gửi đi một lần, không lưu trên máy, không ghi nhật ký; lỗi serial, PIN hiện ngay dưới ô.
 */
export function MeetingSignModal({
  title,
  description,
  okText,
  submit,
  onSigned,
  onFailed,
  onClose,
}: {
  title: string
  description: string
  okText: string
  submit: (sign: MeetingSignInput) => Promise<Meeting>
  onSigned: (result: Meeting) => void
  onFailed?: () => void
  onClose: () => void
}) {
  const [form] = Form.useForm<SignValues>()
  const [errors, setErrors] = useState<string[]>([])
  const mutation = useMutation({
    mutationFn: (sign: MeetingSignInput) => submit(sign),
    onMutate: () => setErrors([]),
    onSuccess: (result, sign) => {
      rememberSerial(sign.serial)
      onSigned(result)
      onClose()
    },
    onError: (error) => {
      onFailed?.()
      setErrors(meetingFormErrors(form, error))
    },
  })
  return (
    <Modal
      open
      title={title}
      okText={okText}
      cancelText="Không"
      onOk={() => form.submit()}
      onCancel={onClose}
      confirmLoading={mutation.isPending}
      cancelButtonProps={{ disabled: mutation.isPending }}
      closable={!mutation.isPending}
      mask={{ closable: false }}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">{description}</Typography.Paragraph>
      <Form<SignValues>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ serial: rememberedSerial(), pin: '' }}
        onFinish={(values) => mutation.mutate({ serial: (values.serial ?? '').trim(), pin: values.pin ?? '' })}
      >
        {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
        <Form.Item
          name="serial"
          label="Số serial chứng thư số"
          extra="Máy này nhớ serial cho lần ký sau."
          rules={[
            { required: true, whitespace: true, message: 'Nhập số serial chứng thư số.' },
            { pattern: SERIAL_PATTERN, message: 'Serial chỉ gồm chữ và số, không dấu cách.' },
          ]}
        >
          <Input maxLength={MEETING_LIMITS.signSerial} autoComplete="off" spellCheck={false} />
        </Form.Item>
        <Form.Item
          name="pin"
          label="Mã PIN chứng thư số"
          extra="Mã PIN chỉ dùng cho lần ký này, phần mềm không lưu."
          rules={[{ required: true, message: 'Nhập mã PIN chứng thư số.' }]}
        >
          <Input.Password maxLength={MEETING_LIMITS.signPin} autoComplete="off" />
        </Form.Item>
      </Form>
    </Modal>
  )
}
