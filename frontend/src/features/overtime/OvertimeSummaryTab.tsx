import { FileExcelOutlined, FilePdfOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Select, Space, Table, Typography, type TableColumnsType } from 'antd'
import { formatPeriodMonth } from '../../api/attendance'
import {
  formatOvertimeHours,
  overtimeApi,
  useOvertimeSummary,
  type OvertimeExportFormat,
  type OvertimeOptions,
  type OvertimeSummaryRow,
} from '../../api/overtime'
import { saveBlob } from '../../utils/download'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import type { PeriodMonth } from '../attendance/attendanceHelpers'
import { SheetStatusTag } from '../attendance/AttendanceParts'
import { HOSPITAL_WIDE, OVERTIME_MINUTE_PARTS } from './overtimeHelpers'
import { OvertimeRequestTable } from './OvertimeParts'

const small = { fontSize: 12 }

/** Giờ thập phân như bản in; 0 ghi mờ. */
function Hours({ minutes, strong }: { minutes: number; strong?: boolean }) {
  if (minutes === 0) {
    return <Typography.Text type="secondary">0</Typography.Text>
  }
  return strong ? <strong>{formatOvertimeHours(minutes)}</strong> : <>{formatOvertimeHours(minutes)}</>
}

/**
 * Bảng tổng hợp làm thêm giờ của kỳ chấm công (quyết định 81d): mỗi người một dòng, giờ thanh toán theo ngày thường, ngày nghỉ hằng tuần,
 * ngày lễ, Tết (tách ban ngày, ban đêm), giờ nghỉ bù; chỉ đề nghị đã duyệt, giờ lấy từ điểm danh. Xuất Excel, Excel chi tiết từng lần,
 * In PDF có chỗ ký (một khoa/phòng). Phòng TCCB, Ban Giám đốc xem được toàn viện.
 */
