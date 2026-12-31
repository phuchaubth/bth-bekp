import { Alert, Button, Table, Typography, type TableColumnsType } from 'antd'
import { useEmrSummary, type EmrDay, type EmrRange } from '../../api/emr'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { formatDate } from '../../utils/format'
import { dayFigures, sumDays, type EmrView } from './emrStates'

/** Bảng đối chiếu theo ngày ký (quyết định 206): ngày nào còn phiếu chưa lên HIS, vì sao. Bấm vào số thì mở mục chứa các phiếu đó của ngày đó. */
export function EmrReconcileTab({ range, onOpen }: { range: EmrRange; onOpen: (date: string, view: EmrView) => void }) {
  const summary = useEmrSummary(range)
  const data = summary.data
  const days = data?.days ?? []
  // Không tự gửi thì hai cột chờ không có nghĩa; vẫn hiện khi còn số, để các cột cộng lại đúng bằng "Ký xong".
  const figures = dayFigures.filter(({ key }) => (key !== 'waiting' && key !== 'awaitingLink') || data?.auto || sumDays(days, key) > 0)

  const columns: TableColumnsType<EmrDay> = [
    { title: 'Ngày ký', dataIndex: 'date', width: 110, fixed: 'left', render: formatDate },
    ...figures.map(({ key, title, view }) => ({
      title,
      key,
      width: 110,
      align: 'right' as const,
      render: (_: unknown, day: EmrDay) =>
        day[key] > 0 ? (
          <Button
            type="link"
            size="small"
            aria-label={`${title} ngày ${formatDate(day.date)}: ${day[key]} phiếu`}
            style={{ paddingInline: 0 }}
            onClick={() => onOpen(day.date, view)}
          >
            {day[key]}
          </Button>
        ) : (
          <Typography.Text type="secondary">0</Typography.Text>
        ),
    })),
  ]

  return (
    <>
      <Typography.Paragraph type="secondary">
        “Ký xong” bằng tổng các cột còn lại. Ngày nào “Ký xong” bằng “Đã lên HIS” cộng “Không gửi” là ngày đó đã xong. Bấm vào số để xem các
        phiếu.
      </Typography.Paragraph>
      {summary.isError && <Alert type="error" showIcon title={errorMessageWithDetails(summary.error)} style={{ marginBottom: 16 }} />}
      <Table<EmrDay>
        rowKey="date"
        size="small"
        bordered
        columns={columns}
        dataSource={days}
        loading={summary.isPending || summary.isPlaceholderData}
        pagination={false}
        scroll={{ x: 110 * columns.length }}
        summary={() =>
          days.length > 0 && (
            <Table.Summary.Row>
              <Table.Summary.Cell index={0}>
                <strong>Tổng</strong>
              </Table.Summary.Cell>
              {figures.map(({ key }, index) => (
                <Table.Summary.Cell key={key} index={index + 1} align="right">
                  <strong>{sumDays(days, key)}</strong>
                </Table.Summary.Cell>
              ))}
            </Table.Summary.Row>
          )
        }
      />
    </>
  )
}
