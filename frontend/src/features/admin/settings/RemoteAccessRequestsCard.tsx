import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Empty, Flex, Input, Modal, Select, Table, Tag, Typography } from 'antd'
import type { ColumnsType } from 'antd/es/table'
import { useState } from 'react'
import {
  remoteAccessApi,
  settingsKeys,
  useRemoteAccessRequests,
  type RemoteAccessRequestItem,
  type RemoteAccessStatus,
} from '../../../api/settings'
import { errorMessage } from '../../../utils/formErrors'
import { formatDateTime } from '../../../utils/format'

/** Thời hạn quản trị chọn khi duyệt (giờ). Máy chủ nhận 1–720. */
const DURATIONS = [
  { value: 8, label: '8 giờ' },
  { value: 24, label: '1 ngày' },
  { value: 72, label: '3 ngày' },
  { value: 168, label: '7 ngày' },
  { value: 720, label: '30 ngày' },
]

const STATUS: Record<RemoteAccessStatus, { label: string; color?: string }> = {
  Pending: { label: 'Chờ duyệt', color: 'gold' },
  Approved: { label: 'Đang được dùng', color: 'green' },
  Rejected: { label: 'Không duyệt', color: 'red' },
  Revoked: { label: 'Đã thu hồi', color: 'volcano' },
  Expired: { label: 'Hết hạn' },
}

type Action = { kind: 'approve' | 'reject' | 'revoke'; item: RemoteAccessRequestItem }

/**
 * Yêu cầu dùng từ ngoài mạng bệnh viện (quyết định 92): người bị chặn ở trang đăng nhập gửi yêu cầu kèm địa chỉ máy; quản trị duyệt có
 * thời hạn, không duyệt, hoặc thu hồi. Khi còn hạn, đúng tài khoản đó dùng được từ đúng địa chỉ đó.
 */
export function RemoteAccessRequestsCard() {
  const requests = useRemoteAccessRequests()
  const [action, setAction] = useState<Action | null>(null)
  const data = requests.data
  const pendingCount = data?.pending.length ?? 0

  const person = (item: RemoteAccessRequestItem) => (
    <Flex vertical>
      <Typography.Text strong>{item.requesterName}</Typography.Text>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
        Địa chỉ máy: {item.ipAddress}
      </Typography.Text>
    </Flex>
  )

  const pendingColumns: ColumnsType<RemoteAccessRequestItem> = [
    { title: 'Người gửi, địa chỉ máy', key: 'who', render: (_, item) => person(item) },
    { title: 'Lý do', dataIndex: 'reason', key: 'reason' },
    { title: 'Gửi lúc', key: 'at', width: 150, render: (_, item) => formatDateTime(item.requestedAtUtc) },
    {
      title: '',
      key: 'actions',
      width: 210,
      render: (_, item) => (
        <Flex gap={8} wrap>
          <Button type="primary" size="small" onClick={() => setAction({ kind: 'approve', item })}>
            Duyệt
          </Button>
          <Button size="small" danger onClick={() => setAction({ kind: 'reject', item })}>
            Không duyệt
          </Button>
        </Flex>
      ),
    },
  ]

  const activeColumns: ColumnsType<RemoteAccessRequestItem> = [
    { title: 'Người được dùng, địa chỉ máy', key: 'who', render: (_, item) => person(item) },
    { title: 'Lý do', dataIndex: 'reason', key: 'reason' },
    { title: 'Hết hạn', key: 'until', width: 150, render: (_, item) => formatDateTime(item.validUntilUtc) },
    { title: 'Người duyệt', key: 'by', render: (_, item) => item.decidedByName ?? '—' },
    {
      title: '',
      key: 'actions',
      width: 110,
      render: (_, item) => (
        <Button size="small" danger onClick={() => setAction({ kind: 'revoke', item })}>
          Thu hồi
        </Button>
      ),
    },
  ]

  const historyColumns: ColumnsType<RemoteAccessRequestItem> = [
    { title: 'Người gửi, địa chỉ máy', key: 'who', render: (_, item) => person(item) },
    {
      title: 'Kết quả',
      key: 'status',
      width: 130,
      render: (_, item) => <Tag color={STATUS[item.status].color}>{STATUS[item.status].label}</Tag>,
    },
    {
      title: 'Người xử lý, ghi chú',
      key: 'by',
      render: (_, item) => (
        <Flex vertical>
          <span>
            {item.decidedByName ?? '—'} · {formatDateTime(item.decidedAtUtc)}
          </span>
          {item.decisionNote && (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {item.decisionNote}
            </Typography.Text>
          )}
        </Flex>
      ),
    },
  ]

  return (
    <Card
      title={
        <Flex align="center" gap={8}>
          <span>Yêu cầu dùng từ ngoài bệnh viện</span>
          {pendingCount > 0 && <Tag color="gold">{pendingCount} chờ duyệt</Tag>}
        </Flex>
      }
      loading={requests.isPending}
    >
      {requests.isError && <Alert type="error" showIcon title={errorMessage(requests.error)} />}
      {data && (
        <Flex vertical gap={16}>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
            Người bị chặn ở trang đăng nhập bấm <strong>Gửi yêu cầu dùng từ ngoài</strong>. Duyệt thì đúng tài khoản đó dùng được trên
            đúng địa chỉ máy đã gửi, đến hết thời hạn. Nên gọi điện xác nhận với người gửi trước khi duyệt. Địa chỉ được duyệt không
            tính là mạng bệnh viện: không điểm danh được từ đó.
          </Typography.Paragraph>
          <section aria-label="Yêu cầu chờ duyệt">
            <Typography.Title level={5}>Chờ duyệt</Typography.Title>
            <Table
              rowKey="id"
              size="small"
              pagination={false}
              columns={pendingColumns}
              dataSource={data.pending}
              scroll={{ x: 640 }}
              locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Không có yêu cầu chờ duyệt." /> }}
            />
          </section>
          {data.active.length > 0 && (
            <section aria-label="Đang được dùng từ ngoài">
              <Typography.Title level={5}>Đang được dùng từ ngoài</Typography.Title>
              <Table rowKey="id" size="small" pagination={false} columns={activeColumns} dataSource={data.active} scroll={{ x: 720 }} />
            </section>
          )}
          {data.history.length > 0 && (
            <section aria-label="Đã xử lý gần đây">
              <Typography.Title level={5}>Đã xử lý gần đây</Typography.Title>
              <Table
                rowKey="id"
                size="small"
                pagination={{ pageSize: 5, hideOnSinglePage: true }}
                columns={historyColumns}
                dataSource={data.history}
                scroll={{ x: 560 }}
              />
            </section>
          )}
        </Flex>
      )}
      {action && <DecisionModal action={action} onClose={() => setAction(null)} />}
    </Card>
  )
}

