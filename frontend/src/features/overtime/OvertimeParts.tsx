import { WarningOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Popconfirm, Space, Table, Tag, Typography, type TableColumnsType, type TableProps } from 'antd'
import {
  OVERTIME_COMPENSATION_LABELS,
  OVERTIME_COUNT_STATE_LABELS,
  OVERTIME_LEVEL_LABELS,
  OVERTIME_STATUS_COLORS,
  OVERTIME_STATUS_LABELS,
  describeOvertimeDuty,
  describeOvertimeExcess,
  describeRegularOverlap,
  formatCountedRange,
  formatOvertimeDuration,
  formatOvertimeHours,
  formatOvertimeWindow,
  overtimeApi,
  useOvertimeMine,
  type OvertimeRequest,
  type OvertimeStatus,
  type OvertimeWarnings,
} from '../../api/overtime'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { approvedMinutes, describeOvertimeMinutes, formatOvertimeDate, useOvertimeSaved } from './overtimeHelpers'

const small = { fontSize: 12 }

export function OvertimeStatusTag({ status }: { status: OvertimeStatus }) {
  return <Tag color={OVERTIME_STATUS_COLORS[status]}>{OVERTIME_STATUS_LABELS[status]}</Tag>
}

/**
 * Giờ được tính theo điểm danh của đề nghị chờ duyệt, đã duyệt: khoảng được tính (giao khoảng đề nghị với thời gian có mặt), số giờ làm
 * tròn xuống 15 phút, tách loại ngày và ban ngày, ban đêm; "Tạm tính" khi còn nhận lượt điểm danh.
 */
export function OvertimeCountCell({ request }: { request: OvertimeRequest }) {
  const count = request.count
  if (!count || request.status === 'Rejected' || request.status === 'Cancelled') {
    return <Typography.Text type="secondary">—</Typography.Text>
  }
  if (count.state !== 'Counted') {
    return count.final ? (
      <Space orientation="vertical" size={0}>
        <Typography.Text type={request.status === 'Approved' ? 'warning' : 'secondary'}>0 giờ</Typography.Text>
        <Typography.Text type="secondary" style={small}>
          {OVERTIME_COUNT_STATE_LABELS[count.state]}
        </Typography.Text>
      </Space>
    ) : (
      <Space orientation="vertical" size={0}>
        <Typography.Text type="secondary">Chưa có giờ</Typography.Text>
        <Typography.Text type="secondary" style={small}>
          Tính theo điểm danh khi làm xong
        </Typography.Text>
      </Space>
    )
  }
  return (
    <Space orientation="vertical" size={0}>
      <span>
        <strong>{formatOvertimeHours(count.minutes.total)} giờ</strong>
        {count.final ? null : (
          <Tag style={{ marginLeft: 6 }} title="Còn nhận lượt điểm danh: số giờ có thể thay đổi">
            Tạm tính
          </Tag>
        )}
      </span>
      {count.from && count.to ? (
        <Typography.Text type="secondary" style={small}>
          Có mặt {formatCountedRange(count.from, count.to)}
        </Typography.Text>
      ) : null}
      {describeOvertimeMinutes(count.minutes).map((text) => (
        <Typography.Text key={text} type="secondary" style={small}>
          {text}
        </Typography.Text>
      ))}
    </Space>
  )
}

/** Cảnh báo của đề nghị: lịch trực trùng ngày (chữ đỏ), vượt mức cảnh báo, trùng giờ hành chính. */
export function OvertimeWarningList({ warnings }: { warnings: OvertimeWarnings | null }) {
  const lines = warnings
    ? [
        ...warnings.duties.map((d) => ({ key: `d-${d.date}-${d.code}`, text: describeOvertimeDuty(d), danger: true })),
        ...warnings.excesses.map((e) => ({ key: `e-${e.kind}`, text: describeOvertimeExcess(e), danger: false })),
        ...(warnings.regularOverlap ? [{ key: 'r', text: describeRegularOverlap(warnings.regularOverlap), danger: false }] : []),
      ]
    : []
  if (lines.length === 0) {
    return <Typography.Text type="secondary">—</Typography.Text>
  }
  return (
    <Space orientation="vertical" size={2}>
      {lines.map((line) => (
        <Typography.Text key={line.key} type={line.danger ? 'danger' : 'warning'} style={small}>
          <WarningOutlined /> {line.text}
        </Typography.Text>
      ))}
    </Space>
  )
}

