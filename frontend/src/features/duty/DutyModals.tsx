import { useMutation } from '@tanstack/react-query'
import { Alert, App, Form, Input, Modal, Select, Typography, type FormInstance } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import {
  DUTY_REASON_MAX_LENGTH,
  DUTY_SWAP_MAX_DAYS,
  DUTY_TITLE_MAX_LENGTH,
  dutyApi,
  useDutyMe,
  useDutyRoster,
  useDutyStaff,
  type DutyRoster,
  type DutySwap,
  type DutySwapInput,
} from '../../api/duty'
import { ApiError } from '../../api/http'
import { useAuth } from '../../auth/authContext'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { formatMonth, sameCode, swapItemText, useDutySaved, weekday, type DutyMonth } from './dutyHelpers'

/** Lỗi không thuộc ô nào của form (hiện ở đầu hộp thoại). */
function formError(form: Parameters<typeof applyServerFieldErrors>[0], error: unknown): string | null {
  return error instanceof ApiError && applyServerFieldErrors(form, error) ? null : errorMessage(error)
}

/** Phòng KHTH lập lịch trực toàn viện của tháng (Trực lãnh đạo, Trực hành chính…) hoặc đổi tên lịch toàn viện đang lập. */
export function HospitalRosterModal({
  month,
  roster,
  onClose,
  onCreated,
}: {
  month: DutyMonth
  /** Có lịch: đổi tên lịch đó; không có: lập lịch mới của tháng. */
  roster?: DutyRoster
  onClose: () => void
  onCreated?: (roster: DutyRoster) => void
}) {
  const [form] = Form.useForm<{ title: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: ({ title }: { title: string }) =>
      roster ? dutyApi.rename(roster.id, title) : dutyApi.createHospital(title, month.year, month.month),
    onSuccess: (result) => {
      saved({ roster: result })
      void message.success(roster ? 'Đã đổi tên lịch trực.' : 'Đã lập lịch trực toàn viện: thêm người rồi xếp lịch.')
      onCreated?.(result)
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  return (
    <Modal
      open
      title={roster ? 'Đổi tên lịch trực' : `Lập lịch trực toàn viện tháng ${formatMonth(month)}`}
      okText={roster ? 'Lưu' : 'Lập lịch'}
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {roster ? null : (
        <Typography.Paragraph type="secondary">
          Lịch trực toàn viện có tên riêng (ví dụ: Trực lãnh đạo, Trực hành chính), gồm người của nhiều khoa/phòng. Phòng KHTH thêm từng
          người, xếp lịch rồi duyệt luôn (không qua bước gửi).
        </Typography.Paragraph>
      )}
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" initialValues={{ title: roster?.name ?? '' }} onFinish={(values) => save.mutate(values)}>
        <Form.Item name="title" label="Tên lịch trực" rules={[{ required: true, whitespace: true, message: 'Nhập tên lịch trực.' }]}>
          <Input maxLength={DUTY_TITLE_MAX_LENGTH} showCount placeholder="Ví dụ: Trực lãnh đạo" />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/**
 * Phòng KHTH trả lịch khoa về khoa sửa (lịch đã gửi hoặc đã duyệt), hoặc mở lại lịch toàn viện đã duyệt để sửa; bắt buộc ghi lý do.
 * Lịch đã duyệt trả lại thì bảng chấm công không còn điền từ lịch này đến khi duyệt lại.
 */
export function ReturnRosterModal({ roster, onClose }: { roster: DutyRoster; onClose: () => void }) {
  const [form] = Form.useForm<{ reason: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const hospital = roster.kind === 'Hospital'
  const label = hospital ? 'Mở lại để sửa' : 'Trả lại khoa'
  const returnRoster = useMutation({
    mutationFn: ({ reason }: { reason: string }) => dutyApi.returnRoster(roster.id, reason),
    onSuccess: (result) => {
      saved({ roster: result, timesheet: roster.status === 'Approved' })
      void message.success(hospital ? 'Đã mở lại lịch trực để sửa.' : 'Đã trả lịch trực về khoa.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  return (
    <Modal
      open
      title={`${label}: ${roster.name}`}
      okText={label}
      okButtonProps={{ danger: true }}
      cancelText="Đóng"
      confirmLoading={returnRoster.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {roster.status === 'Approved' ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title="Lịch đã duyệt: sau khi trả lại, bảng chấm công không còn tự điền theo lịch này (ô đã ghi tay giữ nguyên) cho đến khi lịch được duyệt lại."
        />
      ) : null}
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => returnRoster.mutate(values)}>
        <Form.Item
          name="reason"
          label={hospital ? 'Lý do mở lại' : 'Lý do trả lại'}
          rules={[{ required: true, whitespace: true, message: hospital ? 'Nhập lý do mở lại.' : 'Nhập lý do trả lại.' }]}
        >
          <Input.TextArea rows={3} maxLength={DUTY_REASON_MAX_LENGTH} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Thêm người vào lịch trực: tìm theo họ tên, tên đăng nhập (mọi khoa/phòng; lịch toàn viện chỉ có người được thêm). */
export function AddDutyMemberModal({ roster, onClose }: { roster: DutyRoster; onClose: () => void }) {
  const [search, setSearch] = useState('')
  const [userId, setUserId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const term = search.trim()
  const staff = useDutyStaff(term, term.length >= 2)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const add = useMutation({
    mutationFn: (id: string) => dutyApi.addMember(roster.id, id),
    onSuccess: (result) => {
      saved({ roster: result })
      void message.success('Đã thêm người vào lịch trực.')
      onClose()
    },
    onError: (e) => setError(errorMessage(e)),
  })
  const members = new Set(roster.rows.map((r) => r.userId))
  const options = (staff.data ?? [])
    .filter((s) => !members.has(s.userId))
    .map((s) => ({ value: s.userId, label: [s.fullName, s.title, s.departmentName].filter(Boolean).join(' – ') }))

  return (
    <Modal
      open
      title="Thêm người vào lịch trực"
      okText="Thêm"
      cancelText="Đóng"
      okButtonProps={{ disabled: userId === null }}
      confirmLoading={add.isPending}
      onOk={() => userId && add.mutate(userId)}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">
        {roster.kind === 'Hospital'
          ? 'Lịch trực toàn viện gồm người của nhiều khoa/phòng: thêm từng người.'
          : 'Nhân viên có khoa/phòng chính là khoa này tự có trên lịch (bấm “Cập nhật nhân viên của khoa” để thêm người mới). Ở đây thêm người khoa khác trực cùng khoa, hoặc người đã bỏ ra khỏi lịch.'}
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
        notFoundContent={term.length >= 2 ? 'Không tìm thấy nhân viên.' : null}
        options={options}
      />
    </Modal>
  )
}

interface SwapValues {
  rosterId: string
  counterpartUserId: string
  dates: string[]
  reason: string
}

/**
 * Đề nghị đổi trực: chọn lịch đã duyệt có mình, người đổi cùng lịch, các ngày đổi (chỉ ngày hai người khác ký hiệu: đổi cho nhau,
 * hoặc nhường ngày trực cho người đang trống), lý do. Người được đề nghị đồng ý rồi Phòng KHTH duyệt thì lịch đổi theo.
 */
export function SwapCreateModal({ month, rosterId, onClose }: { month: DutyMonth; rosterId: string | null; onClose: () => void }) {
  const me = useDutyMe(month.year, month.month)
  const [form] = Form.useForm<SwapValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const create = useMutation({
    mutationFn: (values: DutySwapInput) => dutyApi.createSwap(values),
    onSuccess: (swap) => {
      saved()
      void message.success(`Đã gửi đề nghị đổi trực cho ${swap.counterpartName}.`)
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  // Lịch đã duyệt có tôi của đúng tháng đang xem (không lấy dữ liệu tháng trước còn giữ khi đổi tháng).
  const rosters = me.data && me.data.year === month.year && me.data.month === month.month ? me.data.rosters : undefined
  const ready = rosters !== undefined && rosters.length > 0
  return (
    <Modal
      open
      title="Đề nghị đổi trực"
      okText="Gửi đề nghị"
      cancelText="Đóng"
      okButtonProps={{ disabled: !ready }}
      confirmLoading={create.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {me.isError ? <Alert type="error" showIcon title={errorMessage(me.error)} style={{ marginBottom: 12 }} /> : null}
      {rosters && rosters.length === 0 ? (
        <Typography.Paragraph>Tháng {formatMonth(month)} bạn không có trên lịch trực đã duyệt nào: chưa đổi trực được.</Typography.Paragraph>
      ) : null}
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      {ready ? (
        <SwapFields
          form={form}
          rosters={rosters}
          initialRosterId={rosterId ?? (rosters.length === 1 ? rosters[0].rosterId : undefined)}
          onFinish={(values) => create.mutate({ ...values, dates: [...values.dates].sort() })}
        />
      ) : null}
    </Modal>
  )
}

/** Các ô của đề nghị đổi trực (hiện khi đã biết các lịch có tôi, để giá trị ban đầu của form đúng). */
function SwapFields({
  form,
  rosters,
  initialRosterId,
  onFinish,
}: {
  form: FormInstance<SwapValues>
  rosters: { rosterId: string; name: string }[]
  initialRosterId: string | undefined
  onFinish: (values: SwapValues) => void
}) {
  const { user } = useAuth()
  const chosenRosterId = Form.useWatch('rosterId', form) ?? initialRosterId ?? null
  const counterpartId = Form.useWatch('counterpartUserId', form) ?? null
  const roster = useDutyRoster(chosenRosterId)
  const rows = roster.data?.id === chosenRosterId ? roster.data.rows : []
  const days = roster.data?.id === chosenRosterId ? roster.data.days : []
  const mine = rows.find((r) => r.userId === user?.id)
  const counterpart = rows.find((r) => r.userId === counterpartId)
  // Ngày đổi được: hai người khác ký hiệu (một người trống thì người kia nhường ngày đó).
  const dateOptions =
    mine && counterpart
      ? days.flatMap((day, index) => {
          const a = mine.codes[index] ?? null
          const b = counterpart.codes[index] ?? null
          if ((a === null && b === null) || sameCode(a, b)) {
            return []
          }
          const label = `${dayjs(day.date).format('DD/MM')} (${weekday(day.date)}): bạn ${a ?? '–'}, ${counterpart.fullName} ${b ?? '–'}`
          return [{ value: day.date, label }]
        })
      : []

  return (
    <>
      {roster.isError ? <Alert type="error" showIcon title={errorMessage(roster.error)} style={{ marginBottom: 12 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        initialValues={{ rosterId: initialRosterId, dates: [] }}
        onFinish={onFinish}
        onValuesChange={(changed: Partial<SwapValues>) => {
          // Đổi lịch thì chọn lại người và ngày; đổi người thì chọn lại ngày.
          if ('rosterId' in changed) {
            form.setFieldsValue({ counterpartUserId: undefined, dates: [] })
          } else if ('counterpartUserId' in changed) {
            form.setFieldsValue({ dates: [] })
          }
        }}
      >
        <Form.Item name="rosterId" label="Lịch trực" rules={[{ required: true, message: 'Chọn lịch trực.' }]}>
          <Select
            showSearch
            optionFilterProp="label"
            placeholder="Chọn lịch trực đã duyệt có bạn"
            options={rosters.map((r) => ({ value: r.rosterId, label: r.name }))}
          />
        </Form.Item>
        <Form.Item name="counterpartUserId" label="Đổi với" rules={[{ required: true, message: 'Chọn người đổi trực.' }]}>
          <Select
            showSearch
            optionFilterProp="label"
            placeholder="Chọn người cùng lịch trực"
            loading={roster.isFetching}
            disabled={!chosenRosterId}
            options={rows.filter((r) => r.userId !== user?.id).map((r) => ({ value: r.userId, label: r.fullName }))}
          />
        </Form.Item>
        <Form.Item
          name="dates"
          label="Ngày đổi"
          extra="Chỉ hiện ngày hai người khác ký hiệu. Được duyệt thì hai người đổi ký hiệu của các ngày này cho nhau."
          rules={[
            { required: true, type: 'array', min: 1, message: 'Chọn ngày đổi trực.' },
            { type: 'array', max: DUTY_SWAP_MAX_DAYS, message: `Tối đa ${DUTY_SWAP_MAX_DAYS} ngày.` },
          ]}
        >
          <Select
            mode="multiple"
            showSearch
            optionFilterProp="label"
            placeholder={counterpart ? 'Chọn ngày đổi' : 'Chọn người đổi trước'}
            disabled={!counterpart}
            notFoundContent={counterpart ? 'Hai người không có ngày nào khác ký hiệu.' : null}
            options={dateOptions}
          />
        </Form.Item>
        <Form.Item name="reason" label="Lý do" rules={[{ required: true, whitespace: true, message: 'Nhập lý do đổi trực.' }]}>
          <Input.TextArea rows={3} maxLength={DUTY_REASON_MAX_LENGTH} showCount />
        </Form.Item>
      </Form>
    </>
  )
}

export type SwapNoteAction = 'decline' | 'approve' | 'reject'

const SWAP_NOTE_TEXT: Record<SwapNoteAction, { title: string; ok: string; label: string; done: string; required: boolean }> = {
  decline: {
    title: 'Không đồng ý đổi trực',
    ok: 'Không đồng ý',
    label: 'Ghi chú (không bắt buộc)',
    done: 'Đã trả lời không đồng ý đổi trực.',
    required: false,
  },
  approve: {
    title: 'Duyệt đổi trực',
    ok: 'Duyệt',
    label: 'Ghi chú (không bắt buộc)',
    done: 'Đã duyệt: lịch trực và bảng chấm công đổi theo.',
    required: false,
  },
  reject: { title: 'Không duyệt đổi trực', ok: 'Không duyệt', label: 'Lý do không duyệt', done: 'Đã không duyệt đề nghị đổi trực.', required: true },
}

/** Người được đề nghị không đồng ý (ghi chú tùy chọn); Phòng KHTH duyệt (ghi chú tùy chọn) hoặc không duyệt (bắt buộc lý do). */
export function SwapNoteModal({ swap, action, onClose }: { swap: DutySwap; action: SwapNoteAction; onClose: () => void }) {
  const [form] = Form.useForm<{ note?: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const text = SWAP_NOTE_TEXT[action]
  const decide = useMutation({
    mutationFn: (note: string) => {
      const optional = note.trim() === '' ? null : note
      return action === 'decline'
        ? dutyApi.declineSwap(swap.id, optional)
        : action === 'approve'
          ? dutyApi.approveSwap(swap.id, optional)
          : dutyApi.rejectSwap(swap.id, note)
    },
    onSuccess: () => {
      saved({ timesheet: action === 'approve' })
      void message.success(text.done)
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  return (
    <Modal
      open
      title={text.title}
      okText={text.ok}
      okButtonProps={{ danger: action !== 'approve' }}
      cancelText="Đóng"
      confirmLoading={decide.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        {swap.rosterName}: <strong>{swap.requesterName}</strong> đổi với <strong>{swap.counterpartName}</strong>
        {' – '}
        {swap.items.map(swapItemText).join('; ')}. Lý do: {swap.reason}
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => decide.mutate(values.note ?? '')}>
        <Form.Item
          name="note"
          label={text.label}
          rules={text.required ? [{ required: true, whitespace: true, message: 'Nhập lý do không duyệt.' }] : []}
        >
          <Input.TextArea rows={3} maxLength={DUTY_REASON_MAX_LENGTH} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}
