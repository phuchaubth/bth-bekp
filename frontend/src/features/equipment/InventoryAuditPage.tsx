import { ArrowLeftOutlined, PrinterOutlined, QrcodeOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  Checkbox,
  Col,
  Flex,
  Form,
  Input,
  Modal,
  Popconfirm,
  Progress,
  Radio,
  Row,
  Segmented,
  Select,
  Space,
  Spin,
  Table,
  Tag,
  Typography,
  type TableColumnsType,
} from 'antd'
import { Suspense, lazy, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { assetCodeFromScan, equipmentKeys } from '../../api/equipment'
import {
  INVENTORY_CONDITION_LABELS,
  inventoryApi,
  inventoryKeys,
  inventoryReportPath,
  useInventory,
  type FoundPlace,
  type InventoryAudit,
  type InventoryCondition,
  type InventoryLine,
  type InventoryResult,
  type InventoryScan,
} from '../../api/equipmentInventory'
import { ApiError } from '../../api/http'
import { StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors } from './equipmentAccess'
import './equipment.css'
import { withLine } from './inventoryCache'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { InventoryResultTag } from './InventoryParts'

const CameraScannerModal = lazy(() => import('../patients/CameraScannerModal'))

/** Nơi thấy trên ô chọn: '' là đúng nơi trên sổ, 'kho' là kho Phòng CNTT, còn lại là mã khoa. */
const PLACE_BOOK = ''
const PLACE_WAREHOUSE = 'kho'
const CONDITIONS = Object.keys(INVENTORY_CONDITION_LABELS) as InventoryCondition[]

function placeOf(value: string): FoundPlace {
  if (value === PLACE_WAREHOUSE) {
    return { foundDepartmentId: null, foundInWarehouse: true }
  }
  return { foundDepartmentId: value || null, foundInWarehouse: false }
}

type Filter = 'all' | InventoryResult | 'relabel'

const FILTERS: { value: Filter; label: string }[] = [
  { value: 'all', label: 'Tất cả' },
  { value: 'Pending', label: 'Chưa kiểm' },
  { value: 'Matched', label: 'Khớp' },
  { value: 'WrongLocation', label: 'Sai vị trí' },
  { value: 'WrongCondition', label: 'Sai tình trạng' },
  { value: 'Extra', label: 'Thừa' },
  { value: 'Missing', label: 'Thiếu' },
  { value: 'relabel', label: 'Cần in lại tem' },
]

interface LastScan {
  type: 'success' | 'warning' | 'info' | 'error'
  text: string
}

/** Câu báo sau mỗi lần quét: khớp (xanh), lệch sổ (vàng), quét lại (thêm ghi chú). */
function describe(scan: InventoryScan): LastScan {
  const { line, again } = scan
  const label = `${line.code ?? ''} · ${line.name}`
  const prefix = again ? 'Đã ghi trước đó, cập nhật kết quả mới. ' : ''
  switch (line.result) {
    case 'Matched':
      return { type: again ? 'info' : 'success', text: `${prefix}${label}: khớp sổ sách.` }
    case 'Extra':
      return { type: 'warning', text: `${prefix}${label}: không có trong danh sách của đợt (sổ ghi ${line.bookDepartmentName ?? '—'}).` }
    case 'WrongLocation':
      return { type: 'warning', text: `${prefix}${label}: thấy tại ${line.foundDepartmentName}, sổ ghi ${line.bookDepartmentName}.` }
    default:
      return { type: 'warning', text: `${prefix}${label}: tình trạng khác sổ.` }
  }
}

interface UnknownValues {
  code?: string
  description: string
  place: string
  condition: InventoryCondition
  note?: string
}

/** Ghi tài sản thừa chưa có hồ sơ (mã không có trong phần mềm, tem không đọc được): mô tả và nơi thấy bắt buộc. */
function UnknownModal({ audit, code, onClose, onSaved }: { audit: InventoryAudit; code: string; onClose: () => void; onSaved: (scan: InventoryScan) => void }) {
  const [form] = Form.useForm<UnknownValues>()
  const [errors, setErrors] = useState<string[]>([])
  const departments = useDepartments(true)
  const save = useMutation({
    mutationFn: (values: UnknownValues) => {
      const place = placeOf(values.place)
      return inventoryApi.unknown(audit.id, {
        code: values.code?.trim() || null,
        description: values.description.trim(),
        ...place,
        condition: values.condition,
        note: values.note?.trim() || null,
      })
    },
    onMutate: () => setErrors([]),
    onSuccess: (scan) => {
      onSaved(scan)
      onClose()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Modal open title="Ghi tài sản thừa chưa có hồ sơ" okText="Ghi" onOk={() => form.submit()} confirmLoading={save.isPending} onCancel={onClose} destroyOnHidden>
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form form={form} layout="vertical" requiredMark={false} initialValues={{ code, condition: 'Good' }} onFinish={(values) => save.mutate(values)}>
        <Form.Item name="code" label="Mã trên tem (nếu còn đọc được)">
          <Input maxLength={40} />
        </Form.Item>
        <Form.Item name="description" label="Mô tả tài sản" rules={[{ required: true, whitespace: true, message: 'Nhập mô tả tài sản thừa.' }]}>
          <Input.TextArea maxLength={500} autoSize={{ minRows: 2, maxRows: 4 }} placeholder="Loại, hãng, model, serial nếu có" />
        </Form.Item>
        <Form.Item name="place" label="Nơi thấy" rules={[{ required: true, message: 'Chọn nơi thấy.' }]}>
          <Select
            showSearch
            optionFilterProp="label"
            options={[
              { value: PLACE_WAREHOUSE, label: WAREHOUSE_LABEL },
              ...(departments.data ?? []).map((d) => ({ value: d.id, label: d.name })),
            ]}
          />
        </Form.Item>
        <Form.Item name="condition" label="Tình trạng">
          <Radio.Group optionType="button" options={CONDITIONS.map((c) => ({ value: c, label: INVENTORY_CONDITION_LABELS[c] }))} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input maxLength={500} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/**
 * Ô quét: máy quét 2D gõ đường dẫn trên tem (hoặc gõ tay mã) rồi Enter, hoặc bấm Quét bằng camera. Nơi thấy, tình trạng giữ nguyên
 * giữa các lần quét (kiểm từng phòng); "Cần in lại tem" bỏ chọn sau mỗi lần.
 */
function ScanPanel({ audit }: { audit: InventoryAudit }) {
  const [code, setCode] = useState('')
  const [place, setPlace] = useState(PLACE_BOOK)
  const [condition, setCondition] = useState<InventoryCondition>('Good')
  const [relabel, setRelabel] = useState(false)
  const [last, setLast] = useState<LastScan | null>(null)
  const [unknown, setUnknown] = useState<string | null>(null)
  const [extraCode, setExtraCode] = useState<string | null>(null)
  const [camera, setCamera] = useState(false)
  const departments = useDepartments(true)
  const queryClient = useQueryClient()

  const saved = (scan: InventoryScan) => {
    queryClient.setQueryData<InventoryAudit>(inventoryKeys.audit(audit.id), (current) => (current ? withLine(current, scan.line) : current))
    void queryClient.invalidateQueries({ queryKey: inventoryKeys.list })
    setLast(describe(scan))
    setUnknown(null)
  }

  const scan = useMutation({
    mutationFn: (value: string) =>
      inventoryApi.scan(audit.id, { code: value, ...placeOf(place), condition, needsRelabel: relabel, note: null }),
    onSuccess: (result) => {
      saved(result)
      setCode('')
      setRelabel(false)
    },
    onError: (error, value) => {
      if (error instanceof ApiError && error.code === 'equipment.inventory_unknown_code') {
        setUnknown(value)
        setLast({ type: 'error', text: error.message })
      } else {
        setUnknown(null)
        setLast({ type: 'error', text: errorMessage(error) })
      }
    },
  })

  const submit = (raw: string) => {
    const text = raw.trim()
    if (!text) {
      return
    }
    // Đường dẫn trên tem hoặc mã gõ tay; nội dung khác vẫn gửi để máy chủ báo không có trong phần mềm.
    scan.mutate(assetCodeFromScan(text) ?? text.toUpperCase())
  }

  return (
    <Card size="small" title="Quét tem" style={{ marginBottom: 16 }}>
      <Flex gap={12} wrap align="center" style={{ marginBottom: 12 }}>
        <Input.Search
          autoFocus
          allowClear
          value={code}
          onChange={(e) => setCode(e.target.value)}
          onSearch={submit}
          enterButton="Ghi nhận"
          loading={scan.isPending}
          placeholder="Quét tem hoặc gõ mã rồi Enter"
          style={{ width: 420, maxWidth: '100%' }}
          aria-label="Mã tài sản"
        />
        <Button icon={<QrcodeOutlined />} onClick={() => setCamera(true)}>
          Quét bằng camera
        </Button>
      </Flex>
      <Flex gap={16} wrap align="center">
        <Space>
          <Typography.Text>Nơi thấy</Typography.Text>
          <Select
            showSearch
            optionFilterProp="label"
            style={{ minWidth: 220 }}
            value={place}
            onChange={setPlace}
            aria-label="Nơi thấy"
            options={[
              { value: PLACE_BOOK, label: 'Đúng nơi trên sổ' },
              { value: PLACE_WAREHOUSE, label: WAREHOUSE_LABEL },
              ...(departments.data ?? []).map((d) => ({ value: d.id, label: d.name })),
            ]}
          />
        </Space>
        <Radio.Group
          optionType="button"
          value={condition}
          onChange={(e) => setCondition(e.target.value as InventoryCondition)}
          aria-label="Tình trạng"
          options={CONDITIONS.map((c) => ({ value: c, label: INVENTORY_CONDITION_LABELS[c] }))}
        />
        <Checkbox checked={relabel} onChange={(e) => setRelabel(e.target.checked)}>
          Cần in lại tem
        </Checkbox>
      </Flex>
      {last ? (
        <Alert
          type={last.type}
          showIcon
          title={last.text}
          style={{ marginTop: 12 }}
          action={
            unknown !== null ? (
              <Button size="small" onClick={() => setExtraCode(unknown)}>
                Ghi tài sản thừa
              </Button>
            ) : undefined
          }
        />
      ) : null}
      {extraCode !== null ? <UnknownModal audit={audit} code={extraCode} onClose={() => setExtraCode(null)} onSaved={saved} /> : null}
      {camera ? (
        <Suspense fallback={null}>
          <CameraScannerModal
            title="Quét mã QR trên tem thiết bị"
            hint="Đưa mã QR trên tem vào khung vuông, giữ yên 1–2 giây."
            onClose={() => setCamera(false)}
            onDetected={(text) => {
              setCamera(false)
              submit(text)
            }}
          />
        </Suspense>
      ) : null}
    </Card>
  )
}

const lineColumns: TableColumnsType<InventoryLine> = [
  {
    title: 'Tài sản',
    render: (_, row) => (
      <>
        <div style={{ whiteSpace: 'nowrap' }}>
          {row.assetId ? <Link to={`/thiet-bi/tai-san/${row.assetId}`}>{row.code}</Link> : (row.code ?? '(không mã)')}
        </div>
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {row.name}
        </Typography.Text>
      </>
    ),
  },
  { title: 'Khoa trên sổ', render: (_, row) => row.bookDepartmentName ?? '—' },
  { title: 'Nơi thấy', render: (_, row) => row.foundDepartmentName ?? '—' },
  {
    title: <span style={{ whiteSpace: 'nowrap' }}>Tình trạng</span>,
    render: (_, row) => (row.condition ? INVENTORY_CONDITION_LABELS[row.condition] : '—'),
  },
  {
    title: 'Kết quả',
    render: (_, row) => (
      <Space size={4} wrap>
        <InventoryResultTag result={row.result} />
        {row.result === 'WrongLocation' && row.wrongCondition ? <Tag color="orange">Sai tình trạng</Tag> : null}
        {row.needsRelabel ? <Tag color="blue">Cần in lại tem</Tag> : null}
      </Space>
    ),
  },
  {
    title: 'Người ghi',
    render: (_, row) =>
      row.foundByName ? (
        <>
          <div>{row.foundByName}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12, whiteSpace: 'nowrap' }}>
            {formatDateTime(row.foundAtUtc)}
          </Typography.Text>
        </>
      ) : (
        '—'
      ),
  },
]

/** Một đợt kiểm kê: quét tem, tiến độ theo khoa, đối chiếu từng tài sản, khóa sổ, in biên bản. */
export function InventoryAuditPage() {
  const { id = '' } = useParams()
  const audit = useInventory(id)
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [filter, setFilter] = useState<Filter>('all')
  const [search, setSearch] = useState('')
  const close = useMutation({
    mutationFn: () => inventoryApi.close(id),
    onSuccess: (closed) => {
      queryClient.setQueryData(inventoryKeys.audit(id), closed)
      void queryClient.invalidateQueries({ queryKey: inventoryKeys.list })
      void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
      void message.success('Đã khóa sổ đợt kiểm kê.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const data = audit.data

  if (audit.isError) {
    return (
      <>
        <PageHeader title="Đợt kiểm kê" />
        <Alert type="error" showIcon title={errorMessage(audit.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const listed = data.lines.filter((l) => l.listed).length
  const found = data.lines.filter((l) => l.listed && l.found).length
  const text = search.trim().toLowerCase()
  const shown = data.lines.filter(
    (l) =>
      (filter === 'all' || (filter === 'relabel' ? l.needsRelabel : l.result === filter)) &&
      (!text || (l.code ?? '').toLowerCase().includes(text) || l.name.toLowerCase().includes(text)),
  )
  const open = data.status === 'Open'
  return (
    <>
      <Link to="/thiet-bi/kiem-ke">
        <ArrowLeftOutlined /> Kiểm kê thiết bị
      </Link>
      <PageHeader
        title={data.name}
        extra={
          <Space wrap>
            <Button icon={<PrinterOutlined />} onClick={() => void navigate(inventoryReportPath(data.id))}>
              In biên bản
            </Button>
            {data.actions.close ? (
              <Popconfirm
                title="Khóa sổ đợt kiểm kê?"
                description={`Tài sản chưa kiểm (${data.results.Pending}) sẽ tính là thiếu; sau khi khóa không quét, sửa được nữa.`}
                okText="Khóa sổ"
                cancelText="Không"
                onConfirm={() => close.mutate()}
              >
                <Button danger loading={close.isPending}>
                  Khóa sổ
                </Button>
              </Popconfirm>
            ) : null}
          </Space>
        }
      />
      <Typography.Paragraph type="secondary">
        {`${data.scopeLabel} · Lập ${formatDateTime(data.createdAtUtc)}, ${data.createdByName}`}
        {data.closedAtUtc ? ` · Khóa sổ ${formatDateTime(data.closedAtUtc)}, ${data.closedByName}` : ''}
        {data.note ? ` · ${data.note}` : ''}
      </Typography.Paragraph>
      <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
        <Col xs={12} md={6}>
          <StatTile label="Đã kiểm" value={`${found}/${listed}`}>
            <Progress percent={listed === 0 ? 0 : Math.round((found * 100) / listed)} size="small" />
          </StatTile>
        </Col>
        <Col xs={12} md={6}>
          <StatTile label="Khớp" value={data.results.Matched}>
            Đúng khoa, tình trạng phù hợp sổ
          </StatTile>
        </Col>
        <Col xs={12} md={6}>
          <StatTile label="Lệch sổ" value={data.results.WrongLocation + data.results.WrongCondition}>
            {`Sai vị trí ${data.results.WrongLocation}, sai tình trạng ${data.results.WrongCondition}`}
          </StatTile>
        </Col>
        <Col xs={12} md={6}>
          <StatTile label={open ? 'Chưa kiểm' : 'Thiếu'} value={open ? data.results.Pending : data.results.Missing}>
            {`Thừa ${data.results.Extra}, cần in lại tem ${data.needsRelabel}`}
          </StatTile>
        </Col>
      </Row>
      {data.actions.scan ? <ScanPanel audit={data} /> : null}
      {!open ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title="Đợt đã khóa sổ. Kết quả không tự sửa hồ sơ tài sản: phòng quản lý thiết bị sửa khoa, trạng thái ở hồ sơ hoặc làm điều chuyển, thanh lý theo biên bản."
        />
      ) : null}
      <Card size="small" title="Tiến độ theo khoa (khoa trên sổ)" style={{ marginBottom: 16 }}>
        <Table
          rowKey="key"
          size="small"
          pagination={false}
          dataSource={data.progress}
          columns={[
            { title: 'Khoa', dataIndex: 'label' },
            { title: 'Đã kiểm', render: (_, row) => `${row.found}/${row.listed}` },
            {
              title: 'Tiến độ',
              render: (_, row) => <Progress percent={row.listed === 0 ? 0 : Math.round((row.found * 100) / row.listed)} size="small" style={{ minWidth: 140 }} />,
            },
          ]}
        />
      </Card>
      <Card size="small" title="Đối chiếu">
        <Flex gap={12} wrap style={{ marginBottom: 12 }} align="center">
          <Segmented className="equipment-views" value={filter} onChange={(value) => setFilter(value as Filter)} options={FILTERS} />
          <Input.Search allowClear placeholder="Mã, tên tài sản" style={{ width: 240 }} onSearch={setSearch} aria-label="Tìm tài sản" />
        </Flex>
        <Table
          rowKey="id"
          size="small"
          columns={lineColumns}
          dataSource={shown}
          pagination={{ pageSize: 50, hideOnSinglePage: true, showSizeChanger: false, showTotal: (total) => `${total} tài sản` }}
          // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái (quyết định 77); hẹp hơn 760 px mới cuộn ngang.
          scroll={{ x: 760 }}
          locale={{ emptyText: 'Không có tài sản nào.' }}
        />
      </Card>
    </>
  )
}
