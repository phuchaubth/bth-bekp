import { ClockCircleOutlined, EllipsisOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, DatePicker, Dropdown, Flex, Form, Input, Modal, Popconfirm, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  SIGNING_TIME_REASON_MAX,
  SIGNING_TIME_REASON_MIN,
  isSigningTimePending,
  signingTimeKeys,
  signingTimesApi,
  type SigningTimeSubject,
  type SubjectSigningTimes,
} from '../../api/signingTimes'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { SigningTimeDetails, SigningTimeStatusTag } from './SigningTimeDetails'

/**
 * Đề xuất thời gian ký, nằm trong menu "Thao tác khác" cạnh nút ký: bệnh viện yêu cầu không bày sẵn nút. Chỉ có khi người đang đăng nhập đang đến lượt ký
 * và chưa có đề xuất.
 */
export function ProposeSigningTimeButton({
  subject,
  subjectId,
  data,
  disabled,
}: {
  subject: SigningTimeSubject
  subjectId: string
  data: SubjectSigningTimes | undefined
  disabled?: boolean
}) {
  const [open, setOpen] = useState(false)
  if (!data?.canPropose || !data.earliestAtUtc) {
    return null
  }
  return (
    <>
      <Dropdown
        disabled={disabled}
        trigger={['click']}
        placement="bottomRight"
        menu={{
          items: [{ key: 'propose', icon: <ClockCircleOutlined />, label: 'Đề xuất thời gian ký' }],
          onClick: () => setOpen(true),
        }}
      >
        <Button icon={<EllipsisOutlined />} aria-label="Thao tác khác" />
      </Dropdown>
      {open && (
        <ProposeModal subject={subject} subjectId={subjectId} earliestAtUtc={data.earliestAtUtc} backdateMinutes={data.backdateMinutes} onClose={() => setOpen(false)} />
      )}
    </>
  )
}