const TITLES = { approve: 'Duyệt yêu cầu dùng từ ngoài', reject: 'Không duyệt yêu cầu', revoke: 'Thu hồi quyền dùng từ ngoài' }
const OK_TEXT = { approve: 'Duyệt', reject: 'Không duyệt', revoke: 'Thu hồi' }
const DONE = {
  approve: 'Đã duyệt. Người gửi đăng nhập lại trên máy đó là dùng được.',
  reject: 'Đã ghi không duyệt.',
  revoke: 'Đã thu hồi, có hiệu lực ngay.',
}

function DecisionModal({ action, onClose }: { action: Action; onClose: () => void }) {
  const { kind, item } = action
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [hours, setHours] = useState(24)
  const [note, setNote] = useState('')
  const decide = useMutation({
    mutationFn: () => {
      const trimmed = note.trim() || null
      if (kind === 'approve') {
        return remoteAccessApi.approve(item.id, hours)
      }
      return kind === 'reject' ? remoteAccessApi.reject(item.id, trimmed) : remoteAccessApi.revoke(item.id, trimmed)
    },
    onSuccess: () => {
      message.success(DONE[kind])
      onClose()
    },
    // Dù thành công hay không (ví dụ người khác vừa xử lý), danh sách và số trên menu được tải lại.
    onSettled: () => queryClient.invalidateQueries({ queryKey: settingsKeys.remoteAccessRequests }),
  })

  return (
    <Modal
      open
      title={TITLES[kind]}
      okText={OK_TEXT[kind]}
      cancelText="Hủy"
      okButtonProps={{ danger: kind !== 'approve' }}
      confirmLoading={decide.isPending}
      onOk={() => decide.mutate()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Flex vertical gap={12}>
        <div>
          <div>
            <strong>{item.requesterName}</strong>
          </div>
          <div>Địa chỉ máy: {item.ipAddress}</div>
          <div>Lý do: {item.reason}</div>
        </div>
        {kind === 'approve' ? (
          <label>
            <div style={{ marginBottom: 4 }}>Cho dùng trong</div>
            <Select aria-label="Cho dùng trong" value={hours} onChange={setHours} options={DURATIONS} style={{ width: 160 }} />
          </label>
        ) : (
          <label>
            <div style={{ marginBottom: 4 }}>Ghi chú (không bắt buộc)</div>
            <Input.TextArea aria-label="Ghi chú" rows={2} maxLength={300} value={note} onChange={(e) => setNote(e.target.value)} />
          </label>
        )}
        {decide.isError && <Alert type="error" showIcon title={errorMessage(decide.error)} role="alert" />}
      </Flex>
    </Modal>
  )
}
