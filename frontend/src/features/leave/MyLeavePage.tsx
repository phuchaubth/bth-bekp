import { FileExcelOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Select, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import {
  LEAVE_STEP_LABELS,
  LEAVE_TRACK_FLOWS,
  LEAVE_TRACK_LABELS,
  formatDays,
  leaveApi,
  leaveRequestPath,
  useLeaveMe,
  type LeaveRequestListItem,
} from '../../api/leave'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { formatDate, formatDateRange } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { leaveYears } from './leaveDays'
import { CreateLeaveModal } from './LeaveModals'
import { LeaveBalanceTiles, LeaveStatusTag } from './LeaveParts'

/**
 * Đơn nghỉ phép của tôi (quyết định 78): số phép năm (tạm tính hoặc Phòng TCCB đã chốt), đã nghỉ, đang chờ, còn lại; các đơn trong năm;
 * làm đơn mới; xuất Đơn xin nghỉ phép năm của mình theo mẫu.
 */
export function MyLeavePage() {
  const [params, setParams] = useSearchParams()
  const { message } = App.useApp()
  const years = leaveYears(dayjs())
  const year = years.includes(Number(params.get('nam'))) ? Number(params.get('nam')) : years[1]
  const me = useLeaveMe(year)
  const [creating, setCreating] = useState(false)
  const data = me.data
  const exportForm = useMutation({
    mutationFn: () => leaveApi.exportForms(year, [data!.profile.userId]),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (error) => void message.error(errorMessage(error)),
  })

  const columns: TableColumnsType<LeaveRequestListItem> = [
    {
      title: 'Số đơn',
      width: 170,
      render: (_, row) => (
        <>
          <Link to={leaveRequestPath(row.id)}>{row.number}</Link>
          <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
            Làm đơn {formatDate(row.requestedOn)}
          </Typography.Text>
        </>
      ),
    },
    { title: 'Ngày nghỉ', width: 170, render: (_, row) => formatDateRange(row.fromDate, row.toDate) },
    { title: 'Số ngày', width: 80, align: 'right', render: (_, row) => formatDays(row.days) },
    { title: 'Lý do', dataIndex: 'reason', width: 260 },
    {
      title: 'Trạng thái',
      width: 260,
      render: (_, row) => (
        <Space size={4} wrap>
          <LeaveStatusTag status={row.status} />
          {row.escalated ? <Tag>Đã trình Giám đốc</Tag> : null}
          {row.canEscalate ? <Tag color="orange">Có thể trình Giám đốc</Tag> : null}
          {row.currentStep ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Đang chờ: {LEAVE_STEP_LABELS[row.currentStep]}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
  ]

  return (
    <>
      <PageHeader
        title="Đơn nghỉ phép của tôi"
        extra={
          <Space wrap>
            <Select
              aria-label="Năm"
              value={year}
              options={years.map((y) => ({ value: y, label: `Năm ${y}` }))}
              onChange={(value: number) => setParams(value === years[1] ? {} : { nam: String(value) }, { replace: true })}
            />
            <Button icon={<FileExcelOutlined />} disabled={!data} loading={exportForm.isPending} onClick={() => exportForm.mutate()}>
              Xuất đơn (Excel)
            </Button>
            {data?.canRequest ? (
              <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>
                Làm đơn nghỉ phép
              </Button>
            ) : null}
          </Space>
        }
      />
      {me.isError ? <Alert type="error" showIcon title={errorMessage(me.error)} style={{ marginBottom: 16 }} /> : null}
      {data ? (
        <>
          <LeaveBalanceTiles balance={data.balance} />
          <Card size="small" title="Hồ sơ" style={{ marginBottom: 16 }}>
            {data.profile.hasProfile ? null : (
              <Alert
                type="info"
                showIcon
                style={{ marginBottom: 12 }}
                title="Phòng TCCB chưa ghi hồ sơ của bạn: đang tạm tính 12 ngày phép, duyệt theo cấp của viên chức, người lao động."
              />
            )}
            <Descriptions size="small" column={{ xs: 1, sm: 2, lg: 3 }}>
              <Descriptions.Item label="Mã nhân viên">{data.profile.employeeCode ?? '—'}</Descriptions.Item>
              <Descriptions.Item label="Khoa/Phòng">{data.profile.departmentName ?? '—'}</Descriptions.Item>
              <Descriptions.Item label="Ngày vào làm">{formatDate(data.profile.hireDate)}</Descriptions.Item>
              <Descriptions.Item label="Vị trí">{data.profile.position ?? data.profile.title ?? '—'}</Descriptions.Item>
              <Descriptions.Item label="Chức vụ">{data.profile.jobTitle ?? '—'}</Descriptions.Item>
              <Descriptions.Item label="Đối tượng">{LEAVE_TRACK_LABELS[data.profile.leaveTrack]}</Descriptions.Item>
            </Descriptions>
            <Typography.Text type="secondary">Các cấp duyệt: {LEAVE_TRACK_FLOWS[data.profile.leaveTrack]}.</Typography.Text>
          </Card>
          <Card size="small" title={`Các đơn năm ${year}`}>
            <Table
              rowKey="id"
              size="small"
              columns={columns}
              dataSource={data.requests}
              pagination={false}
              scroll={{ x: 800 }}
              locale={{ emptyText: 'Chưa có đơn nào trong năm.' }}
            />
          </Card>
        </>
      ) : null}
      {creating && data ? <CreateLeaveModal balance={data.balance} onClose={() => setCreating(false)} /> : null}
    </>
  )
}