function ProposeModal({
  subject,
  subjectId,
  earliestAtUtc,
  backdateMinutes,
  onClose,
}: {
  subject: SigningTimeSubject
  subjectId: string
  earliestAtUtc: string
  backdateMinutes: number
  onClose: () => void
}) {
  const [form] = Form.useForm<{ proposedAt: Dayjs; reason: string }>()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const earliest = dayjs(earliestAtUtc).startOf('minute')
  const create = useMutation({
    mutationFn: ({ proposedAt, reason }: { proposedAt: Dayjs; reason: string }) =>
      signingTimesApi.create({ subject, subjectId, proposedAt: proposedAt.startOf('minute').toISOString(), reason: reason.trim() }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: signingTimeKeys.all })
      message.success('Đã gửi đề xuất. Trưởng khoa rồi Phòng KHTH duyệt xong thì bạn ký được.')
      onClose()
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  return (
    <Modal
      open
      title="Đề xuất thời gian ký"
      okText="Gửi đề xuất"
      cancelText="Đóng"
      okButtonProps={{ loading: create.isPending }}
      onOk={() => form.submit()}
      onCancel={onClose}
    >
      <Typography.Paragraph>
        Dùng khi quên ký, ký trễ. <strong>Trưởng khoa</strong> duyệt trước, <strong>Phòng KHTH</strong> duyệt sau; trong lúc chờ duyệt
        bạn chưa ký được. Bản in ghi giờ được duyệt; giờ ký thực tế, lý do và người duyệt vẫn lưu trong phần mềm.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" onFinish={(values) => create.mutate(values)}>
        <Form.Item
          name="proposedAt"
          label="Thời gian ký"
          extra={`Từ ${formatDateTime(earliestAtUtc)} đến hiện tại.${backdateMinutes > 0 ? ` Chỉ được lùi tối đa ${backdateMinutes} phút.` : ''}`}
          rules={[
            { required: true, message: 'Chọn thời gian ký.' },
            {
              validator: (_, value?: Dayjs) =>
                !value || (!value.startOf('minute').isBefore(earliest) && !value.isAfter(dayjs()))
                  ? Promise.resolve()
                  : Promise.reject(new Error(`Chọn từ ${formatDateTime(earliestAtUtc)} đến hiện tại.`)),
            },
          ]}
        >
          <DatePicker
            showTime={{ format: 'HH:mm' }}
            format="DD/MM/YYYY HH:mm"
            minDate={earliest}
            maxDate={dayjs()}
            style={{ width: '100%' }}
          />
        </Form.Item>
        <Form.Item
          name="reason"
          label="Lý do"
          required
          rules={[
            {
              validator: (_, value?: string) =>
                (value ?? '').trim().length >= SIGNING_TIME_REASON_MIN
                  ? Promise.resolve()
                  : Promise.reject(new Error(`Ghi lý do, ít nhất ${SIGNING_TIME_REASON_MIN} ký tự.`)),
            },
          ]}
        >
          <Input.TextArea maxLength={SIGNING_TIME_REASON_MAX} showCount autoSize={{ minRows: 3 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Hạn ký (quyết định 178), thứ tự thời gian (quyết định 185, 186): chặn thì phải đề xuất và được duyệt; cảnh báo thì xác nhận chịu trách nhiệm lúc ký. */
function SigningLimitAlert({ data }: { data: SubjectSigningTimes }) {
  const { limit, current, canPropose, orderIssue, orderBlocks } = data
  if (current || (!limit && !orderIssue)) {
    return null
  }
  const next = canPropose
    ? 'Bấm nút ⋯ cạnh nút ký → Đề xuất thời gian ký, Trưởng khoa rồi Phòng KHTH duyệt thì ký được.'
    : 'Cần đề xuất thời gian ký và được duyệt, nhưng tài khoản của bạn chưa có quyền đề xuất: báo quản trị cấp quyền.'
  if (orderIssue && orderBlocks) {
    return <Alert type="error" showIcon title={`${orderIssue}: chưa ký được`} description={next} />
  }
  // Quá hạn ký thì chưa ký được, báo trước.
  if (orderIssue && !limit?.blocked) {
    return (
      <Alert
        type="warning"
        showIcon
        title={`Sai thứ tự thời gian: ${orderIssue}`}
        description="Vẫn ký được: khi ký, bạn phải xác nhận chịu trách nhiệm."
      />
    )
  }
  if (!limit) {
    return null
  }
  const start = `lúc ${limit.fromEncounter ? 'tiếp nhận' : 'lập phiếu'} (${formatDateTime(limit.startAtUtc)})`
  if (!limit.overdue) {
    return <Alert type="info" showIcon title={`Ký trước ${formatDateTime(limit.deadlineAtUtc)}, trong ${limit.minutes} phút từ ${start}.`} />
  }
  return limit.blocked ? (
    <Alert type="error" showIcon title={`Quá hạn ký: đã quá ${limit.minutes} phút từ ${start}`} description={next} />
  ) : (
    <Alert
      type="warning"
      showIcon
      title={`Phiếu lập đã quá ${limit.minutes} phút`}
      description={`Khi ký, hạn được tính theo giờ tiếp nhận của lượt bạn chọn; quá hạn thì chưa ký được. ${next}`}
    />
  )
}

/** Tình trạng đề xuất của tôi và mọi đề xuất của phiếu (người xem được phiếu thì xem được). */
export function SigningTimePanel({ data }: { data: SubjectSigningTimes | undefined }) {
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const withdraw = useMutation({
    mutationFn: signingTimesApi.withdraw,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: signingTimeKeys.all })
      message.success('Đã rút đề xuất.')
    },
    onError: (e) => message.error(errorMessage(e)),
  })
  if (!data) {
    return null
  }
  const limitAlert = <SigningLimitAlert data={data} />
  if (data.items.length === 0) {
    return limitAlert
  }

  const current = data.current
  // Quá hạn ký thì rút đề xuất rồi cũng không ký ngay được.
  const overdue = !!data.limit?.overdue || (!!data.orderIssue && !!data.orderBlocks)
  return (
    <>
      {limitAlert}
      <Card title="Thời gian ký được đề xuất">
        <Flex vertical gap={16}>
          {current && (
            <Alert
              type={isSigningTimePending(current) ? 'warning' : 'success'}
              showIcon
              title={
                isSigningTimePending(current)
                  ? `Đề xuất của bạn đang chờ ${current.status === 'PendingDepartment' ? 'Trưởng khoa' : 'Phòng KHTH'} duyệt: chưa ký được`
                  : `Đã duyệt: bạn ký thì phiếu ghi giờ ${formatDateTime(current.proposedAtUtc)}`
              }
              description={
                current.canWithdraw && (
                  <Flex vertical gap={8} align="flex-start">
                    {isSigningTimePending(current) && !overdue && 'Muốn ký ngay theo giờ thực tế thì rút đề xuất.'}
                    <Popconfirm
                      title="Rút đề xuất thời gian ký?"
                      description={overdue ? 'Phiếu đang phải được duyệt mới ký được: sau khi rút phải đề xuất lại mới ký được.' : 'Sau khi rút, bạn ký theo giờ thực tế hoặc đề xuất lại.'}
                      okText="Rút đề xuất"
                      cancelText="Không"
                      onConfirm={() => withdraw.mutate(current.id)}
                    >
                      <Button size="small" loading={withdraw.isPending}>
                        Rút đề xuất
                      </Button>
                    </Popconfirm>
                  </Flex>
                )
              }
            />
          )}
          {data.items.map((item) => (
            <div key={item.id}>
              <Flex gap={8} align="center" wrap style={{ marginBottom: 8 }}>
                <Typography.Text strong>{item.stepLabel}</Typography.Text>
                <SigningTimeStatusTag status={item.status} />
              </Flex>
              <SigningTimeDetails item={item} />
            </div>
          ))}
        </Flex>
      </Card>
    </>
  )
}
