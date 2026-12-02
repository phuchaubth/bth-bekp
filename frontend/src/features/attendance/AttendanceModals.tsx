import { useMutation } from '@tanstack/react-query'
import { Alert, App, Form, Input, Modal, Radio, Select, Typography } from 'antd'
import { useState } from 'react'
import {
  ATTENDANCE_PART_LABELS,
  attendanceApi,
  useAttendanceStaff,
  type AttendanceCorrection,
  type AttendanceCorrectionPart,
  type AttendanceSymbol,
} from '../../api/attendance'
import { ApiError } from '../../api/http'
import { formatDate } from '../../utils/format'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { useAttendanceSaved } from './attendanceHelpers'
import { SymbolSelect } from './AttendanceParts'

interface CorrectionValues {
  part: AttendanceCorrectionPart
  code: string
  reason: string
}

/** Lỗi không thuộc ô nào của form (hiện ở đầu hộp thoại). */
function formError(form: Parameters<typeof applyServerFieldErrors>[0], error: unknown): string | null {
  return error instanceof ApiError && applyServerFieldErrors(form, error) ? null : errorMessage(error)
}

/** Nhân viên đề nghị sửa công một ngày: buổi, ký hiệu đúng, lý do; người chấm công của khoa duyệt. */
export function CorrectionModal({
  date,
  current,
  symbols,
  onClose,
}: {
  date: string
  /** Ký hiệu hai buổi hiện tại, dạng "X/X". */
  current: string
  symbols: AttendanceSymbol[] | undefined
  onClose: () => void
}) {
  const [form] = Form.useForm<CorrectionValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const create = useMutation({
    mutationFn: (values: CorrectionValues) => attendanceApi.createCorrection({ date, ...values }),
    onSuccess: () => {
      saved()
      void message.success('Đã gửi đề nghị sửa công cho người chấm công của khoa.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })

  return (
    <Modal
      open
      title="Đề nghị sửa công"
      okText="Gửi đề nghị"
      cancelText="Đóng"
      confirmLoading={create.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        Ngày <strong>{formatDate(date)}</strong>, công hiện tại (sáng/chiều): <strong>{current}</strong>.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" initialValues={{ part: 'WholeDay' }} onFinish={(values) => create.mutate(values)}>
        <Form.Item name="part" label="Buổi cần sửa" rules={[{ required: true, message: 'Chọn buổi cần sửa.' }]}>
          <Radio.Group
            options={(Object.keys(ATTENDANCE_PART_LABELS) as AttendanceCorrectionPart[]).map((part) => ({
              value: part,
              label: ATTENDANCE_PART_LABELS[part],
            }))}
          />
        </Form.Item>
        <Form.Item name="code" label="Ký hiệu đúng" rules={[{ required: true, message: 'Chọn ký hiệu.' }]}>
          <SymbolSelect symbols={symbols} />
        </Form.Item>
        <Form.Item name="reason" label="Lý do" rules={[{ required: true, whitespace: true, message: 'Nhập lý do đề nghị sửa công.' }]}>
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Người chấm công duyệt (ghi chú không bắt buộc) hoặc không duyệt (bắt buộc ghi lý do) đề nghị sửa công. */
export function CorrectionDecisionModal({
  correction,
  approve,
  onClose,
}: {
  correction: AttendanceCorrection
  approve: boolean
  onClose: () => void
}) {
  const [form] = Form.useForm<{ note: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const decide = useMutation({
    mutationFn: ({ note }: { note: string }) =>
      approve
        ? attendanceApi.approveCorrection(correction.id, note.trim() === '' ? null : note)
        : attendanceApi.rejectCorrection(correction.id, note),
    onSuccess: () => {
      saved()
      void message.success(approve ? 'Đã duyệt: ký hiệu đã ghi vào bảng chấm công.' : 'Đã không duyệt đề nghị.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })

  return (
    <Modal
      open
      title={approve ? 'Duyệt đề nghị sửa công' : 'Không duyệt đề nghị sửa công'}
      okText={approve ? 'Duyệt' : 'Không duyệt'}
      okButtonProps={{ danger: !approve }}
      cancelText="Đóng"
      confirmLoading={decide.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        {correction.requestedByName}, ngày {formatDate(correction.date)} ({ATTENDANCE_PART_LABELS[correction.part].toLocaleLowerCase('vi')}):{' '}
        {correction.currentCodes} → <strong>{correction.requestedCode}</strong>. Lý do: {correction.reason}
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => decide.mutate({ note: values.note ?? '' })}>
        <Form.Item
          name="note"
          label={approve ? 'Ghi chú (không bắt buộc)' : 'Lý do không duyệt'}
          rules={approve ? [] : [{ required: true, whitespace: true, message: 'Nhập lý do không duyệt.' }]}
        >
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Phòng TCCB trả bảng chấm công về khoa sửa, kèm lý do. */
export function ReturnSheetModal({ sheetId, onClose }: { sheetId: string; onClose: () => void }) {
  const [form] = Form.useForm<{ reason: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const returnSheet = useMutation({
    mutationFn: ({ reason }: { reason: string }) => attendanceApi.returnSheet(sheetId, reason),
    onSuccess: () => {
      saved()
      void message.success('Đã trả bảng chấm công về khoa.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  return (
    <Modal
      open
      title="Trả lại khoa"
      okText="Trả lại khoa"
      okButtonProps={{ danger: true }}
      cancelText="Đóng"
      confirmLoading={returnSheet.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => returnSheet.mutate(values)}>
        <Form.Item name="reason" label="Lý do trả lại" rules={[{ required: true, whitespace: true, message: 'Nhập lý do trả lại.' }]}>
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Thêm nhân viên vào bảng chấm công: tìm theo họ tên, tên đăng nhập (mọi khoa/phòng). */
export function AddMemberModal({
  sheetId,
  memberIds,
  onClose,
}: {
  sheetId: string
  memberIds: string[]
  onClose: () => void
}) {
  const [search, setSearch] = useState('')
  const [userId, setUserId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const staff = useAttendanceStaff(search.trim(), search.trim().length >= 2)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const add = useMutation({
    mutationFn: (id: string) => attendanceApi.addMember(sheetId, id),
    onSuccess: () => {
      saved()
      void message.success('Đã thêm nhân viên vào bảng chấm công.')
      onClose()
    },
    onError: (e) => setError(errorMessage(e)),
  })
  const options = (staff.data ?? [])
    .filter((s) => !memberIds.includes(s.userId))
    .map((s) => ({ value: s.userId, label: [s.fullName, s.title, s.departmentName].filter(Boolean).join(' – ') }))

  return (
    <Modal
      open
      title="Thêm nhân viên vào bảng"
      okText="Thêm"
      cancelText="Đóng"
      okButtonProps={{ disabled: userId === null }}
      confirmLoading={add.isPending}
      onOk={() => userId && add.mutate(userId)}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">
        Nhân viên có khoa/phòng chính là khoa này tự có trên bảng (bấm “Cập nhật nhân viên của khoa” để thêm người mới). Ở đây thêm người khoa
        khác làm việc ở khoa, hoặc người đã bỏ ra khỏi bảng.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Select
        aria-label="Nhân viên"
        showSearch
        filterOption={false}
        style={{ width: '100%' }}
        placeholder="Gõ ít nhất 2 ký tự của họ tên hoặc tên đăng nhập"
        onSearch={setSearch}
        value={userId ?? undefined}
        onChange={setUserId}
        loading={staff.isFetching}
        notFoundContent={search.trim().length >= 2 ? 'Không tìm thấy nhân viên.' : null}
        options={options}
      />
    </Modal>
  )
}
