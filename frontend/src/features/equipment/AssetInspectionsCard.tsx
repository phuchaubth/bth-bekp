import { PlusOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Space, Table, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import type { AssetStatus } from '../../api/equipment'
import {
  INSPECTION_KIND_LABELS,
  useAssetInspections,
  type InspectionKind,
  type InspectionRecordItem,
  type InspectionScheduleItem,
} from '../../api/equipmentInspections'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { AddInspectionModal, EditInspectionModal, RecordInspectionModal } from './InspectionModals'
import { InspectionDue, InspectionResultTag, InspectionStateTag, IntervalText } from './InspectionParts'
import { inspectionTerms } from './inspectionTerms'

/** Tên các loại lịch, viết thường sau chữ đầu câu: "kiểm định, kiểm xạ". */
const kindList = (kinds: InspectionKind[]) => kinds.map((k) => INSPECTION_KIND_LABELS[k].toLowerCase()).join(', ')

/**
 * Kiểm định, bảo hiểm trên hồ sơ thiết bị (quyết định 74, 77): các lịch (loại, chu kỳ, hạn, tình trạng), nút ghi kết quả (bảo hiểm:
 * ghi gia hạn), sửa, thêm lịch; các lần đã ghi (mới nhất trước) để tra giấy chứng nhận. Quyết định 82: ghi các lịch loại thiết bị
 * cần theo dõi, nhắc lịch còn thiếu; chỉ thêm được lịch loại thiết bị cần mà thiết bị chưa có.
 */
export function AssetInspectionsCard({ assetId, assetLabel, assetStatus }: { assetId: string; assetLabel: string; assetStatus: AssetStatus }) {
  const inspections = useAssetInspections(assetId)
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<InspectionScheduleItem | null>(null)
  const [recording, setRecording] = useState<InspectionScheduleItem | null>(null)
  const data = inspections.data
  // Thiết bị đã thanh lý không còn phải lập lịch.
  const missingKinds =
    data && assetStatus !== 'Disposed' ? data.requiredKinds.filter((k) => !data.schedules.some((s) => s.kind === k)) : []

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
            {inspectionTerms(row.kind).insurance ? null : <InspectionResultTag result={row.lastResult} />}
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
            <Button
              size="small"
              onClick={() => setRecording(row)}
              aria-label={`${inspectionTerms(row.kind).record} ${INSPECTION_KIND_LABELS[row.kind].toLowerCase()}`}
            >
              {inspectionTerms(row.kind).record}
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
    { title: 'Loại', render: (_, row) => INSPECTION_KIND_LABELS[row.kind] },
    {
      title: 'Kết quả',
      render: (_, row) => (inspectionTerms(row.kind).insurance ? 'Cấp mới, gia hạn' : <InspectionResultTag result={row.result} />),
    },
    { title: 'Hiệu lực đến', render: (_, row) => (row.validUntil ? formatDate(row.validUntil) : '—') },
    { title: 'Đơn vị, công ty bảo hiểm', dataIndex: 'organization' },
    { title: 'Số GCN/tem', render: (_, row) => row.certificateNumber ?? '—' },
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
      title="Kiểm định, bảo hiểm"
      size="small"
      style={{ marginBottom: 16 }}
      extra={
        data?.canManage && missingKinds.length > 0 ? (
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
          {data ? (
            data.requiredKinds.length > 0 ? (
              <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
                Loại thiết bị cần theo dõi: {kindList(data.requiredKinds)}.
              </Typography.Paragraph>
            ) : (
              <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
                Loại thiết bị này chưa ghi cần kiểm định, bảo hiểm: phòng quản lý thiết bị đánh dấu ở Danh mục và tham số nếu cần.
              </Typography.Paragraph>
            )
          ) : null}
          {data && missingKinds.length > 0 ? (
            <Alert
              type="warning"
              showIcon
              style={{ marginBottom: 12 }}
              title={`Chưa lập lịch ${kindList(missingKinds)}.`}
              description={data.canManage ? 'Bấm Thêm lịch, nhập hạn theo giấy chứng nhận đang có.' : 'Báo phòng quản lý thiết bị lập lịch.'}
            />
          ) : null}
          <Table
            rowKey="id"
            size="small"
            columns={scheduleColumns}
            dataSource={data?.schedules}
            loading={inspections.isPending}
            pagination={false}
            scroll={{ x: 'max-content' }}
            locale={{ emptyText: 'Chưa có lịch kiểm định, bảo hiểm.' }}
          />
          {data && data.records.length > 0 ? (
            <>
              <Typography.Title level={5} style={{ marginTop: 16 }}>
                Các lần đã ghi
              </Typography.Title>
              <Table rowKey="id" size="small" columns={recordColumns} dataSource={data.records} pagination={false} scroll={{ x: 'max-content' }} />
            </>
          ) : null}
        </>
      )}
      {adding ? <AddInspectionModal asset={{ id: assetId, label: assetLabel, kinds: missingKinds }} onClose={() => setAdding(false)} /> : null}
      {editing ? <EditInspectionModal schedule={editing} assetLabel={assetLabel} onClose={() => setEditing(null)} /> : null}
      {recording ? (
        <RecordInspectionModal schedule={recording} assetLabel={assetLabel} assetStatus={assetStatus} onClose={() => setRecording(null)} />
      ) : null}
    </Card>
  )
}
