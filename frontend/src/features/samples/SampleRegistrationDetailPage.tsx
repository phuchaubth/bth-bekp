import { ArrowLeftOutlined, EditOutlined, FilePdfOutlined, PlusOutlined, StopOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Grid, Input, Modal, Spin, Tag, Typography } from 'antd'
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { sampleApi, sampleKeys, useSampleContext, useSampleRegistration, type SampleRegistration } from '../../api/sampleRegistrations'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { PdfModal } from '../nursing/NursingReportFields'
import { genderLabels } from '../patients/labels'
import { SAMPLE_CREATE_PATH, SAMPLE_LIST_PATH, sampleEditPath } from './sampleAccess'
import { SAMPLE_LIMITS } from './sampleForm'

const dash = (value: string | null | undefined) => value || '—'

/**
 * Chi tiết phiếu đăng ký thông tin người bệnh (quyết định 118): 12 mục của mẫu, đơn vị gửi mẫu, người lập. In phiếu theo mẫu (PDF);
 * tài khoản đơn vị sửa, hủy phiếu của đơn vị mình; bộ phận nhận mẫu hủy phiếu lập nhầm. Phiếu đã hủy giữ lại, có lý do.
 */
export function SampleRegistrationDetailPage() {
  const { id } = useParams()
  const navigate = useNavigate()
  const { data, isPending, error } = useSampleRegistration(id)
  const context = useSampleContext()
  const [pdfOpen, setPdfOpen] = useState(false)
  const [cancelOpen, setCancelOpen] = useState(false)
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

  return (
    <>
      <PageHeader
        title={`Phiếu ${data.number}`}
        extra={
          <Flex gap={8} wrap>
            <BackButton />
            <Button type="primary" icon={<FilePdfOutlined />} onClick={() => setPdfOpen(true)}>
              In phiếu
            </Button>
            {data.canEdit && (
              <Button icon={<EditOutlined />} onClick={() => navigate(sampleEditPath(data.id))}>
                Sửa
              </Button>
            )}
            {data.canCancel && (
              <Button danger icon={<StopOutlined />} onClick={() => setCancelOpen(true)}>
                Hủy phiếu
              </Button>
            )}
            {context.data?.canRegister && (
              <Button icon={<PlusOutlined />} onClick={() => navigate(SAMPLE_CREATE_PATH)}>
                Lập phiếu khác
              </Button>
            )}
          </Flex>
        }
      />
      {data.isCancelled && (
        <Alert
          type="error"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Phiếu đã hủy lúc ${formatDateTime(data.cancelledAtUtc)}${data.cancelledByName ? ` bởi ${data.cancelledByName}` : ''}.`}
          description={`Lý do: ${data.cancelReason ?? ''}`}
        />
      )}
      <Card style={{ maxWidth: 820 }}>
        <Descriptions
          column={1}
          size="small"
          layout={narrow ? 'vertical' : 'horizontal'}
          title={
            <Flex gap={8} align="center" wrap>
              <span>Thông tin người bệnh</span>
              {data.isCancelled ? <Tag color="red">Đã hủy</Tag> : <Tag color="green">Đang dùng</Tag>}
            </Flex>
          }
          styles={narrow ? undefined : { label: { width: 230 } }}
        >
          <Descriptions.Item label="Số phiếu">
            <Typography.Text strong copyable style={{ fontVariantNumeric: 'tabular-nums' }}>
              {data.number}
            </Typography.Text>
          </Descriptions.Item>
          <Descriptions.Item label="Đơn vị gửi mẫu">{`${data.sampleUnitCode} – ${data.sampleUnitName}`}</Descriptions.Item>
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
        </Descriptions>
        {!data.isCancelled && (
          <Typography.Paragraph type="secondary" style={{ marginTop: 16, marginBottom: 0 }}>
            Ghi số phiếu {data.number} kèm mẫu gửi tới bệnh viện để bệnh viện đối chiếu.
          </Typography.Paragraph>
        )}
      </Card>
      <PdfModal
        open={pdfOpen}
        title={`Phiếu đăng ký ${data.number}`}
        fileName={`${data.number}.pdf`}
        queryKey={['sample-registration-pdf', data.id, data.updatedAtUtc]}
        load={() => sampleApi.pdf(data.id)}
        onClose={() => setPdfOpen(false)}
      />
      {cancelOpen && <CancelModal registration={data} onClose={() => setCancelOpen(false)} />}
    </>
  )
}

function BackButton() {
  const navigate = useNavigate()
  return (
    <Button icon={<ArrowLeftOutlined />} onClick={() => navigate(SAMPLE_LIST_PATH)}>
      Danh sách
    </Button>
  )
}

function CancelModal({ registration, onClose }: { registration: SampleRegistration; onClose: () => void }) {
  const [reason, setReason] = useState('')
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const cancel = useMutation({
    mutationFn: () => sampleApi.cancel(registration.id, reason.trim()),
    onSuccess: async (saved) => {
      queryClient.setQueryData(sampleKeys.detail(saved.id), saved)
      await queryClient.invalidateQueries({ queryKey: sampleKeys.lists })
      message.success(`Đã hủy phiếu ${saved.number}.`)
      onClose()
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  return (
    <Modal
      open
      title={`Hủy phiếu ${registration.number}`}
      okText="Hủy phiếu"
      cancelText="Đóng"
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: cancel.isPending }}
      onOk={() => cancel.mutate()}
      onCancel={onClose}
    >
      <Typography.Paragraph>
        Phiếu đã hủy không sửa được nữa và vẫn nằm trong danh sách (ghi rõ đã hủy, người hủy, lý do). Lập nhầm thì hủy rồi lập phiếu mới.
      </Typography.Paragraph>
      <Input.TextArea
        aria-label="Lý do hủy"
        placeholder="Lý do hủy, ví dụ: lập trùng phiếu"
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
