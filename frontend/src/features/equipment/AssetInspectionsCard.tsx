import { PlusOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Space, Table, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import type { AssetStatus } from '../../api/equipment'
import {
  INSPECTION_KIND_LABELS,
  useAssetInspections,
  type InspectionRecordItem,
  type InspectionScheduleItem,
} from '../../api/equipmentInspections'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { AddInspectionModal, EditInspectionModal, RecordInspectionModal } from './InspectionModals'
import { InspectionDue, InspectionResultTag, InspectionStateTag, IntervalText } from './InspectionParts'

/**
 * Kiểm định trên hồ sơ thiết bị (quyết định 74): các lịch (loại, chu kỳ, hạn, tình trạng), nút ghi kết quả, sửa, thêm lịch; các lần
 * kiểm định đã ghi (mới nhất trước) để tra giấy chứng nhận.
 */
export function AssetInspectionsCard({ assetId, assetLabel, assetStatus }: { assetId: string; assetLabel: string; assetStatus: AssetStatus }) {
  const inspections = useAssetInspections(assetId)
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<InspectionScheduleItem | null>(null)
  const [recording, setRecording] = useState<InspectionScheduleItem | null>(null)
  const data = inspections.data

  const scheduleColumns: TableColumnsType<InspectionScheduleItem> = [
    { title: 'Loại', render: (_, row) => INSPECTION_KIND_LABELS[row.kind] },
    { title: 'Chu kỳ', render: (_, row) => <IntervalText months={row.intervalMonths} /> },
    { title: 'Hạn', render: (_, row) => <InspectionDue dueDate={row.dueDate} daysLeft={row.daysLeft} state={row.state} /> },
    { title: 'Tình trạng', render: (_, row) => <InspectionStateTag state={row.state} /> },
    {
      title: 'Lần gần nhất',
      render: (_, row) =>
        row.lastPerformedOn && row.lastResult ? (
          <Space size={4} wrap>
            <span>{formatDate(row.lastPerformedOn)}</span>
            <InspectionResultTag result={row.lastResult} />
          </Space>
        ) : (
          <Typography.Text type="secondary">Chưa ghi</Typography.Text>
        ),
    },
    {
      title: '',
      key: 'actions',
      render: (_, row) => (
        <Space size={4}>
          {data?.canRecord && row.isActive ? (
            <Button size="small" onClick={() => setRecording(row)} aria-label={`Ghi kết quả ${INSPECTION_KIND_LABELS[row.kind].toLowerCase()}`}>
              Ghi kết quả
            </Button>
          ) : null}
          {data?.canManage ? (
            <Button size="small" type="link" onClick={() => setEditing(row)} aria-label={`Sửa lịch ${INSPECTION_KIND_LABELS[row.kind].toLowerCase()}`}>
              Sửa
            </Button>
          ) : null}
        </Space>
      ),
    },
  ]

  const recordColumns: TableColumnsType<InspectionRecordItem> = [
    { title: 'Ngày', render: (_, row) => formatDate(row.performedOn) },
    { title: 'Loại', render: (_, row) => <span style={{ whiteSpace: 'nowrap' }}>{INSPECTION_KIND_LABELS[row.kind]}</span> },
    { title: 'Kết quả', render: (_, row) => <InspectionResultTag result={row.result} /> },
    { title: 'Hiệu lực đến', render: (_, row) => (row.validUntil ? formatDate(row.validUntil) : '—') },
    { title: 'Đơn vị thực hiện', dataIndex: 'organization' },
    { title: 'Số GCN/tem', render: (_, row) => <span style={{ whiteSpace: 'nowrap' }}>{row.certificateNumber ?? '—'}</span> },
    {
      title: 'Ghi chú',
      render: (_, row) =>
        row.note ? (
          <Typography.Paragraph ellipsis={{ rows: 2 }} style={{ marginBottom: 0, maxWidth: 280 }}>
            {row.note}
          </Typography.Paragraph>
        ) : (
          '—'
        ),
    },
    { title: 'Người ghi', dataIndex: 'recordedByName' },
  ]

  return (
    <Card
      title="Kiểm định, hiệu chuẩn"
      size="small"
      style={{ marginBottom: 16 }}
      extra={
        data?.canManage ? (
          <Button size="small" icon={<PlusOutlined />} onClick={() => setAdding(true)}>
            Thêm lịch
          </Button>
        ) : null
      }
    >
      {inspections.isError ? (
        <Alert type="error" showIcon title={errorMessage(inspections.error)} />
      ) : (
        <>
          <Table
            rowKey="id"
            size="small"
            columns={scheduleColumns}
            dataSource={data?.schedules}
            loading={inspections.isPending}
            pagination={false}
            scroll={{ x: 'max-content' }}
            locale={{ emptyText: 'Chưa có lịch kiểm định, hiệu chuẩn.' }}
          />
          {data && data.records.length > 0 ? (
            <>
              <Typography.Title level={5} style={{ marginTop: 16 }}>
                Các lần đã ghi
              </Typography.Title>
              {/* Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái (quyết định 77); hẹp hơn 760 px mới cuộn ngang. */}
              <Table rowKey="id" size="small" columns={recordColumns} dataSource={data.records} pagination={false} scroll={{ x: 760 }} />
            </>
          ) : null}
        </>
      )}
      {adding ? <AddInspectionModal asset={{ id: assetId, label: assetLabel }} onClose={() => setAdding(false)} /> : null}
      {editing ? <EditInspectionModal schedule={editing} assetLabel={assetLabel} onClose={() => setEditing(null)} /> : null}
      {recording ? (
        <RecordInspectionModal schedule={recording} assetLabel={assetLabel} assetStatus={assetStatus} onClose={() => setRecording(null)} />
      ) : null}
    </Card>
  )
}
