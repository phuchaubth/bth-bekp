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
  useMissingInspections,
  type InspectionKind,
  type InspectionListItem,
  type InspectionScheduleItem,
  type InspectionView,
  type MissingInspectionItem,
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

/** Các mục của trang: các nhóm lịch và thiết bị chưa lập lịch cần theo dõi (quyết định 82). */
type PageView = InspectionView | 'Missing'
const VIEWS: PageView[] = ['Attention', 'Missing', 'Active', 'Paused', 'All']
const VIEW_LABELS: Record<PageView, string> = { ...INSPECTION_VIEW_LABELS, Missing: 'Chưa lập lịch' }
const WAREHOUSE = 'kho'

/** Thêm lịch: chọn thiết bị trong hộp, hoặc cho một thiết bị và một loại lịch còn thiếu. */
interface Adding {
  asset?: { id: string; label: string; kinds: InspectionKind[] }
  kind?: InspectionKind
}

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
 * Kiểm định, hiệu chuẩn, kiểm xạ (quyết định 74) và bảo hiểm xe máy, xe ô tô (quyết định 77): số lịch hết hạn, đến hạn, gần hạn
 * (theo tham số, quyết định 82), không đạt, chưa lập lịch; danh sách cần xử lý theo hạn; thiết bị thuộc loại cần lịch mà chưa có
 * (mục Chưa lập lịch); lọc khoa, nhóm thiết bị, loại lịch. Phòng quản lý thiết bị thêm lịch cho nhiều thiết bị, sửa, tạm ngưng;
 * phòng quản lý, kỹ thuật viên ghi kết quả (bảo hiểm: ghi gia hạn). Khoa xem lịch của thiết bị khoa mình.
 */
