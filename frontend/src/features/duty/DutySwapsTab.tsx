import { SwapOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Popconfirm, Space, Table, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { dutyApi, useDutyMe, useDutySwaps, type DutySwap } from '../../api/duty'
import { formatDateTime } from '../../utils/format'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { formatMonth, swapItemText, useDutySaved, type DutyMonth } from './dutyHelpers'
import { SwapNoteModal, type SwapNoteAction } from './DutyModals'
import { SwapStatusTag } from './DutyParts'

/**
 * Đề nghị đổi trực của tháng: người đề nghị rút được khi chưa xử lý xong; người được đề nghị đồng ý hoặc không; Phòng KHTH duyệt
 * (lịch trực và bảng chấm công đổi theo) hoặc không duyệt có lý do. Phòng KHTH thấy mọi đề nghị, người khác thấy đề nghị có mình.
 */
export function DutySwapsTab({ month, onCreate }: { month: DutyMonth; onCreate: () => void }) {
  const swaps = useDutySwaps(month.year, month.month)
  const me = useDutyMe(month.year, month.month)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const [noting, setNoting] = useState<{ swap: DutySwap; action: SwapNoteAction } | null>(null)
  const onError = (error: unknown) => void message.error(errorMessageWithDetails(error))
  const accept = useMutation({
    mutationFn: (id: string) => dutyApi.acceptSwap(id),
    onSuccess: () => {
      saved()
      void message.success('Đã đồng ý: đề nghị chuyển Phòng KHTH duyệt.')
    },
    onError,
  })
  const cancel = useMutation({
    mutationFn: (id: string) => dutyApi.cancelSwap(id),
    onSuccess: () => {
      saved()
      void message.success('Đã rút đề nghị đổi trực.')
    },
    onError,
  })
  const current = swaps.data && swaps.isPlaceholderData ? [] : (swaps.data ?? [])
  const myRosters = me.data && me.data.year === month.year && me.data.month === month.month ? me.data.rosters : []

  // Bảng vừa màn hình 1366–1440 px (có menu trái); màn hình hẹp hơn thì cuộn ngang, cột thao tác luôn ở bên phải.
  const columns: TableColumnsType<DutySwap> = [
    { title: 'Lịch trực', dataIndex: 'rosterName', width: 140 },
    { title: 'Người đề nghị', dataIndex: 'requesterName', width: 140 },
    { title: 'Đổi với', dataIndex: 'counterpartName', width: 140 },
    {
      title: 'Ngày đổi',
      width: 120,
      render: (_, s) => (
        <>
          {s.items.map((item) => (
            <div key={item.date}>{swapItemText(item)}</div>
          ))}
        </>
      ),
    },
    { title: 'Lý do', dataIndex: 'reason' },
    {
      title: 'Trạng thái',
      width: 200,
      render: (_, s) => (
        <>
          <SwapStatusTag status={s.status} />
          <div>
            <Typography.Text type="secondary">Gửi {formatDateTime(s.createdAtUtc)}</Typography.Text>
          </div>
          {s.answerNote ? <div>Ghi chú người được đề nghị: {s.answerNote}</div> : null}
          {s.decidedByName ? (
            <div>
              <Typography.Text type="secondary">
                {s.decidedByName}, {formatDateTime(s.decidedAtUtc)}
              </Typography.Text>
            </div>
          ) : null}
          {s.decisionNote ? <div>Phòng KHTH: {s.decisionNote}</div> : null}
        </>
      ),
    },
    {
      title: '',
      key: 'actions',
      width: 170,
      fixed: 'right',
      render: (_, s) => (
        <Space size={4} wrap>
          {s.canAccept ? (
            <Popconfirm
              title="Đồng ý đổi trực?"
              description="Đề nghị chuyển Phòng KHTH duyệt; được duyệt thì lịch trực đổi theo."
              okText="Đồng ý"
              cancelText="Không"
              onConfirm={() => accept.mutate(s.id)}
            >
              <Button size="small" type="primary" loading={accept.isPending && accept.variables === s.id}>
                Đồng ý
              </Button>
            </Popconfirm>
          ) : null}
          {s.canDecline ? (
            <Button size="small" danger onClick={() => setNoting({ swap: s, action: 'decline' })}>
              Không đồng ý
            </Button>
          ) : null}
          {s.canApprove ? (
            <Button size="small" type="primary" onClick={() => setNoting({ swap: s, action: 'approve' })}>
              Duyệt
            </Button>
          ) : null}
          {s.canReject ? (
            <Button size="small" danger onClick={() => setNoting({ swap: s, action: 'reject' })}>
              Không duyệt
            </Button>
          ) : null}
          {s.canCancel ? (
            <Popconfirm title="Rút đề nghị đổi trực này?" okText="Rút đề nghị" cancelText="Không" onConfirm={() => cancel.mutate(s.id)}>
              <Button size="small" loading={cancel.isPending && cancel.variables === s.id}>
                Rút đề nghị
              </Button>
            </Popconfirm>
          ) : null}
        </Space>
      ),
    },
  ]

  return (
    <Card
      size="small"
      title={`Đề nghị đổi trực tháng ${formatMonth(month)}`}
      extra={
        <Button icon={<SwapOutlined />} disabled={myRosters.length === 0} onClick={onCreate}>
          Đề nghị đổi trực
        </Button>
      }
    >
      <Typography.Paragraph type="secondary">
        Người có trên lịch trực đã duyệt đề nghị đổi với người cùng lịch; người được đề nghị đồng ý, rồi Phòng KHTH duyệt thì lịch trực và
        bảng chấm công đổi theo.
      </Typography.Paragraph>
      {swaps.isError ? <Alert type="error" showIcon title={errorMessage(swaps.error)} style={{ marginBottom: 12 }} /> : null}
      <Table
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={current}
        loading={swaps.isFetching && current.length === 0}
        pagination={false}
        scroll={{ x: 1060 }}
        locale={{ emptyText: 'Không có đề nghị đổi trực trong tháng.' }}
      />
      {noting ? <SwapNoteModal swap={noting.swap} action={noting.action} onClose={() => setNoting(null)} /> : null}
    </Card>
  )
}
