import { CheckOutlined, CloseOutlined, ReloadOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Empty, Flex, Input, Modal, Space, Spin, Tabs, Typography } from 'antd'
import { useState } from 'react'
import {
  SIGNING_TIME_REASON_MAX,
  SIGNING_TIME_REASON_MIN,
  signingTimeKeys,
  signingTimesApi,
  useSigningTimeList,
  type SigningTime,
} from '../../api/signingTimes'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { SigningTimeDetails, SigningTimeStatusTag } from './SigningTimeDetails'

/**
 * Duyệt thời gian ký (quyết định 176): Trưởng khoa duyệt đề xuất của khoa mình, rồi Phòng KHTH duyệt. Trang không hiện thông tin người
 * bệnh, chỉ số phiếu, tên phiếu, giờ và lý do.
 */
export function SigningTimeApprovalsPage() {
  const [tab, setTab] = useState('cho-duyet')
  const queryClient = useQueryClient()
  return (
    <>
      <PageHeader
        title="Duyệt thời gian ký"
        extra={
          <Button icon={<ReloadOutlined />} onClick={() => void queryClient.invalidateQueries({ queryKey: signingTimeKeys.all })}>
            Tải lại
          </Button>
        }
      />
      <Tabs
        activeKey={tab}
        onChange={setTab}
        destroyOnHidden
        items={[
          { key: 'cho-duyet', label: 'Chờ duyệt', children: <SigningTimeList pending /> },
          { key: 'da-xu-ly', label: 'Đã xử lý', children: <SigningTimeList pending={false} /> },
        ]}
      />
    </>
  )
}

function SigningTimeList({ pending }: { pending: boolean }) {
  const { data, isPending, isError, error } = useSigningTimeList(pending)
  const [deciding, setDeciding] = useState<{ item: SigningTime; approve: boolean } | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const decide = useMutation({
    mutationFn: ({ item, approve, reason }: { item: SigningTime; approve: boolean; reason?: string }) =>
      signingTimesApi.decide(item.id, approve, reason),
    onSuccess: (updated) => {
      setDeciding(null)
      message.success(
        updated.status === 'Rejected'
          ? `Đã không duyệt giờ ký của phiếu ${updated.subjectNumber}.`
          : updated.status === 'PendingPlanning'
            ? `Đã duyệt; phiếu ${updated.subjectNumber} chuyển Phòng KHTH duyệt.`
            : `Đã duyệt; người đề xuất ký được phiếu ${updated.subjectNumber}.`,
      )
    },
    onError: (e) => message.error(errorMessage(e)),
    // Đề xuất có thể vừa được người khác xử lý hoặc bị đóng: luôn tải lại.
    onSettled: () => void queryClient.invalidateQueries({ queryKey: signingTimeKeys.all }),
  })

  if (isPending) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }
  if (isError) {
    return <Alert type="error" showIcon title={errorMessage(error)} />
  }
  if (data.length === 0) {
    return <Empty description={pending ? 'Không có đề xuất nào chờ duyệt.' : 'Chưa có đề xuất nào được xử lý.'} />
  }
  return (
    <Flex vertical gap={12}>
      {data.map((item) => (
        <Card key={item.id} size="small" role="article" aria-label={`Đề xuất của phiếu ${item.subjectNumber}`}>
          <Flex justify="space-between" align="start" gap={12} wrap style={{ marginBottom: 8 }}>
            <div>
              <Typography.Text strong>{item.subjectTitle}</Typography.Text>
              <br />
              <Typography.Text type="secondary">
                {item.subjectNumber} · {item.departmentName} · {item.stepLabel}
              </Typography.Text>
            </div>
            <SigningTimeStatusTag status={item.status} />
          </Flex>
          <SigningTimeDetails item={item} />
          {item.canDecide && (
            <Space wrap style={{ marginTop: 12 }}>
              <Button type="primary" icon={<CheckOutlined />} disabled={decide.isPending} onClick={() => setDeciding({ item, approve: true })}>
                Duyệt
              </Button>
              <Button danger icon={<CloseOutlined />} disabled={decide.isPending} onClick={() => setDeciding({ item, approve: false })}>
                Không duyệt
              </Button>
            </Space>
          )}
        </Card>
      ))}
      {deciding && (
        <DecideModal
          item={deciding.item}
          approve={deciding.approve}
          loading={decide.isPending}
          onDecide={(reason) => decide.mutate({ ...deciding, reason: reason || undefined })}
          onClose={() => setDeciding(null)}
        />
      )}
    </Flex>
  )
}

/** Duyệt: ghi ý kiến nếu muốn (quyết định 178). Không duyệt: bắt buộc lý do. */
function DecideModal({
  item,
  approve,
  loading,
  onDecide,
  onClose,
}: {
  item: SigningTime
  approve: boolean
  loading: boolean
  onDecide: (reason: string) => void
  onClose: () => void
}) {
  const [reason, setReason] = useState('')
  return (
    <Modal
      open
      title={
        approve
          ? `Duyệt giờ ký ${formatDateTime(item.proposedAtUtc)} của phiếu ${item.subjectNumber}?`
          : `Không duyệt giờ ký của phiếu ${item.subjectNumber}`
      }
      okText={approve ? 'Duyệt' : 'Không duyệt'}
      cancelText="Đóng"
      okButtonProps={{ danger: !approve, loading, disabled: !approve && reason.trim().length < SIGNING_TIME_REASON_MIN }}
      onOk={() => onDecide(reason.trim())}
      onCancel={onClose}
    >
      <Input.TextArea
        aria-label={approve ? 'Ý kiến khi duyệt' : 'Lý do không duyệt'}
        placeholder={approve ? 'Ý kiến (không bắt buộc)' : `Lý do (ít nhất ${SIGNING_TIME_REASON_MIN} ký tự)`}
        value={reason}
        maxLength={SIGNING_TIME_REASON_MAX}
        showCount
        autoSize={{ minRows: 3 }}
        onChange={(e) => setReason(e.target.value)}
      />
    </Modal>
  )
}
