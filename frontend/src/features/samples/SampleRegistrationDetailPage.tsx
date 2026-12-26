import {
  ArrowLeftOutlined,
  CopyOutlined,
  EditOutlined,
  FilePdfOutlined,
  InboxOutlined,
  PlusOutlined,
  RollbackOutlined,
  StopOutlined,
} from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Grid, Input, Modal, Popconfirm, Spin, Typography } from 'antd'
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import {
  sampleApi,
  sampleKeys,
  useSampleContext,
  useSampleRegistration,
  type SampleContext,
  type SampleRegistration,
} from '../../api/sampleRegistrations'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { PdfModal } from '../nursing/NursingReportFields'
import { genderLabels } from '../patients/labels'
import { SampleStatusTag } from './SampleStatusTag'
import { SAMPLE_CREATE_PATH, SAMPLE_LIST_PATH, sampleEditPath } from './sampleAccess'
import { SAMPLE_LIMITS, type SampleCopyState } from './sampleForm'
import { validHoursText } from './sampleStatus'

const dash = (value: string | null | undefined) => value || '—'

type ReasonAction = 'cancel' | 'undoReceive'

/**
 * Chi tiết phiếu đăng ký thông tin người bệnh (quyết định 118): 12 mục của mẫu, đơn vị gửi mẫu, người lập. In phiếu theo mẫu (PDF);
 * tài khoản đơn vị sửa phiếu còn chờ nhận mẫu, thu hồi phiếu khi bệnh viện chưa nhận mẫu; người quản lý của bệnh viện thu hồi phiếu
 * lập nhầm. Quyết định 119: trạng thái, hạn nhận mẫu; người có quyền nhận mẫu ghi nhận mẫu, người quản lý hủy nhận mẫu ghi nhầm (có
 * lý do). Phiếu quá hạn, đã thu hồi: đơn vị lập phiếu mới từ dữ liệu của phiếu này.
 */
