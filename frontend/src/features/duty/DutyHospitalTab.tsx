import { FileExcelOutlined, FilePdfOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { dutyApi, useDutyHospital, useDutyRosters, type DutyHospitalDay, type DutyRosterListItem, type DutyRosterStatus } from '../../api/duty'
import { saveBlob } from '../../utils/download'
import { formatDateTime } from '../../utils/format'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { formatMonth, rosterStatusLabel, weekday, type DutyMonth } from './dutyHelpers'
import { RosterStatusTag } from './DutyParts'

/** Lọc theo trạng thái: "Chưa lập" là khoa chưa có lịch của tháng. */
type StatusFilter = DutyRosterStatus | 'None'

/**
 * Phòng KHTH (quyền duty.approve): tình hình lịch trực các khoa/phòng trong tháng (chưa lập, đang lập, chờ duyệt, đã duyệt), lịch trực
 * toàn viện theo ngày gồm mọi lịch đã duyệt, in PDF để Giám đốc ký, xuất Excel.
 */
export function DutyHospitalTab({
  month,
  onOpen,
  onCreateHospital,
}: {
  month: DutyMonth
  onOpen: (item: DutyRosterListItem) => void
  onCreateHospital: () => void
}) {
  const list = useDutyRosters(month.year, month.month)
  const hospital = useDutyHospital(month.year, month.month, true)
  const { message } = App.useApp()
  const onError = (error: unknown) => void message.error(errorMessageWithDetails(error))
  const pdf = useMutation({
    mutationFn: () => dutyApi.hospitalPdf(month.year, month.month),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError,
  })
  const excel = useMutation({
    mutationFn: () => dutyApi.hospitalExcel(month.year, month.month),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError,
  })
  const listData = list.data && list.data.year === month.year && list.data.month === month.month ? list.data : undefined
  const items = listData ? [...listData.departments, ...listData.hospital] : []
  const byDay = hospital.data && hospital.data.year === month.year && hospital.data.month === month.month ? hospital.data : undefined
  const count = (status: StatusFilter) => items.filter((i) => (i.status ?? 'None') === status).length

  const rosterColumns: TableColumnsType<DutyRosterListItem> = [
    {
      title: 'Lịch trực',
      width: 220,
      render: (_, item) =>
        item.rosterId ? (
          <Button type="link" style={{ padding: 0, height: 'auto', whiteSpace: 'normal', textAlign: 'left' }} onClick={() => onOpen(item)}>
            {item.name}
          </Button>
        ) : (
          item.name
        ),
    },
    { title: 'Loại', width: 110, render: (_, item) => (item.kind === 'Hospital' ? 'Toàn viện' : 'Khoa/phòng') },
    {
      title: 'Trạng thái',
      width: 170,
      filters: [
        { text: 'Chưa lập lịch', value: 'None' },
        { text: 'Đang lập', value: 'Draft' },
        { text: 'Chờ duyệt', value: 'Submitted' },
        { text: 'Đã duyệt', value: 'Approved' },
      ],
      onFilter: (value, item) => (item.status ?? 'None') === value,
      render: (_, item) => <RosterStatusTag kind={item.kind} status={item.status} />,
    },
    { title: 'Số người', dataIndex: 'memberCount', width: 90, align: 'right' },
    { title: 'Số ô đã xếp', dataIndex: 'entryCount', width: 110, align: 'right' },
    { title: 'Gửi lúc', width: 140, render: (_, item) => (item.submittedAtUtc ? formatDateTime(item.submittedAtUtc) : '') },
    { title: 'Duyệt lúc', width: 140, render: (_, item) => (item.approvedAtUtc && item.status === 'Approved' ? formatDateTime(item.approvedAtUtc) : '') },
    { title: 'Lý do trả lại', dataIndex: 'returnReason', width: 220, render: (_, item) => (item.status === 'Draft' ? item.returnReason : null) },
  ]

  const dayColumns: TableColumnsType<DutyHospitalDay> = [
    {
      title: 'Ngày',
      width: 120,
      render: (_, day) => (
        <span>
          {day.kind === 'Holiday' ? 'Lễ' : weekday(day.date)}, {dayjs(day.date).format('DD/MM')}
        </span>
      ),
    },
    {
      title: 'Người trực',
      render: (_, day) =>
        day.groups.length === 0 ? (
          <Typography.Text type="secondary">Không có lịch trực đã duyệt.</Typography.Text>
        ) : (
          day.groups.map((group) => (
            <div key={group.rosterId}>
              <strong>{group.name}:</strong> {group.duty.map((p) => `${p.fullName} (${p.code})`).join(', ') || '–'}
              {group.rest.length > 0 ? (
                <Typography.Text type="secondary">; nghỉ bù: {group.rest.map((p) => `${p.fullName} (${p.code})`).join(', ')}</Typography.Text>
              ) : null}
            </div>
          ))
        ),
    },
  ]

  return (
    <>
      <Card
        size="small"
        style={{ marginBottom: 12 }}
        title={`Lịch trực các khoa/phòng tháng ${formatMonth(month)}`}
        extra={
          listData?.canCreateHospital ? (
            <Button icon={<PlusOutlined />} onClick={onCreateHospital}>
              Lập lịch toàn viện
            </Button>
          ) : null
        }
      >
        {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 12 }} /> : null}
        <Space wrap size={[8, 8]} style={{ marginBottom: 12 }}>
          <Tag>Chưa lập lịch: {count('None')}</Tag>
          <Tag color="processing">Đang lập: {count('Draft')}</Tag>
          <Tag color="gold">{rosterStatusLabel('Department', 'Submitted')}, chờ duyệt: {count('Submitted')}</Tag>
          <Tag color="success">Đã duyệt: {count('Approved')}</Tag>
        </Space>
        <Table
          rowKey={(item) => item.rosterId ?? `d:${item.departmentId}`}
          size="small"
          columns={rosterColumns}
          dataSource={items}
          loading={!listData && list.isFetching}
          pagination={false}
          scroll={{ x: 1200 }}
          locale={{ emptyText: 'Chưa có khoa/phòng nào.' }}
        />
      </Card>
      <Card
        size="small"
        title={`Lịch trực toàn viện theo ngày tháng ${formatMonth(month)}`}
        extra={
          <Space wrap>
            <Button icon={<FilePdfOutlined />} loading={pdf.isPending} onClick={() => pdf.mutate()}>
              In PDF
            </Button>
            <Button icon={<FileExcelOutlined />} loading={excel.isPending} onClick={() => excel.mutate()}>
              Xuất Excel
            </Button>
          </Space>
        }
      >
        {hospital.isError ? <Alert type="error" showIcon title={errorMessage(hospital.error)} style={{ marginBottom: 12 }} /> : null}
        {byDay && byDay.pending.length > 0 ? (
          <Alert
            type="warning"
            showIcon
            style={{ marginBottom: 12 }}
            title={`${byDay.pending.length} lịch chưa duyệt chưa có trong lịch trực toàn viện: ${byDay.pending.map((p) => p.name).join(', ')}.`}
          />
        ) : null}
        {byDay ? (
          <Typography.Paragraph type="secondary">Gồm {byDay.approvedCount} lịch trực đã duyệt. Bản in PDF có chỗ Giám đốc ký.</Typography.Paragraph>
        ) : null}
        <Table
          rowKey="date"
          size="small"
          columns={dayColumns}
          dataSource={byDay?.days ?? []}
          loading={!byDay && hospital.isFetching}
          pagination={false}
          rowClassName={(day) => (day.kind === 'Weekday' ? '' : 'attendance-day-off')}
          locale={{ emptyText: 'Chưa có lịch trực.' }}
        />
      </Card>
    </>
  )
}
