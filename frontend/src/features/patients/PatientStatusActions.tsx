import { DeleteOutlined, StopOutlined, UndoOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Form, Input, Modal, Popconfirm } from 'antd'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { patientKeys, patientsApi, type PatientDetail } from '../../api/patients'
import { errorMessageWithDetails } from '../../utils/formErrors'

const REASON_MAX_LENGTH = 500

const dialogs = {
  deactivate: {
    title: 'Ngưng sử dụng hồ sơ',
    note: 'Hồ sơ không hiện khi tìm và không lập phiếu mới được. Phiếu đã lập vẫn xem được. Có thể mở lại.',
    ok: 'Ngưng sử dụng',
  },
  remove: {
    title: 'Xóa hồ sơ người bệnh',
    note: 'Hồ sơ và người đại diện bị xóa hẳn, không khôi phục được. Chỉ xóa được hồ sơ chưa có phiếu nào.',
    ok: 'Xóa hồ sơ',
  },
} as const

/** Ngưng sử dụng, mở lại, xóa hồ sơ (quyết định 164): ngưng và xóa phải nhập lý do. */
export function PatientStatusActions({ patient }: { patient: PatientDetail }) {
  const [open, setOpen] = useState<keyof typeof dialogs | null>(null)
  const [form] = Form.useForm<{ reason: string }>()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { message } = App.useApp()

  const updated = async (next: PatientDetail) => {
    queryClient.setQueryData(patientKeys.detail(patient.id), next)
    await queryClient.invalidateQueries({ queryKey: patientKeys.all })
  }

  const submit = useMutation({
    mutationFn: async (reason: string) => {
      if (open === 'remove') {
        await patientsApi.remove(patient.id, reason)
        return null
      }
      return patientsApi.deactivate(patient.id, reason)
    },
    onSuccess: async (next) => {
      setOpen(null)
      if (next) {
        message.success('Đã ngưng sử dụng hồ sơ.')
        await updated(next)
        return
      }
      message.success('Đã xóa hồ sơ người bệnh.')
      await navigate('/nguoi-benh', { replace: true })
      queryClient.removeQueries({ queryKey: patientKeys.detail(patient.id) })
      await queryClient.invalidateQueries({ queryKey: patientKeys.all })
    },
  })

  const reactivate = useMutation({
    mutationFn: () => patientsApi.reactivate(patient.id),
    onSuccess: async (next) => {
      message.success('Đã mở lại hồ sơ.')
      await updated(next)
    },
    onError: (error) => message.error(errorMessageWithDetails(error)),
  })

  const show = (kind: keyof typeof dialogs) => {
    submit.reset()
    setOpen(kind)
  }

  return (
    <>
      {patient.deactivatedAtUtc ? (
        <Popconfirm title="Mở lại hồ sơ này?" okText="Mở lại" cancelText="Hủy" onConfirm={() => reactivate.mutate()}>
          <Button icon={<UndoOutlined />} loading={reactivate.isPending}>
            Mở lại hồ sơ
          </Button>
        </Popconfirm>
      ) : (
        <Button icon={<StopOutlined />} onClick={() => show('deactivate')}>
          Ngưng sử dụng
        </Button>
      )}
      <Button danger icon={<DeleteOutlined />} onClick={() => show('remove')}>
        Xóa hồ sơ
      </Button>
      {open && (
        <Modal
          open
          title={`${dialogs[open].title}: ${patient.fullName}`}
          okText={dialogs[open].ok}
          cancelText="Hủy"
          okButtonProps={{ danger: true }}
          confirmLoading={submit.isPending}
          onOk={() => form.submit()}
          onCancel={() => setOpen(null)}
        >
          <Form form={form} layout="vertical" preserve={false} onFinish={({ reason }) => submit.mutate(reason.trim())}>
            <Alert type={open === 'remove' ? 'error' : 'info'} showIcon title={dialogs[open].note} style={{ marginBottom: 16 }} />
            <Form.Item name="reason" label="Lý do" rules={[{ required: true, whitespace: true, message: 'Nhập lý do.' }]}>
              <Input.TextArea autoSize={{ minRows: 2, maxRows: 5 }} maxLength={REASON_MAX_LENGTH} showCount />
            </Form.Item>
            {submit.isError && <Alert type="error" showIcon title={errorMessageWithDetails(submit.error)} />}
          </Form>
        </Modal>
      )}
    </>
  )
}