export function SampleRegistrationDetailPage() {
  const { id } = useParams()
  const navigate = useNavigate()
  const { data, isPending, error } = useSampleRegistration(id)
  const context = useSampleContext()
  const [pdfOpen, setPdfOpen] = useState(false)
  const [reasonAction, setReasonAction] = useState<ReasonAction | null>(null)
  const receive = useReceive()
  // Điện thoại: tên mục nằm trên, giá trị nằm dưới để số phiếu, số căn cước, số điện thoại không bị ngắt giữa chừng.
  const narrow = Grid.useBreakpoint().sm === false

  if (error) {
    return (
      <>
        <PageHeader title="Phiếu đăng ký" extra={<BackButton />} />
        <Alert type="error" showIcon title={errorMessage(error)} />
      </>
    )
  }

  if (isPending || !data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const canRegister = context.data?.canRegister ?? false
  const validHours = context.data?.validHours
  // Phiếu không còn giá trị nhận mẫu: đơn vị lập phiếu mới, điền sẵn dữ liệu của phiếu này.
  const canCopy = canRegister && (data.status === 'Expired' || data.status === 'Cancelled')

  return (
    <>
      <PageHeader
        title={`Phiếu ${data.number}`}
        extra={
          <Flex gap={8} wrap>
            <BackButton />
            {data.canReceive && (
              <Popconfirm
                title="Ghi nhận đã nhận mẫu theo phiếu này?"
                description={`${data.fullName} · ${data.sampleUnitCode}`}
                okText="Nhận mẫu"
                cancelText="Đóng"
                onConfirm={() => receive.mutate(data.id)}
              >
                <Button type="primary" icon={<InboxOutlined />} loading={receive.isPending}>
                  Nhận mẫu
                </Button>
              </Popconfirm>
            )}
            <Button type={data.canReceive ? 'default' : 'primary'} icon={<FilePdfOutlined />} onClick={() => setPdfOpen(true)}>
              In phiếu
            </Button>
            {data.canEdit && (
              <Button icon={<EditOutlined />} onClick={() => navigate(sampleEditPath(data.id))}>
                Sửa
              </Button>
            )}
            {data.canCancel && (
              <Button danger icon={<StopOutlined />} onClick={() => setReasonAction('cancel')}>
                Thu hồi phiếu
              </Button>
            )}
            {data.canUndoReceive && (
              <Button danger icon={<RollbackOutlined />} onClick={() => setReasonAction('undoReceive')}>
                Hủy nhận mẫu
              </Button>
            )}
            {canCopy && (
              <Button
                icon={<CopyOutlined />}
                onClick={() => navigate(SAMPLE_CREATE_PATH, { state: { copyOf: data.id } satisfies SampleCopyState })}
              >
                Lập phiếu mới từ phiếu này
              </Button>
            )}
            {canRegister && (
              <Button icon={<PlusOutlined />} onClick={() => navigate(SAMPLE_CREATE_PATH)}>
                Lập phiếu khác
              </Button>
            )}
          </Flex>
        }
      />
      <StatusAlert registration={data} context={context.data} />
      <Card style={{ maxWidth: 820 }}>
        <Descriptions
          column={1}
          size="small"
          layout={narrow ? 'vertical' : 'horizontal'}
          title={
            <Flex gap={8} align="center" wrap>
              <span>Thông tin người bệnh</span>
              <SampleStatusTag status={data.status} />
            </Flex>
          }
          styles={narrow ? undefined : { label: { width: 230 } }}
        >
          <Descriptions.Item label="Số phiếu">
            <Typography.Text strong copyable style={{ fontVariantNumeric: 'tabular-nums' }}>
              {data.number}
            </Typography.Text>
          </Descriptions.Item>
          <Descriptions.Item label="Đơn vị gửi mẫu">
            {`${data.sampleUnitCode} – ${data.sampleUnitName}${data.sampleUnitIsActive ? '' : ' (ngưng dùng)'}`}
          </Descriptions.Item>
          <Descriptions.Item label="1. Họ và tên">
            <Typography.Text strong>{data.fullName}</Typography.Text>
          </Descriptions.Item>
          <Descriptions.Item label="2. Giới tính">{genderLabels[data.gender]}</Descriptions.Item>
          <Descriptions.Item label="3. Ngày sinh">{formatDate(data.dateOfBirth)}</Descriptions.Item>
          <Descriptions.Item label="4. Dân tộc">{data.ethnicity}</Descriptions.Item>
          <Descriptions.Item label="5. Tôn giáo">{data.religion}</Descriptions.Item>
          <Descriptions.Item label="6. Trình độ văn hóa">{dash(data.educationLevel)}</Descriptions.Item>
          <Descriptions.Item label="7. Số căn cước/số hộ chiếu">{dash(data.citizenId)}</Descriptions.Item>
          <Descriptions.Item label="8. Mã thẻ Bảo hiểm y tế">{dash(data.healthInsuranceNumber)}</Descriptions.Item>
          <Descriptions.Item label="9. Nghề nghiệp">{dash(data.occupation)}</Descriptions.Item>
          <Descriptions.Item label="10. Địa chỉ thường trú">{data.permanentAddress}</Descriptions.Item>
          <Descriptions.Item label="11. Chỗ ở hiện nay">{dash(data.currentAddress)}</Descriptions.Item>
          <Descriptions.Item label="12. Số điện thoại liên lạc">{data.phoneNumber}</Descriptions.Item>
          <Descriptions.Item label="Người lập">{`${data.createdByName}, ${formatDateTime(data.createdAtUtc)}`}</Descriptions.Item>
          {data.updatedAtUtc !== data.createdAtUtc && !data.isCancelled && (
            <Descriptions.Item label="Sửa lần cuối">{formatDateTime(data.updatedAtUtc)}</Descriptions.Item>
          )}
          {(data.status === 'Pending' || data.status === 'Expired') && (
            <Descriptions.Item label="Hạn nhận mẫu">
              {formatDateTime(data.receiveDeadlineUtc)}
              {validHours ? ` (${validHoursText(validHours)})` : ''}
            </Descriptions.Item>
          )}
          {data.receivedAtUtc && (
            <Descriptions.Item label="Nhận mẫu">{`${formatDateTime(data.receivedAtUtc)}${data.receivedByName ? `, ${data.receivedByName}` : ''}`}</Descriptions.Item>
          )}
        </Descriptions>
        {data.status === 'Pending' && (
          <Typography.Paragraph type="secondary" style={{ marginTop: 16, marginBottom: 0 }}>
            Ghi số phiếu {data.number} kèm mẫu gửi tới bệnh viện để bệnh viện đối chiếu. Bệnh viện nhận mẫu theo phiếu này đến{' '}
            {formatDateTime(data.receiveDeadlineUtc)}.
          </Typography.Paragraph>
        )}
      </Card>
      <PdfModal
        open={pdfOpen}
        title={`Phiếu đăng ký ${data.number}`}
        fileName={`${data.number}.pdf`}
        // Bản in ghi trạng thái (hạn nhận mẫu, đã nhận mẫu, đã thu hồi, quá hạn): đổi trạng thái thì tạo lại PDF.
        queryKey={['sample-registration-pdf', data.id, data.updatedAtUtc, data.status, data.receivedAtUtc, data.cancelledAtUtc]}
        load={() => sampleApi.pdf(data.id)}
        onClose={() => setPdfOpen(false)}
      />
      {reasonAction && <ReasonModal action={reasonAction} registration={data} onClose={() => setReasonAction(null)} />}
    </>
  )
}

/** Thông báo theo trạng thái: đã thu hồi (lý do), quá hạn (việc cần làm), đã nhận mẫu; đơn vị đã ngưng dùng khi còn chờ nhận mẫu. */
function StatusAlert({ registration: r, context }: { registration: SampleRegistration; context: SampleContext | undefined }) {
  const style = { marginBottom: 16, maxWidth: 820 }
  const unitAccount = context?.canRegister ?? false
  switch (r.status) {
    case 'Cancelled':
      return (
        <Alert
          type="error"
          showIcon
          style={style}
          title={`Phiếu đã thu hồi lúc ${formatDateTime(r.cancelledAtUtc)}${r.cancelledByName ? ` bởi ${r.cancelledByName}` : ''}.`}
          description={`Lý do: ${r.cancelReason ?? ''}`}
        />
      )
    case 'Expired':
      return (
        <Alert
          type="warning"
          showIcon
          style={style}
          title={`Phiếu đã quá hạn nhận mẫu từ ${formatDateTime(r.receiveDeadlineUtc)}: bệnh viện không nhận mẫu theo phiếu này.`}
          description={
            unitAccount
              ? 'Nếu vẫn gửi mẫu: bấm Lập phiếu mới từ phiếu này, kiểm tra lại thông tin rồi lưu, ghi số phiếu mới kèm mẫu. Thu hồi phiếu này nếu không dùng nữa.'
              : 'Đề nghị đơn vị gửi mẫu lập phiếu mới rồi ghi số phiếu mới kèm mẫu.'
          }
        />
      )
    case 'Received':
      return (
        <Alert
          type="success"
          showIcon
          style={style}
          title={`Bệnh viện đã nhận mẫu lúc ${formatDateTime(r.receivedAtUtc)}${r.receivedByName ? ` (${r.receivedByName})` : ''}.`}
          description={unitAccount ? 'Phiếu đã nhận mẫu không sửa, không thu hồi được nữa.' : undefined}
        />
      )
    default:
      return !r.sampleUnitIsActive && context?.canReadAll ? (
        <Alert
          type="warning"
          showIcon
          style={style}
          title="Đơn vị gửi mẫu đã ngưng dùng. Phiếu lập trước khi ngưng vẫn nhận mẫu được khi còn hạn."
        />
      ) : null
  }
}

function BackButton() {
  const navigate = useNavigate()
  return (
    <Button icon={<ArrowLeftOutlined />} onClick={() => navigate(SAMPLE_LIST_PATH)}>
      Danh sách
    </Button>
  )
}

/** Cập nhật phiếu vừa đổi trạng thái (không tải lại chi tiết: mỗi lần tải có ghi nhật ký người xem) và làm mới danh sách. */
function useSavedRegistration() {
  const queryClient = useQueryClient()
  return async (saved: SampleRegistration) => {
    queryClient.setQueryData(sampleKeys.detail(saved.id), saved)
    await queryClient.invalidateQueries({ queryKey: sampleKeys.lists })
  }
}

function useReceive() {
  const { message } = App.useApp()
  const saved = useSavedRegistration()
  return useMutation({
    mutationFn: (id: string) => sampleApi.receive(id),
    onSuccess: async (registration) => {
      await saved(registration)
      message.success(`Đã nhận mẫu theo phiếu ${registration.number}.`)
    },
    onError: (e) => message.error(errorMessage(e)),
  })
}

const reasonTexts: Record<
  ReasonAction,
  { title: string; okText: string; intro: string; label: string; placeholder: string; done: string }
> = {
  cancel: {
    title: 'Thu hồi phiếu',
    okText: 'Thu hồi phiếu',
    intro:
      'Phiếu đã thu hồi không sửa, không nhận mẫu được nữa và vẫn nằm trong danh sách (ghi rõ đã thu hồi, người thu hồi, lý do). Lập nhầm thì thu hồi rồi lập phiếu mới.',
    label: 'Lý do thu hồi',
    placeholder: 'Lý do thu hồi, ví dụ: lập trùng phiếu, người bệnh không gửi mẫu nữa',
    done: 'Đã thu hồi phiếu',
  },
  undoReceive: {
    title: 'Hủy nhận mẫu phiếu',
    okText: 'Hủy nhận mẫu',
    intro:
      'Dùng khi đã ghi nhận mẫu nhầm phiếu. Phiếu trở lại chờ nhận mẫu (hoặc quá hạn nếu đã qua hạn nhận mẫu); nhật ký ghi lý do, người và giờ đã nhận mẫu.',
    label: 'Lý do hủy nhận mẫu',
    placeholder: 'Lý do, ví dụ: ghi nhận nhầm phiếu của người bệnh khác',
    done: 'Đã hủy nhận mẫu phiếu',
  },
}

/** Thu hồi phiếu, hủy nhận mẫu: phải ghi lý do. */
function ReasonModal({ action, registration, onClose }: { action: ReasonAction; registration: SampleRegistration; onClose: () => void }) {
  const [reason, setReason] = useState('')
  const { message } = App.useApp()
  const saved = useSavedRegistration()
  const texts = reasonTexts[action]
  const submit = useMutation({
    mutationFn: () =>
      action === 'cancel' ? sampleApi.cancel(registration.id, reason.trim()) : sampleApi.undoReceive(registration.id, reason.trim()),
    onSuccess: async (result) => {
      await saved(result)
      message.success(`${texts.done} ${result.number}.`)
      onClose()
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  return (
    <Modal
      open
      title={`${texts.title} ${registration.number}`}
      okText={texts.okText}
      cancelText="Đóng"
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: submit.isPending }}
      onOk={() => submit.mutate()}
      onCancel={onClose}
    >
      <Typography.Paragraph>{texts.intro}</Typography.Paragraph>
      <Input.TextArea
        aria-label={texts.label}
        placeholder={texts.placeholder}
        value={reason}
        maxLength={SAMPLE_LIMITS.cancelReason}
        showCount
        onChange={(e) => setReason(e.target.value)}
        autoSize={{ minRows: 3 }}
        // Chừa chỗ cho số ký tự hiện dưới ô nhập, không đè lên hàng nút.
        style={{ marginBottom: 24 }}
      />
    </Modal>
  )
}
