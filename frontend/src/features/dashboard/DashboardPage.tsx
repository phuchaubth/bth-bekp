import { CheckCircleOutlined, ClockCircleOutlined, EditOutlined, RollbackOutlined } from '@ant-design/icons'
import { Alert, Card, Col, Empty, Flex, Row, Statistic, Table, Typography, type TableProps } from 'antd'
import dayjs from 'dayjs'
import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { accountDepartments } from '../../api/auth'
import { useDashboard, type Dashboard, type DashboardFormItem } from '../../api/reports'
import { useMyTestAssignments } from '../../api/testing'
import { BORDER } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { BarChart } from '../../components/BarChart'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { FormStatusTag } from '../consents/FormStatusTag'
import { InspectionReminder } from '../equipment/InspectionReminder'
import { MeetingReminder } from '../meetings/MeetingReminder'
import { SystemStatus } from './SystemStatus'

/** Ô số liệu: biểu tượng theo trạng thái (màu đạt 4,5:1 trên nền trắng), con số màu chữ thường. */
const STATS: { key: keyof Pick<Dashboard, 'drafts' | 'pendingSignature' | 'completedToday' | 'revokedLast30Days'>; title: string; icon: ReactNode; color: string }[] = [
  { key: 'drafts', title: 'Phiếu nháp', icon: <EditOutlined />, color: '#4a5868' },
  { key: 'pendingSignature', title: 'Chờ ký', icon: <ClockCircleOutlined />, color: '#a15c00' },
  { key: 'completedToday', title: 'Hoàn tất hôm nay', icon: <CheckCircleOutlined />, color: '#1f7a33' },
  { key: 'revokedLast30Days', title: 'Thu hồi 30 ngày qua', icon: <RollbackOutlined />, color: '#c0262d' },
]

/** Màu cột biểu đồ: xanh dương và cam, đã kiểm tra phân biệt được với người mù màu và đạt 3:1 trên nền trắng. */
const CREATED_COLOR = '#2f6fd6'
const COMPLETED_COLOR = '#c2610f'

/**
 * Màn hình 2 (quyết định 73, phương án giao diện 3): dải số liệu trong phạm vi khoa, bảng phiếu chờ tôi xác nhận, cột bên phải
 * gồm phiếu tôi lập chưa hoàn tất và trạng thái hệ thống, biểu đồ 14 ngày gần nhất kèm tổng số.
 */
export function DashboardPage() {
  const { user, hasPermission } = useAuth()
  const departments = accountDepartments(user)
  const departmentNames = departments.map((d) => d.name).join(', ')
  const canSeeForms = hasPermission(Permissions.ConsentsRead)
  const dashboard = useDashboard(canSeeForms)
  const data = dashboard.data
  // Việc kiểm thử đang trong thời gian hoặc quá hạn mà chưa báo cáo (quyết định 49): báo cáo là bắt buộc nên nhắc ngay trang đầu.
  const myTests = useMyTestAssignments()
  const openTests = (myTests.data ?? []).filter((a) => a.status === 'InProgress' || a.status === 'Overdue')
  const overdueTests = openTests.filter((a) => a.status === 'Overdue').length

  return (
    <Flex vertical gap={16}>
      <div>
        <Typography.Title level={3} style={{ margin: 0 }}>
          Tổng quan
        </Typography.Title>
        <Typography.Paragraph type="secondary" style={{ margin: '4px 0 0' }}>
          Xin chào {user?.fullName}
          {departmentNames ? ` – ${departmentNames}` : ''}.
        </Typography.Paragraph>
      </div>
      {openTests.length > 0 && (
        <Alert
          type={overdueTests > 0 ? 'warning' : 'info'}
          showIcon
          title={`Bạn có ${openTests.length} việc kiểm thử chưa báo cáo${overdueTests > 0 ? ` (${overdueTests} quá hạn)` : ''}.`}
          action={<Link to="/kiem-thu">Xem và báo cáo</Link>}
        />
      )}
      {/* Quyết định 74: nhắc kiểm định thiết bị quá hạn, không đạt, sắp đến hạn (tài khoản có quyền phân hệ trang thiết bị). */}
      <InspectionReminder />
      {/* Quyết định 85a: nhắc cuộc họp hôm nay, lời mời chưa trả lời, người dự thay chờ duyệt, đặt phòng chờ duyệt. */}
      <MeetingReminder />
      {dashboard.isError && <Alert type="error" showIcon title={errorMessage(dashboard.error)} />}
      {canSeeForms && (
        <Card styles={{ body: { padding: 0 } }} style={{ overflow: 'hidden' }}>
          <Row>
            {STATS.map((stat) => (
              // Đường kẻ phải và dưới của mỗi ô; đường ở mép thẻ bị thẻ che nên chỉ còn đường giữa các ô (đúng cả khi 2 ô một hàng).
              <Col key={stat.key} xs={12} md={6} style={{ padding: '14px 20px', boxShadow: `1px 0 0 ${BORDER}, 0 1px 0 ${BORDER}` }}>
                <Statistic
                  title={
                    <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                      <span aria-hidden style={{ display: 'inline-flex', color: stat.color }}>
                        {stat.icon}
                      </span>
                      <span>{stat.title}</span>
                    </span>
                  }
                  value={data?.[stat.key] ?? '—'}
                  loading={dashboard.isPending}
                  styles={{ content: { fontSize: 26, fontWeight: 600 } }}
                />
              </Col>
            ))}
          </Row>
        </Card>
      )}
      <Row gutter={[16, 16]}>
        {data && (
          <Col xs={24} xl={16}>
            <AwaitingTable
              total={data.awaitingMyConfirmation.total}
              items={data.awaitingMyConfirmation.items}
              // Tài khoản một khoa: mọi phiếu cùng khoa nên bỏ cột Khoa cho gọn.
              showDepartment={departments.length !== 1}
            />
          </Col>
        )}
        <Col xs={24} xl={data ? 8 : 24}>
          <Flex vertical gap={16}>
            {data && <MyOpenForms total={data.myOpenForms.total} items={data.myOpenForms.items} />}
            <SystemStatus />
          </Flex>
        </Col>
      </Row>
      {data && <Last14Days days={data.last14Days} />}
    </Flex>
  )
}

