import { ArrowDownOutlined, ArrowUpOutlined, CloseOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, DatePicker, Flex, Form, Input, Modal, Select, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  DOC_LIMITS,
  DOC_TYPE_LABELS,
  documentsApi,
  useDocPeople,
  type DocDetail,
  type DocPerson,
  type DocType,
} from '../../api/documents'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { meetingFormErrors } from '../meetings/meetingMutations'
import { personLabel, useDocSaved } from './documentHelpers'

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

const DOC_TYPE_OPTIONS = (Object.keys(DOC_TYPE_LABELS) as DocType[]).map((value) => ({ value, label: DOC_TYPE_LABELS[value] }))

interface PersonPickerProps {
  id?: string
  value?: string | null
  onChange?: (value: string | null) => void
  /** Báo cả người vừa chọn (để hiện tên trong danh sách người ký). */
  onPick?: (person: DocPerson) => void
  exclude?: string[]
  placeholder?: string
  'aria-label'?: string
}

/** Chọn một nhân viên dùng được phân hệ Trình ký văn bản: gõ ít nhất 2 ký tự của họ tên, tên đăng nhập hoặc chức danh (máy chủ tìm). */
export function DocPersonPicker({ id, value, onChange, onPick, exclude = [], placeholder, ...rest }: PersonPickerProps) {
  const [search, setSearch] = useState('')
  const [picked, setPicked] = useState<DocPerson | null>(null)
  const term = search.trim()
  const people = useDocPeople(term, term.length >= 2)
  const found = term.length >= 2 ? (people.data ?? []).filter((p) => !exclude.includes(p.userId)) : []
  const options = [
    ...(value && picked?.userId === value && !found.some((p) => p.userId === value) ? [picked] : []),
    ...found,
  ].map((p) => ({ value: p.userId, label: personLabel(p) }))
  return (
    <Select
      id={id}
      aria-label={rest['aria-label']}
      showSearch
      allowClear
      filterOption={false}
      searchValue={search}
      onSearch={setSearch}
      value={value ?? undefined}
      onChange={(next: string | undefined) => {
        const person = found.find((p) => p.userId === next) ?? null
        setPicked(person)
        setSearch('')
        onChange?.(next ?? null)
        if (person) onPick?.(person)
      }}
      loading={people.isFetching}
      placeholder={placeholder ?? 'Gõ ít nhất 2 ký tự của họ tên để tìm'}
      notFoundContent={term.length >= 2 ? (people.isFetching ? 'Đang tìm…' : 'Không tìm thấy nhân viên.') : 'Gõ họ tên để tìm.'}
      options={options}
      style={{ width: '100%' }}
    />
  )
}

interface SaveValues {
  title: string
  docType: DocType
  summary?: string
  dueDate?: Dayjs | null
  drafterUserId?: string | null
}

interface SaveProps {
  /** `assign`: lãnh đạo giao người khác soạn; `self`: tự lập hồ sơ; `edit`: sửa hồ sơ chưa trình (hoặc bị trả lại). */
  mode: 'assign' | 'self' | 'edit'
  doc?: DocDetail
  onClose: () => void
  onSaved?: (doc: DocDetail) => void
}

/**
 * Giao soạn văn bản (chọn người soạn, bắt buộc có hạn), tự lập hồ sơ trình ký (hạn không bắt buộc) hoặc sửa hồ sơ. Hạn hoàn thành là
 * ngày văn bản phải được ký duyệt xong; khi sửa, chỉ người giao (hoặc người tự lập) đổi được hạn.
 */
