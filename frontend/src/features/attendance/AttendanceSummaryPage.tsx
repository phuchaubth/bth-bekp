import { FileExcelOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Col, Row, Space, Table, Typography, type TableColumnsType } from 'antd'
import { Link, useSearchParams } from 'react-router'
import {
  attendanceApi,
  formatPeriodMonth,
  useAttendanceSettings,
  useAttendanceSheets,
  type AttendanceSheetListItem,
} from '../../api/attendance'
import { StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { currentPeriodMonth, monthParam, parseMonth } from './attendanceHelpers'
import { MonthPicker, SheetStatusTag } from './AttendanceParts'

/**
 * Tổng hợp chấm công của Phòng TCCB (quyết định 81a): các khoa/phòng trong tháng, khoa nào chưa tạo bảng, đang chấm, đã gửi, đã duyệt;
 * mở bảng của khoa để duyệt hoặc trả lại; xuất Excel toàn viện theo mẫu (mỗi khoa một khối).
 */
export function AttendanceSummaryPage() {
  const [params, setParams] = useSearchParams()
  const { message } = App.useApp()
  const settings = useAttendanceSettings()
  const period = parseMonth(params.get('thang')) ?? (settings.data ? currentPeriodMonth(settings.data.periodStartDay) : null)
  const list = useAttendanceSheets(period?.year ?? 0, period?.month ?? 0, period !== null)
  const items = list.data?.items ?? []
  const exportMonth = useMutation({
    mutationFn: () => attendanceApi.exportMonth(period!.year, period!.month),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (error) => void message.error(errorMessage(error)),
  })
  const count = (predicate: (item: AttendanceSheetListItem) => boolean) => items.filter(predicate).length
  const thang = period ? monthParam(period) : ''

  const columns: TableColumnsType<AttendanceSheetListItem> = [
    {
      title: 'Khoa/phòng',
      render: (_, item) => <Link to={`/cham-cong/bang?khoa=${item.departmentId}&thang=${thang}`}>{item.departmentName}</Link>,
    },
    { title: 'Trạng thái', width: 190, render: (_, item) => <SheetStatusTag status={item.status} /> },
    { title: 'Số nhân viên', width: 110, align: 'right', render: (_, item) => (item.sheetId ? item.memberCount : '—') },
    { title: 'Gửi lúc', width: 150, render: (_, item) => (item.submittedAtUtc ? formatDateTime(item.submittedAtUtc) : '—') },
    { title: 'Duyệt lúc', width: 150, render: (_, item) => (item.approvedAtUtc ? formatDateTime(item.approvedAtUtc) : '—') },
    {
      title: 'Ghi chú',
      render: (_, item) =>
        item.status === 'Draft' && item.returnReason ? (
          <Typography.Text type="warning">Đã trả lại: {item.returnReason}</Typography.Text>
        ) : null,
    },
  ]

  return (
    <>
      <PageHeader
        title="Tổng hợp chấm công"
        extra={
          <Space wrap>
            {period ? <MonthPicker value={period} onChange={(value) => setParams({ thang: monthParam(value) }, { replace: true })} /> : null}
            <Button
              icon={<FileExcelOutlined />}
              disabled={!period || count((i) => i.sheetId !== null) === 0}
              loading={exportMonth.isPending}
              onClick={() => exportMonth.mutate()}
            >
              Xuất Excel toàn viện
            </Button>
          </Space>
        }
      />
      {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 16 }} /> : null}
      {list.data && period ? (
        <>
          <Typography.Paragraph type="secondary">
            Tháng {formatPeriodMonth(period.year, period.month)}: từ {formatDate(list.data.fromDate)} đến {formatDate(list.data.toDate)}. Bấm tên
            khoa/phòng để mở bảng chấm công, duyệt hoặc trả lại khoa.
          </Typography.Paragraph>
          <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
            <Col xs={12} md={6}>
              <StatTile label="Chưa tạo bảng" value={count((i) => i.sheetId === null)} />
            </Col>
            <Col xs={12} md={6}>
              <StatTile label="Khoa đang chấm" value={count((i) => i.status === 'Draft')} />
            </Col>
            <Col xs={12} md={6}>
              <StatTile label="Chờ duyệt" value={count((i) => i.status === 'Submitted')} />
            </Col>
            <Col xs={12} md={6}>
              <StatTile label="Đã duyệt" value={count((i) => i.status === 'Approved')} />
            </Col>
          </Row>
          <Card size="small">
            <Table
              rowKey="departmentId"
              size="small"
              columns={columns}
              dataSource={items}
              pagination={false}
              scroll={{ x: 900 }}
              locale={{ emptyText: 'Chưa có khoa/phòng nào.' }}
            />
          </Card>
        </>
      ) : null}
    </>
  )
}
