import { FolderOpenOutlined, PlusOutlined } from '@ant-design/icons'
import { Alert, Button, Card, DatePicker, Empty, Flex, Grid, Input, Pagination, Select, Spin, Table, Typography, type TableColumnsType } from 'antd'
import type { Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import {
  useAssessmentContext,
  useAssessments,
  type AssessmentListItem,
  type AssessmentQuery,
  type AssessmentStatus,
} from '../../api/outpatientAssessments'
import { BORDER } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDate, formatDateTime } from '../../utils/format'
import { ASSESSMENT_CREATE_PATH, ASSESSMENT_EXPORT_PATH, assessmentDetailPath } from './assessmentAccess'
import { assessmentStatusLabels } from './assessmentLogic'
import { AssessmentStatusTag } from './AssessmentStatusTag'

const numberStyle = { fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' } as const

/**
 * Danh sách phiếu sàng lọc và nhận định ban đầu ngoại trú (quyết định 137) của khoa mình (toàn viện khi có quyền xem mọi khoa).
 * Điều dưỡng lập phiếu mới sau khi người bệnh đã được tiếp nhận. Điện thoại, máy tính bảng dựng dọc: mỗi phiếu một dòng bấm được.
 */
export function AssessmentsPage() {
  const navigate = useNavigate()
  const { hasPermission } = useAuth()
  const screens = Grid.useBreakpoint()
  const compact = screens.lg === false
  const context = useAssessmentContext()
  const [query, setQuery] = useState<AssessmentQuery>({ page: 1, pageSize: 20 })
  const { data, isPending, isFetching, isError, error } = useAssessments(query)
  const update = (patch: Partial<AssessmentQuery>) => setQuery((current) => ({ ...current, ...patch, page: 1 }))
  const filtered = !!(query.keyword || query.status || query.from || query.to)
  const emptyText = filtered ? 'Không có phiếu nào khớp bộ lọc.' : 'Chưa có phiếu nhận định nào.'

  const columns: TableColumnsType<AssessmentListItem> = [
    {
      title: 'Số phiếu',
      dataIndex: 'number',
      width: 170,
      fixed: 'left',
      render: (number: string, item) => (
        <Link to={assessmentDetailPath(item.id)} style={numberStyle}>
          {number}
        </Link>
      ),
    },
    {
      title: 'Người bệnh',
      key: 'patient',
      width: 240,
      render: (_, item) => <PatientCell item={item} />,
    },
    { title: 'Trạng thái', dataIndex: 'status', width: 130, render: (status: AssessmentStatus) => <AssessmentStatusTag status={status} /> },
    {
      title: 'Lượt tiếp nhận',
      key: 'encounter',
      width: 190,
      render: (_, item) =>
        item.encounterNo ? (
          <Flex vertical>
            <span style={numberStyle}>{item.encounterNo}</span>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {formatDateTime(item.encounterReceivedAt)}
            </Typography.Text>
          </Flex>
        ) : (
          '—'
        ),
    },
    { title: 'Khoa/phòng', dataIndex: 'departmentName', width: 180 },
    {
      title: 'Người lập, giờ lập',
      key: 'created',
      width: 190,
      render: (_, item) => (
        <Flex vertical>
          <span>{item.createdByName}</span>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {formatDateTime(item.createdAtUtc)}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: 'Hoàn tất',
      key: 'completed',
      width: 190,
      render: (_, item) =>
        item.completedAtUtc ? (
          <Flex vertical>
            <span>{item.completedByName}</span>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {formatDateTime(item.completedAtUtc)}
            </Typography.Text>
          </Flex>
        ) : (
          '—'
        ),
    },
  ]

  return (
    <>
      <PageHeader
        title="Nhận định ban đầu ngoại trú"
        extra={
          <Flex gap={8} wrap>
            {hasPermission(Permissions.ExportsRun) && (
              <Link to={ASSESSMENT_EXPORT_PATH}>
                <Button icon={<FolderOpenOutlined />}>Xuất PDF</Button>
              </Link>
            )}
            {context.data?.canRecord && (
              <Link to={ASSESSMENT_CREATE_PATH}>
                <Button type="primary" icon={<PlusOutlined />}>
                  Lập phiếu nhận định
                </Button>
              </Link>
            )}
          </Flex>
        }
      />
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          <Input.Search
            allowClear
            placeholder="Số phiếu, họ tên hoặc mã người bệnh"
            aria-label="Tìm phiếu nhận định"
            onSearch={(value) => update({ keyword: value.trim() || undefined })}
            style={{ width: 320, maxWidth: '100%' }}
          />
          <Select<AssessmentStatus>
            allowClear
            placeholder="Trạng thái"
            aria-label="Lọc theo trạng thái"
            value={query.status}
            onChange={(status) => update({ status })}
            style={{ width: 160 }}
            options={(Object.keys(assessmentStatusLabels) as AssessmentStatus[]).map((value) => ({
              value,
              label: assessmentStatusLabels[value],
            }))}
          />
          <DatePicker.RangePicker
            format="DD/MM/YYYY"
            placeholder={['Lập từ ngày', 'Đến ngày']}
            aria-label="Khoảng ngày lập"
            onChange={(dates) => {
              const [from, to] = (dates ?? []) as (Dayjs | null)[]
              update({ from: from?.format('YYYY-MM-DD'), to: to?.format('YYYY-MM-DD') })
            }}
          />
        </Flex>
        {isError ? (
          <Alert type="error" showIcon title={errorMessage(error)} />
        ) : compact ? (
          isPending ? (
            <Spin />
          ) : data.items.length === 0 ? (
            <Empty description={emptyText} />
          ) : (
            <Flex vertical role="list" aria-label="Danh sách phiếu nhận định" style={{ opacity: isFetching ? 0.6 : 1 }}>
              {data.items.map((item) => (
                <Link
                  key={item.id}
                  to={assessmentDetailPath(item.id)}
                  role="listitem"
                  style={{ display: 'block', padding: '12px 4px', borderBottom: `1px solid ${BORDER}`, color: 'inherit' }}
                >
                  <Flex justify="space-between" align="start" gap={8}>
                    <PatientCell item={item} />
                    <AssessmentStatusTag status={item.status} />
                  </Flex>
                  <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                    <span style={numberStyle}>{item.number}</span>
                    {item.encounterNo ? ` · Lượt ${item.encounterNo}` : ''} · {item.createdByName}, {formatDateTime(item.createdAtUtc)}
                  </Typography.Text>
                </Link>
              ))}
            </Flex>
          )
        ) : (
          <Table<AssessmentListItem>
            rowKey="id"
            size="small"
            columns={columns}
            dataSource={data?.items}
            loading={isFetching}
            pagination={false}
            scroll={{ x: 1100 }}
            locale={{ emptyText }}
            onRow={(item) => ({ onDoubleClick: () => navigate(assessmentDetailPath(item.id)) })}
          />
        )}
        {(data?.totalCount ?? 0) > 0 && (
          <Flex justify="end" style={{ marginTop: 16 }}>
            <Pagination
              size="small"
              current={query.page}
              pageSize={query.pageSize}
              total={data?.totalCount ?? 0}
              showSizeChanger={false}
              showTotal={(total) => `${total} phiếu`}
              onChange={(page) => setQuery((current) => ({ ...current, page }))}
            />
          </Flex>
        )}
      </Card>
    </>
  )
}

function PatientCell({ item }: { item: AssessmentListItem }) {
  return (
    <Flex vertical>
      <Typography.Text strong>{item.patientName}</Typography.Text>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
        {formatDate(item.dateOfBirth)}
        {item.patientCode ? ` · ${item.patientCode}` : ''}
      </Typography.Text>
    </Flex>
  )
}