export function SaveDocModal({ mode, doc, onClose, onSaved }: SaveProps) {
  const [form] = Form.useForm<SaveValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useDocSaved()
  const { message } = App.useApp()
  const assigned = mode === 'assign' || (mode === 'edit' && doc?.requestedByUserId != null)
  const dueLocked = mode === 'edit' && !doc?.can.editDueDate
  const mutation = useMutation({
    mutationFn: (v: SaveValues) => {
      const input = {
        title: v.title.trim(),
        docType: v.docType,
        summary: v.summary?.trim() ? v.summary.trim() : null,
        dueDate: v.dueDate ? v.dueDate.format('YYYY-MM-DD') : null,
        drafterUserId: mode === 'assign' ? (v.drafterUserId ?? null) : null,
      }
      return mode === 'edit' && doc ? documentsApi.edit(doc.info.id, input) : documentsApi.create(input)
    },
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success(
        mode === 'assign'
          ? `Đã giao soạn văn bản, mã hồ sơ ${result.info.code}.`
          : mode === 'self'
            ? `Đã lập hồ sơ ${result.info.code}: đính kèm bản thảo rồi trình ký.`
            : 'Đã lưu hồ sơ.',
      )
      onClose()
      onSaved?.(result)
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={mode === 'assign' ? 'Giao soạn văn bản' : mode === 'self' ? 'Lập hồ sơ trình ký' : `Sửa hồ sơ ${doc?.info.code ?? ''}`}
      okText={mode === 'assign' ? 'Giao việc' : mode === 'self' ? 'Lập hồ sơ' : 'Lưu'}
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
      width={640}
    >
      <ErrorList errors={errors} />
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={
          doc
            ? {
                title: doc.info.title,
                docType: doc.info.docType,
                summary: doc.summary ?? '',
                dueDate: doc.info.dueDate ? dayjs(doc.info.dueDate) : null,
              }
            : { docType: 'Proposal' }
        }
        onFinish={(v) => mutation.mutate(v)}
      >
        <Form.Item
          name="title"
          label="Trích yếu (tên văn bản)"
          rules={[{ required: true, whitespace: true, message: 'Nhập trích yếu văn bản.' }]}
        >
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 4 }} maxLength={DOC_LIMITS.title} showCount autoFocus />
        </Form.Item>
        <Form.Item name="docType" label="Loại văn bản" rules={[{ required: true, message: 'Chọn loại văn bản.' }]}>
          <Select options={DOC_TYPE_OPTIONS} showSearch optionFilterProp="label" />
        </Form.Item>
        {mode === 'assign' ? (
          <Form.Item name="drafterUserId" label="Người soạn" rules={[{ required: true, message: 'Chọn người soạn.' }]}>
            <DocPersonPicker />
          </Form.Item>
        ) : null}
        <Form.Item
          name="dueDate"
          label="Hạn hoàn thành"
          extra={
            dueLocked
              ? 'Chỉ người giao đổi được hạn.'
              : 'Ngày văn bản phải được ký duyệt xong. Quá ngày này mà chưa ký xong thì hồ sơ báo quá hạn.'
          }
          rules={assigned && !dueLocked ? [{ required: true, message: 'Nhập hạn hoàn thành.' }] : []}
        >
          <DatePicker format="DD/MM/YYYY" placeholder="Chọn ngày" disabled={dueLocked} style={{ width: 200 }} />
        </Form.Item>
        <Form.Item name="summary" label={mode === 'assign' ? 'Nội dung yêu cầu' : 'Nội dung, ghi chú'}>
          <Input.TextArea rows={4} maxLength={DOC_LIMITS.summary} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/**
 * Trình ký: chọn lần lượt người ký theo thứ tự (người đứng trên ký trước; đổi thứ tự bằng nút lên, xuống). Lần trình lại sau khi bị trả
 * lại gợi ý sẵn những người ký của lần trước.
 */
export function SubmitDocModal({ doc, onClose }: { doc: DocDetail; onClose: () => void }) {
  const lastRound = doc.steps.filter((s) => s.round === doc.info.round).sort((a, b) => a.order - b.order)
  const [signers, setSigners] = useState<{ userId: string; label: string }[]>(
    lastRound.map((s) => ({ userId: s.signerUserId, label: s.signerTitle ? `${s.signerName} (${s.signerTitle})` : s.signerName })),
  )
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<string[]>([])
  const saved = useDocSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: () =>
      documentsApi.submit(
        doc.info.id,
        signers.map((s) => s.userId),
        note.trim() ? note.trim() : null,
      ),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success(`Đã trình ký, hồ sơ đang ở ${result.info.currentSignerName ?? 'người ký đầu tiên'}.`)
      onClose()
    },
    onError: (error) => setErrors([errorMessageWithDetails(error)]),
  })
  const move = (index: number, by: number) => {
    const next = [...signers]
    const [item] = next.splice(index, 1)
    next.splice(index + by, 0, item)
    setSigners(next)
  }
  const full = signers.length >= DOC_LIMITS.signers
  return (
    <Modal
      open
      title={doc.info.round > 0 ? `Trình ký lại (lần ${doc.info.round + 1})` : 'Trình ký'}
      okText="Trình ký"
      okButtonProps={{ disabled: signers.length === 0 }}
      cancelText="Đóng"
      onOk={() => mutation.mutate()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
      width={640}
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Hồ sơ đi lần lượt từ người thứ nhất tới người cuối; mỗi người Đồng ý thì chuyển tiếp, Trả lại thì hồ sơ về bạn để sửa và trình lại.
      </Typography.Paragraph>
      <Typography.Text strong>Người ký theo thứ tự</Typography.Text>
      <Flex vertical gap={6} style={{ margin: '8px 0 12px' }} role="list" aria-label="Người ký theo thứ tự">
        {signers.length === 0 ? <Typography.Text type="secondary">Chưa chọn người ký.</Typography.Text> : null}
        {signers.map((signer, index) => (
          <Flex key={signer.userId} align="center" gap={8} role="listitem">
            <Typography.Text style={{ width: 24 }}>{index + 1}.</Typography.Text>
            <Typography.Text style={{ flex: 1 }}>{signer.label}</Typography.Text>
            <Button
              size="small"
              icon={<ArrowUpOutlined />}
              disabled={index === 0}
              aria-label={`Đưa ${signer.label} lên`}
              onClick={() => move(index, -1)}
            />
            <Button
              size="small"
              icon={<ArrowDownOutlined />}
              disabled={index === signers.length - 1}
              aria-label={`Đưa ${signer.label} xuống`}
              onClick={() => move(index, 1)}
            />
            <Button
              size="small"
              danger
              icon={<CloseOutlined />}
              aria-label={`Bỏ ${signer.label}`}
              onClick={() => setSigners(signers.filter((s) => s.userId !== signer.userId))}
            />
          </Flex>
        ))}
      </Flex>
      {full ? (
        <Typography.Text type="secondary">Tối đa {DOC_LIMITS.signers} người ký mỗi lần trình.</Typography.Text>
      ) : (
        <DocPersonPicker
          aria-label="Thêm người ký"
          value={null}
          exclude={[...signers.map((s) => s.userId), doc.drafterUserId]}
          placeholder="Thêm người ký: gõ ít nhất 2 ký tự của họ tên"
          onPick={(person) => setSigners((current) => [...current, { userId: person.userId, label: personLabel(person) }])}
        />
      )}
      <Typography.Paragraph style={{ margin: '16px 0 4px' }}>Lời trình (không bắt buộc)</Typography.Paragraph>
      <Input.TextArea
        aria-label="Lời trình"
        rows={3}
        maxLength={DOC_LIMITS.note}
        showCount
        value={note}
        onChange={(e) => setNote(e.target.value)}
      />
    </Modal>
  )
}

