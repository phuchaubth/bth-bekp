import { PlusOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Col, Flex, Input, Row, Segmented, Select, Space, Table, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import {
  INSPECTION_KIND_LABELS,
  INSPECTION_KINDS,
  INSPECTION_VIEW_LABELS,
  useInspectionSummary,
  useInspections,
  type InspectionKind,
  type InspectionListItem,
  type InspectionScheduleItem,
  type InspectionView,
} from '../../api/equipmentInspections'
import { useAuth } from '../../auth/authContext'
import { Busy, StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useEquipmentAccess } from './equipmentAccess'
import { GROUP_OPTIONS, parseGroup } from './equipmentGroups'
import { EquipmentGroupTag, WAREHOUSE_LABEL } from './EquipmentParts'
import { AddInspectionModal, EditInspectionModal, RecordInspectionModal } from './InspectionModals'
import { InspectionDue, InspectionResultTag, InspectionStateTag, IntervalText } from './InspectionParts'
import { inspectionTerms } from './inspectionTerms'

const PAGE_SIZE = 20
const VIEWS: InspectionView[] = ['Attention', 'Active', 'Paused', 'All']
const WAREHOUSE = 'kho'

/** Dòng danh sách dưới dạng lịch (cho hộp sửa, ghi kết quả). */
function asSchedule(row: InspectionListItem): InspectionScheduleItem {
  return {
    id: row.id,
    kind: row.kind,
    intervalMonths: row.intervalMonths,
    dueDate: row.dueDate,
    daysLeft: row.daysLeft,
    state: row.state,
    isActive: row.state !== 'Paused',
    note: row.note,
    lastPerformedOn: row.lastPerformedOn,
    lastResult: row.lastResult,
    lastCertificateNumber: row.lastCertificateNumber,
    hasRecords: row.lastPerformedOn !== null,
  }
}

/**
 * Kiểm định, hiệu chuẩn, kiểm xạ (quyết định 74) và bảo hiểm xe máy, xe ô tô (quyết định 77): số lịch quá hạn, không đạt, sắp đến
 * hạn (theo tham số số ngày nhắc trước), danh sách cần xử lý theo hạn; lọc khoa, nhóm thiết bị, loại lịch. Phòng quản lý thiết bị
 * thêm lịch cho nhiều thiết bị, sửa, tạm ngưng; phòng quản lý, kỹ thuật viên ghi kết quả (bảo hiểm: ghi gia hạn). Khoa xem lịch của
 * thiết bị khoa mình.
 */
export function InspectionsPage() {
  const [params, setParams] = useSearchParams()
  const { user } = useAuth()
  const access = useEquipmentAccess()
  const canRecord = access.manage || access.repair
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<InspectionListItem | null>(null)
  const [recording, setRecording] = useState<InspectionListItem | null>(null)

  const rawView = params.get('xem') as InspectionView | null
  const view: InspectionView = rawView && VIEWS.includes(rawView) ? rawView : 'Attention'
  const search = params.get('q') ?? ''
  const place = params.get('khoa') ?? undefined
  const group = parseGroup(params.get('nhom'))
  const rawKind = params.get('loai') as InspectionKind | null
  const kind = rawKind && INSPECTION_KINDS.includes(rawKind) ? rawKind : undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const list = useInspections({
    search,
    view,
    departmentId: place && place !== WAREHOUSE ? place : undefined,
    warehouse: place === WAREHOUSE,
    group,
    kind,
    page,
    pageSize: PAGE_SIZE,
  })
  const summary = useInspectionSummary(true, group)
  const departments = useDepartments(true)
  const own = accountDepartments(user)

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  const placeOptions = access.seesAll
    ? [
        { value: WAREHOUSE, label: WAREHOUSE_LABEL },
        ...(departments.data ?? []).map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` })),
      ]
    : own.map((d) => ({ value: d.id, label: d.name }))

  const columns: TableColumnsType<InspectionListItem> = [
    {
      title: 'Thiết bị',
      render: (_, row) => (
        <>
          <Link to={`/thiet-bi/tai-san/${row.assetId}`}>{row.assetCode}</Link>
          <div>{row.assetName}</div>
          <Space size={4} wrap>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.typeName}
            </Typography.Text>
            <EquipmentGroupTag group={row.group} />
          </Space>
        </>
      ),
    },
    { title: 'Khoa', render: (_, row) => row.departmentName ?? WAREHOUSE_LABEL },
    {
      title: 'Loại, chu kỳ',
      render: (_, row) => (
        <div style={{ whiteSpace: 'nowrap' }}>
          <div>{INSPECTION_KIND_LABELS[row.kind]}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            <IntervalText months={row.intervalMonths} />
          </Typography.Text>
        </div>
      ),
    },
    {
      title: 'Lần gần nhất',
      render: (_, row) =>
        row.lastPerformedOn && row.lastResult ? (
          <Space size={4} wrap>
            <span>{formatDate(row.lastPerformedOn)}</span>
            {/* Bảo hiểm: lần ghi là lần cấp mới, gia hạn (không có Đạt/Không đạt). */}
            {inspectionTerms(row.kind).insurance ? null : <InspectionResultTag result={row.lastResult} />}
            {row.lastCertificateNumber ? (
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {`Số ${row.lastCertificateNumber}`}
              </Typography.Text>
            ) : null}
          </Space>
        ) : (
          <Typography.Text type="secondary">Chưa ghi</Typography.Text>
        ),
    },
    {
      title: 'Hạn, tình trạng',
      render: (_, row) => (
        <Flex vertical gap={4} align="start">
          <InspectionStateTag state={row.state} />
          <InspectionDue dueDate={row.dueDate} daysLeft={row.daysLeft} state={row.state} />
        </Flex>
      ),
    },
    ...(canRecord || access.manage
      ? [
          {
            title: '',
            key: 'actions',
            render: (_: unknown, row: InspectionListItem) => (
              <Flex vertical gap={4} align="start">
                {canRecord && row.state !== 'Paused' ? (
                  <Button size="small" onClick={() => setRecording(row)} aria-label={`${inspectionTerms(row.kind).record} ${row.assetCode}`}>
                    {inspectionTerms(row.kind).record}
                  </Button>
                ) : null}
                {access.manage ? (
                  <Button size="small" type="link" onClick={() => setEditing(row)} aria-label={`Sửa lịch ${row.assetCode}`}>
                    Sửa
                  </Button>
                ) : null}
              </Flex>
            ),
          },
        ]
      : []),
  ]

  const s = summary.data
  const label = (row: InspectionListItem) => `${row.assetCode} · ${row.assetName}`
  return (
    <>
      <PageHeader
        title="Kiểm định, bảo hiểm"
        extra={
          access.manage ? (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)}>
              Thêm lịch
            </Button>
          ) : null
        }
      />
      <Typography.Paragraph type="secondary">
        Lịch kiểm định, hiệu chuẩn, kiểm xạ và hạn bảo hiểm xe (bắt buộc, tự nguyện) của từng thiết bị: phần mềm nhắc lịch quá hạn,
        không đạt và sắp đến hạn{s ? ` (trong ${s.warnDays} ngày tới)` : ''}. Ghi kết quả, ghi gia hạn theo giấy chứng nhận thì hạn mới
        tự tính theo ngày hiệu lực.
      </Typography.Paragraph>
      {summary.isError ? <Alert type="error" showIcon title={errorMessage(summary.error)} style={{ marginBottom: 16 }} /> : null}
      <Busy busy={summary.isFetching}>
        <Row gutter={[16, 16]} style={{ marginBottom: 16 }}>
          <Col xs={12} md={6}>
            <StatTile label="Quá hạn" value={s?.overdue ?? '—'}>
              Đã qua hạn, chưa ghi lần mới
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Không đạt" value={s?.failed ?? '—'}>
              Sửa rồi kiểm định lại
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Sắp đến hạn" value={s?.dueSoon ?? '—'}>
              {s ? `Trong ${s.warnDays} ngày tới` : ' '}
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Đang theo dõi" value={s?.active ?? '—'}>
              Lịch chưa tạm ngưng
            </StatTile>
          </Col>
        </Row>
      </Busy>
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          <Segmented<InspectionView>
            options={VIEWS.map((v) => ({ value: v, label: INSPECTION_VIEW_LABELS[v] }))}
            value={view}
            onChange={(value) => setParam({ xem: value === 'Attention' ? undefined : value })}
          />
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder="Mã, tên, serial, số giấy chứng nhận"
            style={{ width: 300, maxWidth: '100%' }}
            onSearch={(value) => setParam({ q: value.trim() || undefined })}
            aria-label="Tìm lịch kiểm định, bảo hiểm"
          />
          {placeOptions.length > 1 ? (
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder={access.seesAll ? 'Mọi khoa và kho' : 'Mọi khoa của tôi'}
              style={{ minWidth: 200 }}
              options={placeOptions}
              value={place}
              onChange={(value: string | undefined) => setParam({ khoa: value })}
              aria-label="Khoa"
            />
          ) : null}
          <Select
            allowClear
            placeholder="Mọi nhóm"
            style={{ minWidth: 130 }}
            options={GROUP_OPTIONS}
            value={group}
            onChange={(value: string | undefined) => setParam({ nhom: value })}
            aria-label="Nhóm thiết bị"
          />
          <Select
            allowClear
            placeholder="Mọi loại"
            style={{ minWidth: 170 }}
            options={INSPECTION_KINDS.map((k) => ({ value: k, label: INSPECTION_KIND_LABELS[k] }))}
            value={kind}
            onChange={(value: string | undefined) => setParam({ loai: value })}
            aria-label="Loại lịch"
          />
        </Flex>
        {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 16 }} /> : null}
        <Table
          rowKey="id"
          columns={columns}
          dataSource={list.data?.items}
          loading={list.isFetching}
          // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 860 px mới cuộn ngang.
          scroll={{ x: 860 }}
          pagination={{
            current: page,
            pageSize: PAGE_SIZE,
            total: list.data?.totalCount ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total} lịch`,
            onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
          }}
          locale={{
            emptyText:
              view === 'Attention'
                ? 'Không có lịch nào quá hạn, không đạt hay sắp đến hạn.'
                : access.manage
                  ? 'Chưa có lịch nào khớp bộ lọc. Bấm Thêm lịch để lập.'
                  : 'Không có lịch nào khớp bộ lọc.',
          }}
        />
      </Card>
      {adding ? <AddInspectionModal onClose={() => setAdding(false)} /> : null}
      {editing ? <EditInspectionModal schedule={asSchedule(editing)} assetLabel={label(editing)} onClose={() => setEditing(null)} /> : null}
      {recording ? (
        <RecordInspectionModal
          schedule={asSchedule(recording)}
          assetLabel={label(recording)}
          assetStatus={recording.assetStatus}
          onClose={() => setRecording(null)}
        />
      ) : null}
    </>
  )
}