function StatusCell({ request }: { request: OvertimeRequest }) {
  return (
    <Space orientation="vertical" size={0}>
      <OvertimeStatusTag status={request.status} />
      {request.status === 'Pending' ? (
        <Typography.Text type="secondary" style={small}>
          {OVERTIME_LEVEL_LABELS[request.level]}
        </Typography.Text>
      ) : null}
      {request.decidedByName ? (
        <Typography.Text type="secondary" style={small}>
          {request.status === 'Rejected' ? 'Không duyệt' : 'Duyệt'}: {request.decidedByName}, {formatDateTime(request.decidedAtUtc)}
        </Typography.Text>
      ) : null}
      {request.decidedOverLimit ? (
        <Tag color="orange" style={{ marginTop: 2 }}>
          Duyệt khi vượt mức
        </Tag>
      ) : null}
      {request.decisionNote ? (
        <Typography.Text style={small}>
          {request.status === 'Rejected' ? 'Lý do' : request.decidedOverLimit ? 'Lý do duyệt' : 'Ý kiến'}: {request.decisionNote}
        </Typography.Text>
      ) : null}
      {request.cancelledByName ? (
        <Typography.Text type="secondary" style={small}>
          Hủy: {request.cancelledByName}, {formatDateTime(request.cancelledAtUtc)}
        </Typography.Text>
      ) : null}
    </Space>
  )
}

/**
 * Bảng đề nghị làm thêm giờ dùng chung: đề nghị của khoa, chờ tôi duyệt, chi tiết bảng tổng hợp, làm thêm giờ của tôi. Nút Duyệt, Không
 * duyệt, Hủy hiện theo quyền máy chủ trả về từng đề nghị.
 */
/**
 * Độ rộng cột (px). Cột nội dung có độ rộng riêng: không có thì bảng chỉ để cho cột này phần còn lại sau các cột khác (màn hình 1600 px
 * còn chưa tới 100 px, chữ xuống dòng từng từ). Tổng các cột, cả ô chọn, vừa khung trang ở màn hình 1600 px; màn hình rộng hơn thì
 * các cột giãn theo tỉ lệ.
 */
const COLUMN_WIDTH = { date: 150, person: 180, content: 240, status: 180, count: 170, warnings: 180, actions: 120 }

