import { FileExcelOutlined, ImportOutlined, PlusOutlined, PrinterOutlined, QrcodeOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Input, Select, Space, Table, Typography, type TableColumnsType } from 'antd'
import { Suspense, lazy, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import {
  ASSET_CODE_PATH,
  ASSET_LABELS_PATH,
  ASSET_STATUS_LABELS,
  assetCodeFromScan,
  equipmentApi,
  useAssets,
  useEquipmentTypes,
  type AssetListItem,
  type AssetStatus,
  type EquipmentGroup,
} from '../../api/equipment'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { errorMessage } from '../../utils/formErrors'
import { AssetImportModal } from './AssetImportModal'
import { AssetFormModal } from './AssetModals'
import { useEquipmentAccess } from './equipmentAccess'
import { AssetStatusTag, BreakAtSpaces, EquipmentGroupTag, WAREHOUSE_LABEL, WarrantyText } from './EquipmentParts'
import { GROUP_OPTIONS, parseGroup } from './equipmentGroups'

const CameraScannerModal = lazy(() => import('../patients/CameraScannerModal'))

const PAGE_SIZE = 20
/** Số tem in tối đa một lần (như máy chủ). */
const LABEL_LIMIT = 200
const WAREHOUSE = 'kho'

/**
 * Tài sản (quyết định 70; thiết bị CNTT và y tế, quyết định 74): phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo xem mọi khoa và
 * kho; khoa xem thiết bị của khoa mình. Tìm theo mã, tên, serial, vị trí, người sử dụng, tên máy, IP; lọc nhóm CNTT, y tế, HCQT; quét
 * mã QR trên tem để mở hồ sơ. Phòng quản lý lập hồ sơ, chọn tài sản để in tem. Xuất Excel theo bộ lọc đang chọn; nhập danh sách từ
 * Excel (quyết định 72).
 */
export function AssetsPage() {
  const [params, setParams] = useSearchParams()
  const { user } = useAuth()
  const access = useEquipmentAccess()
  const navigate = useNavigate()
  const { message } = App.useApp()
  const [creating, setCreating] = useState(false)
  const [importing, setImporting] = useState(false)
  const [scanning, setScanning] = useState(false)
  const [selected, setSelected] = useState<string[]>([])

  const search = params.get('q') ?? ''
  const place = params.get('khoa') ?? undefined
  const typeId = params.get('loai') ?? undefined
  const group = parseGroup(params.get('nhom'))
  const rawStatus = params.get('tt') as AssetStatus | null
  const status = rawStatus && rawStatus in ASSET_STATUS_LABELS ? rawStatus : undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const filter = {
    search,
    departmentId: place && place !== WAREHOUSE ? place : undefined,
    warehouse: place === WAREHOUSE,
    typeId,
    status,
    group,
  }
  const assets = useAssets({ ...filter, page, pageSize: PAGE_SIZE })
  const exporting = useMutation({
    mutationFn: () => equipmentApi.exportAssets(filter),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (error) => void message.error(errorMessage(error)),
  })
  const types = useEquipmentTypes()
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

  const openCode = (code: string) => void navigate(`${ASSET_CODE_PATH}?ma=${encodeURIComponent(code)}`)

  /** Máy quét 2D gõ cả đường dẫn trên tem rồi Enter: mở thẳng hồ sơ; chữ thường thì tìm. */
  const onSearch = (value: string) => {
    const code = /^https?:\/\//i.test(value.trim()) ? assetCodeFromScan(value) : null
    if (code) {
      openCode(code)
    } else {
      setParam({ q: value.trim() || undefined })
    }
  }

  const placeOptions = access.seesAll
    ? [
        { value: WAREHOUSE, label: WAREHOUSE_LABEL },
        ...(departments.data ?? []).map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` })),
      ]
    : own.map((d) => ({ value: d.id, label: d.name }))

  // Bảng vừa màn hình 1366 px có menu bên trái mà vẫn thấy khoa, người sử dụng, tên máy, bảo hành, trạng thái (quyết định 77): mã,
  // nhóm, tên, loại gộp một cột (như trang Kiểm định); tên máy, IP (thiết bị y tế, HCQT thường không có) ghi dưới người sử dụng.
  const columns: TableColumnsType<AssetListItem> = [
    {
      title: 'Tài sản',
      render: (_, row) => (
        <>
          <Space size={4} wrap>
            <Link to={`/thiet-bi/tai-san/${row.id}`} style={{ whiteSpace: 'nowrap' }}>
              {row.code}
            </Link>
            <EquipmentGroupTag group={row.group} />
          </Space>
          <div>{row.name}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            <BreakAtSpaces text={[row.typeName, row.model, row.serialNumber && `SN ${row.serialNumber}`].filter(Boolean).join(' · ')} />
          </Typography.Text>
        </>
      ),
    },
    {
      title: 'Khoa, vị trí',
      render: (_, row) => (
        <>
          <div>{row.departmentName ?? WAREHOUSE_LABEL}</div>
          {row.location ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.location}
            </Typography.Text>
          ) : null}
        </>
      ),
    },
    {
      title: (
        <>
          Người dùng, <span style={{ whiteSpace: 'nowrap' }}>tên máy, IP</span>
        </>
      ),
      render: (_, row) =>
        row.assignedTo || row.hostname || row.ipAddress ? (
          <>
            {row.assignedTo ? <div>{row.assignedTo}</div> : null}
            {row.hostname || row.ipAddress ? (
              // Chỉ xuống dòng ở dấu "·", không ngắt giữa tên máy, IP (ở dấu "-", ".").
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {row.hostname ? <span style={{ whiteSpace: 'nowrap' }}>{row.hostname}</span> : null}
                {row.hostname && row.ipAddress ? ' · ' : null}
                {row.ipAddress ? <span style={{ whiteSpace: 'nowrap' }}>{row.ipAddress}</span> : null}
              </Typography.Text>
            ) : null}
          </>
        ) : (
          '—'
        ),
    },
    { title: 'Bảo hành đến', render: (_, row) => <WarrantyText until={row.warrantyUntil} expiringSoon={row.warrantyExpiringSoon} /> },
    { title: 'Trạng thái', render: (_, row) => <AssetStatusTag status={row.status} /> },
  ]

  return (
    <>
      <PageHeader
        title="Tài sản"
        extra={
          <Space wrap>
            <Button icon={<QrcodeOutlined />} onClick={() => setScanning(true)}>
              Quét mã QR
            </Button>
            <Button icon={<FileExcelOutlined />} loading={exporting.isPending} onClick={() => exporting.mutate()}>
              Xuất Excel
            </Button>
            {access.manage ? (
              <>
                <Button icon={<ImportOutlined />} onClick={() => setImporting(true)}>
                  Nhập Excel
                </Button>
                <Button
                  icon={<PrinterOutlined />}
                  disabled={selected.length === 0 || selected.length > LABEL_LIMIT}
                  onClick={() => void navigate(ASSET_LABELS_PATH, { state: { ids: selected } })}
                >
                  In tem QR{selected.length > 0 ? ` (${selected.length})` : ''}
                </Button>
                <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>
                  Lập hồ sơ
                </Button>
              </>
            ) : null}
          </Space>
        }
      />
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder="Mã, tên, serial, vị trí, người dùng, tên máy, IP"
            style={{ width: 360, maxWidth: '100%' }}
            onSearch={onSearch}
            aria-label="Tìm tài sản"
          />
          {placeOptions.length > 1 ? (
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder={access.seesAll ? 'Mọi khoa và kho' : 'Mọi khoa của tôi'}
              style={{ minWidth: 220 }}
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
            // Đổi nhóm thì bỏ loại đang chọn nếu loại đó thuộc nhóm khác.
            onChange={(value: EquipmentGroup | undefined) =>
              setParam({ nhom: value, loai: value && types.data?.find((t) => t.id === typeId)?.group !== value ? undefined : typeId })
            }
            aria-label="Nhóm thiết bị"
          />
          <Select
            allowClear
            placeholder="Mọi loại"
            style={{ minWidth: 180 }}
            options={(types.data ?? []).filter((t) => !group || t.group === group).map((t) => ({ value: t.id, label: t.name }))}
            value={typeId}
            onChange={(value: string | undefined) => setParam({ loai: value })}
            aria-label="Loại thiết bị"
          />
          <Select
            allowClear
            placeholder="Mọi trạng thái"
            style={{ minWidth: 170 }}
            options={(Object.keys(ASSET_STATUS_LABELS) as AssetStatus[]).map((s) => ({ value: s, label: ASSET_STATUS_LABELS[s] }))}
            value={status}
            onChange={(value: AssetStatus | undefined) => setParam({ tt: value })}
            aria-label="Trạng thái"
          />
        </Flex>
        {assets.isError ? <Alert type="error" showIcon title={errorMessage(assets.error)} style={{ marginBottom: 16 }} /> : null}
        {access.manage && selected.length > LABEL_LIMIT ? (
          <Alert type="warning" showIcon title={`In tối đa ${LABEL_LIMIT} tem một lần; đang chọn ${selected.length}.`} style={{ marginBottom: 16 }} />
        ) : null}
        <Table
          rowKey="id"
          columns={columns}
          dataSource={assets.data?.items}
          loading={assets.isFetching}
          // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 900 px mới cuộn ngang.
          scroll={{ x: 900 }}
          rowSelection={
            access.manage
              ? { selectedRowKeys: selected, preserveSelectedRowKeys: true, onChange: (keys) => setSelected(keys.map(String)) }
              : undefined
          }
          pagination={{
            current: page,
            pageSize: PAGE_SIZE,
            total: assets.data?.totalCount ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total} tài sản`,
            onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
          }}
          locale={{
            emptyText: access.manage ? 'Chưa có tài sản nào khớp bộ lọc. Bấm Lập hồ sơ để thêm.' : 'Không có tài sản nào khớp bộ lọc.',
          }}
        />
      </Card>
      {creating ? (
        <AssetFormModal asset={null} onClose={() => setCreating(false)} onSaved={(saved) => void navigate(`/thiet-bi/tai-san/${saved.id}`)} />
      ) : null}
      {importing ? <AssetImportModal onClose={() => setImporting(false)} /> : null}
      {scanning ? (
        <Suspense fallback={null}>
          <CameraScannerModal
            title="Quét mã QR trên tem thiết bị"
            hint="Đưa mã QR trên tem vào khung vuông, giữ yên 1–2 giây."
            onClose={() => setScanning(false)}
            onDetected={(text) => {
              setScanning(false)
              const code = assetCodeFromScan(text)
              if (code) {
                openCode(code)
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