export function OvertimeSummaryTab({
  options,
  month,
  departmentId,
  onDepartment,
}: {
  options: OvertimeOptions
  month: PeriodMonth
  /** null: toàn viện. */
  departmentId: string | null
  onDepartment: (value: string) => void
}) {
  const { message } = App.useApp()
  const summary = useOvertimeSummary(departmentId, month.year, month.month)
  const data = summary.data
  const hospitalWide = departmentId === null
  const exportFile = useMutation({
    mutationFn: ({ format, detail }: { format: OvertimeExportFormat; detail: boolean }) =>
      overtimeApi.exportFile(departmentId, month.year, month.month, format, detail),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (error) => void message.error(errorMessage(error)),
  })
  const exporting = (format: OvertimeExportFormat, detail: boolean) =>
    exportFile.isPending && exportFile.variables?.format === format && exportFile.variables.detail === detail
  const rows = data?.rows ?? []
  const empty = rows.length === 0

  const hourColumns = (time: 'ban ngày' | 'ban đêm', day: string) =>
    OVERTIME_MINUTE_PARTS.filter((part) => part.day === day && part.time === time).map((part) => ({
      title: time === 'ban ngày' ? 'Ban ngày' : 'Ban đêm',
      key: part.key,
      width: 78,
      align: 'right' as const,
      render: (_: unknown, row: OvertimeSummaryRow) => <Hours minutes={row.pay[part.key]} />,
    }))
  const dayGroups = ['Ngày thường', 'Ngày nghỉ hằng tuần', 'Ngày lễ, Tết'].map((day) => ({
    title: day,
    children: [...hourColumns('ban ngày', day), ...hourColumns('ban đêm', day)],
  }))
  const columns: TableColumnsType<OvertimeSummaryRow> = [
    { title: 'STT', width: 52, align: 'center', render: (_, row) => rows.indexOf(row) + 1 },
    {
      title: 'Họ và tên',
      width: 200,
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <span>{row.fullName}</span>
          {row.title ? (
            <Typography.Text type="secondary" style={small}>
              {row.title}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    ...(hospitalWide ? [{ title: 'Khoa/phòng', width: 170, render: (_: unknown, row: OvertimeSummaryRow) => row.departmentName }] : []),
    {
      title: 'Giờ thanh toán',
      children: [
        ...dayGroups,
        { title: 'Cộng', key: 'payTotal', width: 78, align: 'right', render: (_: unknown, row: OvertimeSummaryRow) => <Hours minutes={row.pay.total} strong /> },
      ],
    },
    { title: 'Giờ nghỉ bù', width: 84, align: 'right', render: (_, row) => <Hours minutes={row.restMinutes} /> },
    { title: 'Tổng cộng', width: 84, align: 'right', render: (_, row) => <Hours minutes={row.totalMinutes} strong /> },
    {
      title: 'Ghi chú',
      width: 190,
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <Typography.Text type="secondary" style={small}>
            {row.requestCount} lần làm thêm
          </Typography.Text>
          {row.overMonthLimit && data ? (
            <Typography.Text type="warning" style={small}>
              Vượt {data.limits.monthHours} giờ/kỳ chấm công
            </Typography.Text>
          ) : null}
          {row.hasOverLimitApproval ? (
            <Typography.Text type="secondary" style={small}>
              Có lần duyệt vượt mức cảnh báo
            </Typography.Text>
          ) : null}
          {row.hasProvisional ? (
            <Typography.Text type="secondary" style={small}>
              Có giờ tạm tính (còn nhận điểm danh)
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
  ]
  const totals = data
    ? [
        ...OVERTIME_MINUTE_PARTS.map((part) => data.payTotal[part.key]),
        data.payTotal.total,
        data.restTotal,
        data.total,
      ]
    : []

  return (
    <>
      <Flex gap={8} wrap align="center" style={{ marginBottom: 12 }}>
        <Select
          aria-label="Khoa/phòng của bảng tổng hợp"
          showSearch
          optionFilterProp="label"
          value={departmentId ?? HOSPITAL_WIDE}
          onChange={onDepartment}
          style={{ minWidth: 260 }}
          options={[
            ...(options.seesAll ? [{ value: HOSPITAL_WIDE, label: 'Toàn viện' }] : []),
            ...options.departments.map((d) => ({ value: d.id, label: d.name })),
          ]}
        />
        <Button icon={<FileExcelOutlined />} disabled={!data || empty} loading={exporting('xlsx', false)} onClick={() => exportFile.mutate({ format: 'xlsx', detail: false })}>
          Xuất Excel
        </Button>
        <Button icon={<FileExcelOutlined />} disabled={!data || empty} loading={exporting('xlsx', true)} onClick={() => exportFile.mutate({ format: 'xlsx', detail: true })}>
          Excel chi tiết từng lần
        </Button>
        {hospitalWide ? null : (
          <Button icon={<FilePdfOutlined />} disabled={!data || empty} loading={exporting('pdf', false)} onClick={() => exportFile.mutate({ format: 'pdf', detail: false })}>
            In PDF
          </Button>
        )}
      </Flex>
      {summary.isError ? <Alert type="error" showIcon title={errorMessage(summary.error)} style={{ marginBottom: 12 }} /> : null}
      {data ? (
        <Typography.Paragraph type="secondary">
          Kỳ chấm công tháng {formatPeriodMonth(data.year, data.month)}: từ {formatDate(data.from)} đến {formatDate(data.to)}
          {hospitalWide ? null : (
            <>
              . Bảng chấm công của khoa: <SheetStatusTag status={data.sheetStatus} />
            </>
          )}
          . Chỉ gồm đề nghị đã duyệt; giờ lấy từ điểm danh, làm tròn xuống 15 phút, ghi số thập phân (2,75 là 2 giờ 45 phút). Ban đêm từ 22 giờ
          đến 6 giờ sáng. Phòng TCCB, Phòng TCKT tính tiền theo bảng này.
        </Typography.Paragraph>
      ) : null}
      {data && data.pendingCount > 0 ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Còn ${data.pendingCount} đề nghị chờ duyệt chưa có trong bảng: duyệt xong rồi in, xuất lại.`}
        />
      ) : null}
      <Table
        rowKey={(row) => `${row.userId}:${row.departmentId}`}
        size="small"
        bordered
        loading={summary.isFetching}
        columns={columns}
        dataSource={rows}
        pagination={{ pageSize: 100, hideOnSinglePage: true, showSizeChanger: false }}
        scroll={{ x: hospitalWide ? 1360 : 1190 }}
        locale={{ emptyText: 'Chưa có làm thêm giờ đã duyệt trong kỳ.' }}
        summary={() =>
          empty ? null : (
            <Table.Summary.Row>
              <Table.Summary.Cell index={0} colSpan={hospitalWide ? 3 : 2}>
                <strong>Tổng cộng</strong>
              </Table.Summary.Cell>
              {totals.map((minutes, index) => (
                <Table.Summary.Cell key={index} index={index + 1} align="right">
                  <Hours minutes={minutes} strong />
                </Table.Summary.Cell>
              ))}
              <Table.Summary.Cell index={totals.length + 1} />
            </Table.Summary.Row>
          )
        }
      />
      {data && data.details.length > 0 ? (
        <Card size="small" title={`Chi tiết các lần làm thêm đã duyệt (${data.details.length})`} style={{ marginTop: 16 }}>
          <OvertimeRequestTable
            requests={data.details}
            showDepartment={hospitalWide}
            showWarnings={false}
            emptyText="Chưa có làm thêm giờ đã duyệt trong kỳ."
            pagination={{ pageSize: 20, hideOnSinglePage: true, showSizeChanger: false }}
          />
        </Card>
      ) : null}
    </>
  )
}