export function OvertimeRequestTable({
  requests,
  loading,
  showPerson = true,
  showDepartment = false,
  showWarnings = true,
  emptyText,
  selectedIds,
  onSelect,
  onDecide,
  onCancel,
  pagination = false,
}: {
  requests: OvertimeRequest[]
  loading?: boolean
  showPerson?: boolean
  showDepartment?: boolean
  /** Cột cảnh báo (lịch trực, vượt mức, trùng giờ hành chính): máy chủ chỉ trả cảnh báo ở đề nghị của khoa, chờ duyệt. */
  showWarnings?: boolean
  emptyText: string
  /** Có: chọn nhiều đề nghị để duyệt cùng lúc. */
  selectedIds?: string[]
  onSelect?: (ids: string[]) => void
  onDecide?: (requests: OvertimeRequest[], approve: boolean) => void
  onCancel?: (request: OvertimeRequest) => void
  pagination?: TableProps<OvertimeRequest>['pagination']
}) {
  const hasActions = (onDecide && requests.some((r) => r.canDecide)) || (onCancel && requests.some((r) => r.canCancel))
  const columns: TableColumnsType<OvertimeRequest> = [
    {
      title: 'Ngày, giờ',
      width: COLUMN_WIDTH.date,
      render: (_, r) => (
        <Space orientation="vertical" size={0}>
          <span>{formatOvertimeDate(r.date)}</span>
          <strong>{formatOvertimeWindow(r.startTime, r.endTime)}</strong>
          <Typography.Text type="secondary" style={small}>
            Dự kiến {formatOvertimeDuration(r.plannedMinutes)}
          </Typography.Text>
          {r.isLate ? (
            <Tag color="orange" title="Lập sau khi đã bắt đầu làm (việc đột xuất)">
              Lập sau
            </Tag>
          ) : null}
        </Space>
      ),
    },
    ...(showPerson || showDepartment
      ? [
          {
            title: showPerson ? 'Người làm thêm' : 'Khoa/phòng lập',
            width: COLUMN_WIDTH.person,
            render: (_: unknown, r: OvertimeRequest) => (
              <Space orientation="vertical" size={0}>
                {showPerson ? <span>{r.fullName}</span> : null}
                {showPerson && r.title ? (
                  <Typography.Text type="secondary" style={small}>
                    {r.title}
                  </Typography.Text>
                ) : null}
                {showDepartment ? (
                  showPerson ? (
                    <Typography.Text type="secondary" style={small}>
                      {r.departmentName}
                    </Typography.Text>
                  ) : (
                    <span>{r.departmentName}</span>
                  )
                ) : null}
              </Space>
            ),
          },
        ]
      : []),
    {
      title: 'Nội dung công việc',
      width: COLUMN_WIDTH.content,
      render: (_, r) => (
        <Space orientation="vertical" size={2}>
          <span style={{ whiteSpace: 'pre-wrap' }}>{r.content}</span>
          <span>
            <Tag color={r.compensation === 'Pay' ? 'blue' : 'purple'}>{OVERTIME_COMPENSATION_LABELS[r.compensation]}</Tag>
            <Typography.Text type="secondary" style={small}>
              Lập: {r.createdByName}, {formatDateTime(r.createdAtUtc)}
            </Typography.Text>
          </span>
        </Space>
      ),
    },
    { title: 'Trạng thái', width: COLUMN_WIDTH.status, render: (_, r) => <StatusCell request={r} /> },
    { title: 'Giờ được tính', width: COLUMN_WIDTH.count, render: (_, r) => <OvertimeCountCell request={r} /> },
    ...(showWarnings
      ? [
          {
            title: 'Cảnh báo',
            width: COLUMN_WIDTH.warnings,
            render: (_: unknown, r: OvertimeRequest) =>
              r.status === 'Pending' || r.status === 'Approved' ? <OvertimeWarningList warnings={r.warnings} /> : null,
          },
        ]
      : []),
    ...(hasActions
      ? [
          {
            title: '',
            width: COLUMN_WIDTH.actions,
            render: (_: unknown, r: OvertimeRequest) => (
              <Space orientation="vertical" size={4}>
                {onDecide && r.canDecide ? (
                  <>
                    <Button size="small" type="primary" onClick={() => onDecide([r], true)}>
                      Duyệt
                    </Button>
                    <Button size="small" danger onClick={() => onDecide([r], false)}>
                      Không duyệt
                    </Button>
                  </>
                ) : null}
                {onCancel && r.canCancel ? (
                  <Popconfirm
                    title="Hủy đề nghị làm thêm giờ này?"
                    description={r.status === 'Approved' ? 'Đề nghị đã duyệt: hủy thì giờ làm thêm không còn được tính.' : undefined}
                    okText="Hủy đề nghị"
                    cancelText="Không"
                    onConfirm={() => onCancel(r)}
                  >
                    <Button size="small">Hủy</Button>
                  </Popconfirm>
                ) : null}
              </Space>
            ),
          },
        ]
      : []),
  ]
  return (
    <Table
      rowKey="id"
      size="small"
      loading={loading}
      columns={columns}
      dataSource={requests}
      pagination={pagination}
      scroll={{ x: showWarnings ? 1250 : 1020 }}
      locale={{ emptyText }}
      rowSelection={
        selectedIds && onSelect
          ? {
              selectedRowKeys: selectedIds,
              onChange: (keys) => onSelect(keys.map(String)),
              getCheckboxProps: (r) => ({ disabled: !r.canDecide, 'aria-label': `Chọn đề nghị của ${r.fullName} ngày ${formatOvertimeDate(r.date)}` }),
            }
          : undefined
      }
    />
  )
}

/**
 * Làm thêm giờ của tôi trong kỳ chấm công (trang Công của tôi): mọi đề nghị khoa/phòng lập cho tôi, giờ được tính theo điểm danh; tổng giờ
 * đã duyệt tách thanh toán, nghỉ bù. Người lập đề nghị hủy được khi bảng chấm công của kỳ còn ở khoa.
 */
export function MyOvertimeCard({ year, month }: { year: number; month: number }) {
  const mine = useOvertimeMine(year, month)
  const saved = useOvertimeSaved()
  const { message } = App.useApp()
  const cancel = useMutation({
    mutationFn: (id: string) => overtimeApi.cancel(id),
    onSuccess: () => {
      saved()
      void message.success('Đã hủy đề nghị làm thêm giờ.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const requests = mine.data?.requests ?? []
  const totals = approvedMinutes(requests)
  return (
    <Card size="small" title="Làm thêm giờ của tôi" style={{ marginTop: 16 }}>
      {mine.isError ? <Alert type="error" showIcon title={errorMessage(mine.error)} style={{ marginBottom: 12 }} /> : null}
      {requests.some((r) => r.status === 'Approved') ? (
        <Typography.Paragraph>
          Đã duyệt: <strong>{formatOvertimeHours(totals.pay)} giờ</strong> thanh toán, <strong>{formatOvertimeHours(totals.rest)} giờ</strong> nghỉ bù
          <Typography.Text type="secondary"> (giờ được tính theo điểm danh, làm tròn xuống 15 phút)</Typography.Text>
        </Typography.Paragraph>
      ) : null}
      <OvertimeRequestTable
        requests={requests}
        loading={mine.isFetching}
        showPerson={false}
        showDepartment
        showWarnings={false}
        emptyText="Không có làm thêm giờ trong tháng."
        onCancel={(r) => cancel.mutate(r.id)}
      />
    </Card>
  )
}
