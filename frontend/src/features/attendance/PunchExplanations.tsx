import { Alert, Button, Card, Space, Table, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { ATTENDANCE_EXPLANATION_KIND_LABELS, ATTENDANCE_OWN_REQUEST_HINT, type AttendanceExplanation } from '../../api/attendance'
import { useAuth } from '../../auth/authContext'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { ExplanationDecisionModal } from './PunchModals'
import { ExplanationStatusTag } from './PunchParts'

/**
 * Giải trình đi trễ, về sớm chờ duyệt (thẻ Bảng điểm danh và thẻ Dashboard của trang Theo dõi điểm danh): người được duyệt bấm Chấp
 * nhận, Không chấp nhận; giải trình của chính mình không có nút duyệt, ghi rõ ai duyệt (quyết định 88).
 */
export function PendingExplanationsCard({
  explanations,
  loading,
  error,
}: {
  explanations: AttendanceExplanation[]
  loading: boolean
  error: unknown
}) {
  const { user } = useAuth()
  const [deciding, setDeciding] = useState<{ explanation: AttendanceExplanation; accept: boolean } | null>(null)

  const columns: TableColumnsType<AttendanceExplanation> = [
    { title: 'Ngày', width: 100, render: (_, e) => formatDate(e.date) },
    { title: 'Nhân viên', dataIndex: 'requestedByName', width: 200 },
    { title: 'Khoa/Phòng', dataIndex: 'departmentName', width: 180 },
    { title: 'Loại', width: 140, render: (_, e) => `${ATTENDANCE_EXPLANATION_KIND_LABELS[e.kind]} ${e.minutes} phút` },
    { title: 'Lý do', dataIndex: 'reason', width: 260 },
    { title: 'Gửi lúc', width: 140, render: (_, e) => formatDateTime(e.createdAtUtc) },
    {
      title: '',
      width: 240,
      fixed: 'right',
      render: (_, e) =>
        e.canDecide ? (
          <Space size={4}>
            <Button size="small" type="primary" onClick={() => setDeciding({ explanation: e, accept: true })}>
              Chấp nhận
            </Button>
            <Button size="small" danger onClick={() => setDeciding({ explanation: e, accept: false })}>
              Không chấp nhận
            </Button>
          </Space>
        ) : (
          <Space orientation="vertical" size={0}>
            <ExplanationStatusTag explanation={e} />
            {e.status === 'Pending' && e.userId === user?.id ? (
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {ATTENDANCE_OWN_REQUEST_HINT}
              </Typography.Text>
            ) : null}
          </Space>
        ),
    },
  ]

  return (
    <>
      <Card size="small" title="Giải trình chờ duyệt">
        {error ? <Alert type="error" showIcon title={errorMessage(error)} style={{ marginBottom: 12 }} /> : null}
        <Table
          rowKey="id"
          size="small"
          loading={loading}
          columns={columns}
          dataSource={explanations}
          pagination={false}
          scroll={{ x: 1260 }}
          locale={{ emptyText: 'Không có giải trình chờ duyệt.' }}
        />
      </Card>
      {deciding ? (
        <ExplanationDecisionModal explanation={deciding.explanation} accept={deciding.accept} onClose={() => setDeciding(null)} />
      ) : null}
    </>
  )
}