export function InspectionsPage() {
  const [params, setParams] = useSearchParams()
  const { user } = useAuth()
  const access = useEquipmentAccess()
  const canRecord = access.manage || access.repair
  const [adding, setAdding] = useState<Adding | null>(null)
  const [editing, setEditing] = useState<InspectionListItem | null>(null)
  const [recording, setRecording] = useState<InspectionListItem | null>(null)

  const rawView = params.get('xem') as PageView | null
  const view: PageView = rawView && VIEWS.includes(rawView) ? rawView : 'Attention'
  const missingView = view === 'Missing'
  const search = params.get('q') ?? ''
  const place = params.get('khoa') ?? undefined
  const group = parseGroup(params.get('nhom'))
  const rawKind = params.get('loai') as InspectionKind | null
  const kind = rawKind && INSPECTION_KINDS.includes(rawKind) ? rawKind : undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const filter = {
    search,
    departmentId: place && place !== WAREHOUSE ? place : undefined,
    warehouse: place === WAREHOUSE,
    group,
    kind,
    page,
    pageSize: PAGE_SIZE,
  }
  const list = useInspections({ ...filter, view: missingView ? 'Attention' : view }, !missingView)
  const missing = useMissingInspections(filter, missingView)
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

  const missingColumns: TableColumnsType<MissingInspectionItem> = [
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
    { title: 'Cần lập lịch', render: (_, row) => INSPECTION_KIND_LABELS[row.kind] },
    ...(access.manage
      ? [
          {
            title: '',
            key: 'actions',
            render: (_: unknown, row: MissingInspectionItem) => (
              <Button
                size="small"
                onClick={() => setAdding({ asset: { id: row.assetId, label: `${row.assetCode} · ${row.assetName}`, kinds: [row.kind] }, kind: row.kind })}
                aria-label={`Lập lịch ${INSPECTION_KIND_LABELS[row.kind].toLowerCase()} ${row.assetCode}`}
              >
                Lập lịch
              </Button>
            ),
          },
        ]
      : []),
  ]

  const s = summary.data
  const label = (row: InspectionListItem) => `${row.assetCode} · ${row.assetName}`
  const pagination = (total: number | undefined, unit: string) => ({
    current: page,
    pageSize: PAGE_SIZE,
    total: total ?? 0,
    showSizeChanger: false,
    showTotal: (count: number) => `${count} ${unit}`,
    onChange: (next: number) => setParam({ trang: next > 1 ? String(next) : undefined }),
  })
  return (
    <>
      <PageHeader
        title="Kiểm định, bảo hiểm"
        extra={
          access.manage ? (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding({})}>
              Thêm lịch
            </Button>
          ) : null
        }
      />
      <Typography.Paragraph type="secondary">
        Lịch kiểm định, hiệu chuẩn, kiểm xạ và hạn bảo hiểm xe (bắt buộc, tự nguyện) của thiết bị thuộc loại đã ghi cần theo dõi ở{' '}
        <strong>Danh mục và tham số</strong>: phần mềm nhắc lịch <strong>hết hạn</strong>, <strong>đến hạn</strong>
        {s ? ` (trong ${s.dueDays} ngày tới)` : ''}, <strong>gần hạn</strong>
        {s ? ` (trong ${s.warnDays} ngày tới)` : ''}, không đạt; thiết bị cần mà chưa có lịch ở mục <strong>Chưa lập lịch</strong>. Ghi
        kết quả, ghi gia hạn theo giấy chứng nhận thì hạn mới tự tính theo ngày hiệu lực.
      </Typography.Paragraph>
      {summary.isError ? <Alert type="error" showIcon title={errorMessage(summary.error)} style={{ marginBottom: 16 }} /> : null}
      <Busy busy={summary.isFetching}>
        <Row gutter={[16, 16]} style={{ marginBottom: 16 }}>
          <Col xs={12} md={8} xl={4}>
            <StatTile label="Hết hạn" value={s?.overdue ?? '—'}>
              Đã qua hạn, chưa ghi lần mới
            </StatTile>
          </Col>
          <Col xs={12} md={8} xl={4}>
            <StatTile label="Đến hạn" value={s?.due ?? '—'}>
              {s ? (s.dueDays > 0 ? `Trong ${s.dueDays} ngày tới` : 'Hết hạn hôm nay') : ' '}
            </StatTile>
          </Col>
          <Col xs={12} md={8} xl={4}>
            <StatTile label="Gần hạn" value={s?.dueSoon ?? '—'}>
              {s ? `Trong ${s.warnDays} ngày tới` : ' '}
            </StatTile>
          </Col>
          <Col xs={12} md={8} xl={4}>
            <StatTile label="Không đạt" value={s?.failed ?? '—'}>
              Sửa rồi kiểm định lại
            </StatTile>
          </Col>
          <Col xs={12} md={8} xl={4}>
            <StatTile label="Chưa lập lịch" value={s?.missing ?? '—'}>
              Thiết bị cần mà chưa có lịch
            </StatTile>
          </Col>
          <Col xs={12} md={8} xl={4}>
            <StatTile label="Đang theo dõi" value={s?.active ?? '—'}>
              Lịch chưa tạm ngưng
            </StatTile>
          </Col>
        </Row>
      </Busy>
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          {/* Năm mục: điện thoại không đủ bề ngang thì cuộn ngang trong khung, không đẩy cả trang rộng ra. */}
          <div style={{ maxWidth: '100%', minWidth: 0, overflowX: 'auto' }}>
            <Segmented<PageView>
              options={VIEWS.map((v) => ({ value: v, label: VIEW_LABELS[v] }))}
              value={view}
              onChange={(value) => setParam({ xem: value === 'Attention' ? undefined : value })}
            />
          </div>
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder={missingView ? 'Mã, tên, serial' : 'Mã, tên, serial, số giấy chứng nhận'}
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
        {missingView ? (
          <>
            {missing.isError ? <Alert type="error" showIcon title={errorMessage(missing.error)} style={{ marginBottom: 16 }} /> : null}
            <Table
              rowKey={(row) => `${row.assetId}:${row.kind}`}
              columns={missingColumns}
              dataSource={missing.data?.items}
              loading={missing.isFetching}
              scroll={{ x: 640 }}
              pagination={pagination(missing.data?.totalCount, 'lịch chưa lập')}
              locale={{
                emptyText:
                  'Thiết bị thuộc loại cần kiểm định, bảo hiểm đều đã có lịch (loại thiết bị nào cần lịch nào: Danh mục và tham số, thẻ Loại thiết bị).',
              }}
            />
          </>
        ) : (
          <>
            {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 16 }} /> : null}
            <Table
              rowKey="id"
              columns={columns}
              dataSource={list.data?.items}
              loading={list.isFetching}
              // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 860 px mới cuộn ngang.
              scroll={{ x: 860 }}
              pagination={pagination(list.data?.totalCount, 'lịch')}
              locale={{
                emptyText:
                  view === 'Attention'
                    ? 'Không có lịch nào hết hạn, đến hạn, gần hạn hay không đạt.'
                    : access.manage
                      ? 'Chưa có lịch nào khớp bộ lọc. Bấm Thêm lịch để lập.'
                      : 'Không có lịch nào khớp bộ lọc.',
              }}
            />
          </>
        )}
      </Card>
      {adding ? <AddInspectionModal asset={adding.asset} kind={adding.kind} onClose={() => setAdding(null)} /> : null}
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
