import { QrcodeOutlined } from '@ant-design/icons'
import { Alert, App, Button, Card, Checkbox, Col, Flex, Input, Row, Segmented, Select, Table, Typography, type TableColumnsType } from 'antd'
import { Suspense, lazy, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import {
  ASSET_CODE_PATH,
  REPAIR_PRIORITY_LABELS,
  REPAIR_VIEW_LABELS,
  assetCodeFromScan,
  useRepairSummary,
  useRepairs,
  type EquipmentGroup,
  type RepairListItem,
  type RepairPriority,
  type RepairView,
} from '../../api/equipment'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { Busy, StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useEquipmentAccess } from './equipmentAccess'
import './equipment.css'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { GROUP_OPTIONS, parseGroup } from './equipmentGroups'
import { DueText, RankList, RepairPriorityTag, RepairStatusTag } from './RepairParts'

const CameraScannerModal = lazy(() => import('../patients/CameraScannerModal'))

const PAGE_SIZE = 20
const VIEWS = Object.keys(REPAIR_VIEW_LABELS) as RepairView[]
const isClosed = (row: RepairListItem) => row.status === 'Accepted' || row.status === 'Cancelled'

/**
 * Phiếu sửa chữa (quyết định 70, phần 70b): khoa thấy phiếu của khoa mình, Phòng CNTT, kỹ thuật viên, lãnh đạo thấy mọi khoa. Báo
 * hỏng từ hồ sơ thiết bị (quét tem QR). Số liệu 30 ngày: phiếu mở, quá hạn, chờ nghiệm thu, đúng hạn, thời gian xử lý.
 */
export function RepairsPage() {
  const [params, setParams] = useSearchParams()
  const { hasPermission } = useAuth()
  const access = useEquipmentAccess()
  const navigate = useNavigate()
  const { message } = App.useApp()
  const [scanning, setScanning] = useState(false)
  const technician = hasPermission(Permissions.EquipmentRepair)

  const rawView = params.get('xem') as RepairView | null
  const view: RepairView = rawView && VIEWS.includes(rawView) ? rawView : 'Open'
  const search = params.get('q') ?? ''
  const departmentId = params.get('khoa') ?? undefined
  const rawPriority = params.get('muc') as RepairPriority | null
  const priority = rawPriority && rawPriority in REPAIR_PRIORITY_LABELS ? rawPriority : undefined
  const mine = params.get('cuatoi') === '1'
  const group = parseGroup(params.get('nhom'))
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const repairs = useRepairs({ search, view, departmentId, priority, mine, group, page, pageSize: PAGE_SIZE })
  const summary = useRepairSummary()
  const departments = useDepartments(true)

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  /** Mở hồ sơ thiết bị theo mã trên tem, hồ sơ mở ngay hộp báo hỏng (hoặc chỉ ra phiếu đang mở). */
  const reportCode = (code: string) => void navigate(`${ASSET_CODE_PATH}?ma=${encodeURIComponent(code)}&baohong=1`)

  /** Máy quét 2D gõ cả đường dẫn trên tem rồi Enter: mở hồ sơ để báo hỏng; chữ thường thì tìm phiếu. */
  const onSearch = (value: string) => {
    const code = /^https?:\/\//i.test(value.trim()) ? assetCodeFromScan(value) : null
    if (code) {
      reportCode(code)
    } else {
      setParam({ q: value.trim() || undefined })
    }
  }

  // Bảng vừa màn hình 1366 px có menu bên trái mà cột Sự cố vẫn đủ rộng (quyết định 77): giờ báo ghi dưới số phiếu, khoa dưới thiết
  // bị, mức ưu tiên cùng hạn xử lý (hạn tính theo mức), kỹ thuật viên dưới trạng thái.
  const columns: TableColumnsType<RepairListItem> = [
    {
      title: 'Số phiếu, báo lúc',
      render: (_, row) => (
        <>
          <Link to={`/thiet-bi/sua-chua/${row.id}`} style={{ whiteSpace: 'nowrap' }}>
            {row.number}
          </Link>
          <div>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {formatDateTime(row.reportedAtUtc)}
            </Typography.Text>
          </div>
        </>
      ),
    },
    {
      title: 'Thiết bị, khoa',
      render: (_, row) => (
        <>
          <div style={{ whiteSpace: 'nowrap' }}>{row.assetCode}</div>
          <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
            {row.assetName}
          </Typography.Text>
          <div>{row.departmentName ?? WAREHOUSE_LABEL}</div>
        </>
      ),
    },
    {
      title: 'Sự cố',
      render: (_, row) => (
        <Typography.Paragraph ellipsis={{ rows: 2 }} style={{ marginBottom: 0, maxWidth: 280 }}>
          {row.description}
        </Typography.Paragraph>
      ),
    },
    {
      title: 'Mức, hạn xử lý',
      // Ngày giờ và nhãn xếp dưới nhau: không nhận thêm bề ngang (để dành cho cột Sự cố).
      width: 170,
      render: (_, row) => (
        <Flex vertical gap={4} align="start">
          <RepairPriorityTag priority={row.priority} />
          <DueText due={row.dueAtUtc} overdue={row.overdue} paused={row.paused} closed={isClosed(row) || row.status === 'Completed'} />
        </Flex>
      ),
    },
    {
      title: (
        <>
          Trạng thái, <span style={{ whiteSpace: 'nowrap' }}>kỹ thuật viên</span>
        </>
      ),
      render: (_, row) => (
        <Flex vertical gap={4} align="start">
          <RepairStatusTag status={row.status} />
          {row.technicianName ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.technicianName}
            </Typography.Text>
          ) : null}
        </Flex>
      ),
    },
  ]

  const s = summary.data

  return (
    <>
      <PageHeader
        title="Phiếu sửa chữa"
        extra={
          <Button icon={<QrcodeOutlined />} onClick={() => setScanning(true)}>
            Báo hỏng (quét tem)
          </Button>
        }
      />
      <Typography.Paragraph type="secondary">
        Báo hỏng: quét mã QR trên tem thiết bị bằng camera (nút Báo hỏng) hoặc máy quét vào ô tìm, hay mở hồ sơ ở Tài sản rồi bấm Báo
        hỏng. Hạn xử lý tính theo mức ưu tiên và giờ làm việc.
      </Typography.Paragraph>
      {summary.isError ? <Alert type="error" showIcon title={errorMessage(summary.error)} style={{ marginBottom: 16 }} /> : null}
      {s ? (
        <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
          <Col xs={12} md={6}>
            <StatTile label="Đang mở" value={s.open}>
              {s.paused > 0 ? `${s.paused} phiếu đang chờ linh kiện, hãng` : 'Chưa hoàn thành'}
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Quá hạn" value={<span style={{ color: s.overdue > 0 ? 'var(--ant-color-error, #cf1322)' : undefined }}>{s.overdue}</span>}>
              Chưa hoàn thành, đã qua hạn
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Chờ nghiệm thu" value={s.awaitingAcceptance}>
              Đã sửa, chờ khoa nghiệm thu
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Hoàn thành 30 ngày" value={s.completed}>
              {s.onTimeRate === null ? 'Chưa có phiếu hoàn thành' : `Đúng hạn ${s.onTimeRate.toLocaleString('vi-VN')}%`}
              {s.averageResolutionHours === null ? '' : `, xử lý trung bình ${s.averageResolutionHours.toLocaleString('vi-VN')} giờ`}
            </StatTile>
          </Col>
        </Row>
      ) : null}
      <Card style={{ marginBottom: 16 }}>
        <Flex gap={12} wrap style={{ marginBottom: 16 }} align="center">
          <Segmented
            className="equipment-views"
            value={view}
            options={VIEWS.map((v) => ({ value: v, label: REPAIR_VIEW_LABELS[v] }))}
            onChange={(value) => setParam({ xem: value === 'Open' ? undefined : value })}
          />
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder="Số phiếu, mã, tên thiết bị, sự cố, người báo"
            style={{ width: 320, maxWidth: '100%' }}
            onSearch={onSearch}
            aria-label="Tìm phiếu"
          />
          {access.seesAll ? (
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder="Mọi khoa"
              style={{ minWidth: 200 }}
              options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))}
              value={departmentId}
              onChange={(value: string | undefined) => setParam({ khoa: value })}
              aria-label="Khoa"
            />
          ) : null}
          <Select
            allowClear
            placeholder="Mọi mức"
            style={{ minWidth: 140 }}
            options={(Object.keys(REPAIR_PRIORITY_LABELS) as RepairPriority[]).map((p) => ({ value: p, label: REPAIR_PRIORITY_LABELS[p] }))}
            value={priority}
            onChange={(value: RepairPriority | undefined) => setParam({ muc: value })}
            aria-label="Mức ưu tiên"
          />
          <Select
            allowClear
            placeholder="Mọi nhóm"
            style={{ minWidth: 130 }}
            options={GROUP_OPTIONS}
            value={group}
            onChange={(value: EquipmentGroup | undefined) => setParam({ nhom: value })}
            aria-label="Nhóm thiết bị"
          />
          {technician ? (
            <Checkbox checked={mine} onChange={(e) => setParam({ cuatoi: e.target.checked ? '1' : undefined })}>
              Phiếu của tôi
            </Checkbox>
          ) : null}
        </Flex>
        {repairs.isError ? <Alert type="error" showIcon title={errorMessage(repairs.error)} style={{ marginBottom: 16 }} /> : null}
        <Table
          rowKey="id"
          columns={columns}
          dataSource={repairs.data?.items}
          loading={repairs.isFetching}
          // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 900 px mới cuộn ngang.
          scroll={{ x: 900 }}
          pagination={{
            current: page,
            pageSize: PAGE_SIZE,
            total: repairs.data?.totalCount ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total} phiếu`,
            onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
          }}
          locale={{ emptyText: view === 'Open' ? 'Không có phiếu còn việc.' : 'Không có phiếu nào.' }}
        />
      </Card>
      {s ? (
        <Card title="30 ngày gần đây" size="small">
          <Busy busy={summary.isFetching}>
            <Row gutter={[24, 16]}>
              <Col xs={24} md={8}>
                <RankList title="Phiếu báo theo khoa" items={s.byDepartment} empty="Chưa có phiếu." />
              </Col>
              <Col xs={24} md={8}>
                <RankList title="Nguyên nhân (phiếu hoàn thành)" items={s.byCause} empty="Chưa có phiếu hoàn thành." />
              </Col>
              <Col xs={24} md={8}>
                <RankList title="Kỹ thuật viên (phiếu hoàn thành)" items={s.byTechnician} empty="Chưa có phiếu hoàn thành." />
              </Col>
            </Row>
          </Busy>
        </Card>
      ) : null}
      {scanning ? (
        <Suspense fallback={null}>
          <CameraScannerModal
            title="Quét mã QR trên tem thiết bị hỏng"
            hint="Đưa mã QR trên tem vào khung vuông, giữ yên 1–2 giây."
            onClose={() => setScanning(false)}
            onDetected={(text) => {
              setScanning(false)
              const code = assetCodeFromScan(text)
              if (code) {
                reportCode(code)
              } else {
                void message.error('Mã QR này không phải tem thiết bị của phần mềm.')
              }
            }}
          />
        </Suspense>
      ) : null}
    </>
  )
}