interface NoteProps {
  title: string
  label: string
  okText: string
  required?: boolean
  danger?: boolean
  description?: string
  success: string
  submit: (note: string | null) => Promise<DocDetail>
  onClose: () => void
}

/** Hộp ghi ý kiến dùng chung: đồng ý (ý kiến không bắt buộc), trả lại, rút hồ sơ, hủy hồ sơ (bắt buộc ghi lý do). */
export function DocNoteModal({ title, label, okText, required = true, danger = false, description, success, submit, onClose }: NoteProps) {
  const [form] = Form.useForm<{ note?: string }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useDocSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: { note?: string }) => submit(v.note?.trim() ? v.note.trim() : null),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success(success)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={title}
      okText={okText}
      okButtonProps={{ danger }}
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      {description ? <Typography.Paragraph type="secondary">{description}</Typography.Paragraph> : null}
      <Form form={form} layout="vertical" onFinish={(v) => mutation.mutate(v)} requiredMark={false}>
        <Form.Item name="note" label={label} rules={required ? [{ required: true, whitespace: true, message: `Nhập ${label.toLowerCase()}.` }] : []}>
          <Input.TextArea rows={3} maxLength={DOC_LIMITS.note} showCount autoFocus />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Văn thư ban hành: ghi số, ngày văn bản (đã đính kèm bản đóng dấu); hồ sơ vào sổ văn bản đã ban hành. */
export function IssueDocModal({ doc, onClose }: { doc: DocDetail; onClose: () => void }) {
  const [form] = Form.useForm<{ number: string; issuedDate: Dayjs }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useDocSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: { number: string; issuedDate: Dayjs }) => documentsApi.issue(doc.info.id, v.number.trim(), v.issuedDate.format('YYYY-MM-DD')),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success(`Đã ban hành văn bản số ${result.info.issuedNumber ?? ''}.`)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={`Ban hành ${doc.info.code}`}
      okText="Ban hành"
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">{doc.info.title}</Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark={false} initialValues={{ issuedDate: dayjs() }} onFinish={(v) => mutation.mutate(v)}>
        <Form.Item name="number" label="Số, ký hiệu văn bản" rules={[{ required: true, whitespace: true, message: 'Nhập số văn bản.' }]}>
          <Input maxLength={DOC_LIMITS.number} autoFocus placeholder="Ví dụ 125/TTr-KHTH" />
        </Form.Item>
        <Form.Item name="issuedDate" label="Ngày văn bản" rules={[{ required: true, message: 'Chọn ngày văn bản.' }]}>
          <DatePicker format="DD/MM/YYYY" style={{ width: 200 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