/** Số phiếu đã có ở tiêu đề thẻ: liên kết chỉ cần ngắn để tiêu đề không bị cắt trên cột hẹp. */
const listLink = (total: number, shown: number) => (total > shown ? <Link to="/phieu-dong-thuan">Xem tất cả</Link> : undefined)

function AwaitingTable({ total, items, showDepartment }: { total: number; items: DashboardFormItem[]; showDepartment: boolean }) {
  // Tên mẫu dài: một dòng, cắt bằng "…" (di chuột thấy đủ) để các cột sau vẫn nằm trong thẻ; màn hình hẹp thì cuộn ngang.
  // Phiếu chờ xác nhận đều đang chờ ký (người bệnh đã ký, chờ bệnh viện) nên không cần cột trạng thái.
  const columns: TableProps<DashboardFormItem>['columns'] = [
    {
      title: 'Số phiếu',
      dataIndex: 'formNo',
      width: 170,
      render: (formNo: string, item) => (
        <Link to={`/phieu-dong-thuan/${item.id}`} style={{ whiteSpace: 'nowrap' }}>
          {formNo}
        </Link>
      ),
    },
    { title: 'Người bệnh', dataIndex: 'patientName', width: 190, ellipsis: true },
    { title: 'Mẫu phiếu', key: 'template', ellipsis: true, render: (_, item) => `${item.templateCode} – ${item.templateName}` },
    ...(showDepartment ? [{ title: 'Khoa', dataIndex: 'departmentName', width: 160, ellipsis: true }] : []),
    { title: 'Người bệnh ký lúc', dataIndex: 'atUtc', width: 150, render: (at: string) => formatDateTime(at) },
  ]

  return (
    <Card
      size="small"
      title={`Chờ tôi xác nhận${total > 0 ? ` (${total})` : ''}`}
      extra={listLink(total, items.length)}
      styles={{ body: { padding: 0 } }}
    >
      <Table
        size="small"
        rowKey="id"
        columns={columns}
        dataSource={items}
        pagination={false}
        scroll={{ x: showDepartment ? 880 : 720 }}
        locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Không có phiếu nào chờ bạn xác nhận." /> }}
      />
    </Card>
  )
}

function MyOpenForms({ total, items }: { total: number; items: DashboardFormItem[] }) {
  return (
    <Card size="small" title={`Phiếu tôi lập chưa hoàn tất${total > 0 ? ` (${total})` : ''}`} extra={listLink(total, items.length)}>
      {items.length === 0 ? (
        <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Bạn không có phiếu nháp hay chờ ký nào." />
      ) : (
        <ul style={{ listStyle: 'none', margin: 0, padding: 0 }}>
          {items.map((item, index) => (
            <li key={item.id} style={{ padding: '8px 0', borderTop: index > 0 ? `1px solid ${BORDER}` : undefined }}>
              <Flex align="center" justify="space-between" gap={8}>
                <Link to={`/phieu-dong-thuan/${item.id}`}>{item.formNo}</Link>
                <FormStatusTag status={item.status} />
              </Flex>
              <Typography.Text type="secondary" style={{ fontSize: 12 }} title={`${item.templateCode} – ${item.templateName}`}>
                {item.patientName} · cập nhật {formatDateTime(item.atUtc)}
              </Typography.Text>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

function Last14Days({ days }: { days: Dashboard['last14Days'] }) {
  const created = days.reduce((sum, d) => sum + d.created, 0)
  const completed = days.reduce((sum, d) => sum + d.completed, 0)
  return (
    <Card
      size="small"
      title="Phiếu lập và hoàn tất – 14 ngày gần nhất"
      extra={
        <Typography.Text type="secondary">
          {created} phiếu lập · {completed} hoàn tất
        </Typography.Text>
      }
    >
      <BarChart
        title="Số phiếu lập và hoàn tất theo ngày trong 14 ngày gần nhất"
        labels={days.map((d) => dayjs(d.date).format('DD/MM'))}
        series={[
          { name: 'Phiếu lập', color: CREATED_COLOR, values: days.map((d) => d.created) },
          { name: 'Hoàn tất', color: COMPLETED_COLOR, values: days.map((d) => d.completed) },
        ]}
      />
    </Card>
  )
}
