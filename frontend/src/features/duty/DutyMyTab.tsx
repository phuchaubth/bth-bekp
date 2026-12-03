import { SwapOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import type { AttendanceSymbol } from '../../api/attendance'
import { useDutyMe, type DutyMyDay } from '../../api/duty'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { dutySymbolName, formatMonth, isRestCode, weekday, type DutyMonth } from './dutyHelpers'

/** Lịch trực của tôi trong tháng: các ngày có ký hiệu trên lịch đã duyệt (trực, nghỉ bù), mở lịch, đề nghị đổi trực. */
export function DutyMyTab({
  month,
  symbols,
  onOpen,
  onRequestSwap,
}: {
  month: DutyMonth
  symbols: AttendanceSymbol[] | undefined
  onOpen: (rosterId: string) => void
  onRequestSwap: () => void
}) {
  const me = useDutyMe(month.year, month.month)
  const data = me.data && me.data.year === month.year && me.data.month === month.month ? me.data : undefined
  const days = data?.days ?? []
  const rest = days.filter((d) => isRestCode(symbols, d.code)).length

  const columns: TableColumnsType<DutyMyDay> = [
    { title: 'Ngày', width: 150, render: (_, d) => `${weekday(d.date)}, ${formatDate(d.date)}` },
    {
      title: 'Ký hiệu',
      // Đủ rộng để tên ký hiệu thường gặp (kể cả "ngày cuối tuần") nằm trên một dòng.
      width: 360,
      render: (_, d) => (
        <Space size={4}>
          <Tag color={isRestCode(symbols, d.code) ? 'default' : 'cyan'}>
            <strong>{d.code}</strong>
          </Tag>
          <span>{dutySymbolName(symbols, d.code)}</span>
        </Space>
      ),
    },
    {
      title: 'Lịch trực',
      render: (_, d) => (
        <Button type="link" style={{ padding: 0 }} onClick={() => onOpen(d.rosterId)}>
          {d.rosterName}
        </Button>
      ),
    },
  ]

  return (
    <Card
      size="small"
      title={`Lịch trực của tôi tháng ${formatMonth(month)}`}
      extra={
        <Button icon={<SwapOutlined />} disabled={!data || data.rosters.length === 0} onClick={onRequestSwap}>
          Đề nghị đổi trực
        </Button>
      }
    >
      {me.isError ? <Alert type="error" showIcon title={errorMessage(me.error)} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph>
        Ngày trực: <strong>{days.length - rest}</strong>. Nghỉ bù: <strong>{rest}</strong>. Chỉ tính lịch trực đã được Phòng KHTH duyệt.
      </Typography.Paragraph>
      <Table
        rowKey={(d) => `${d.date}:${d.rosterId}`}
        size="small"
        columns={columns}
        dataSource={days}
        loading={me.isLoading}
        pagination={false}
        scroll={{ x: 720 }}
        locale={{ emptyText: 'Tháng này bạn không có lịch trực đã duyệt.' }}
      />
    </Card>
  )
}
