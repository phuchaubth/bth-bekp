import { DeleteOutlined, EditOutlined, FileExcelOutlined, PlusOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Popconfirm, Select, Space, Spin, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import {
  TRANSITION_METHOD_LABELS,
  depreciationApi,
  formatAmount,
  formatRate,
  useDepreciationRegulation,
  useDepreciationRegulations,
  type CategoryImportResult,
  type DepreciationCategory,
  type DepreciationRegulation,
  type DepreciationRegulationDetail,
  type DepreciationTypeMapping,
} from '../../api/equipmentDepreciation'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useDepreciationSaved, useFileDownload } from './depreciationHelpers'
import { DepreciationImportModal } from './DepreciationImportModal'
import { CategoryModal, RegulationModal } from './DepreciationModals'
import { EquipmentGroupTag } from './EquipmentParts'

const years = (r: DepreciationRegulation) => (r.appliesToYear === null ? `Từ năm ${r.appliesFromYear}` : `${r.appliesFromYear} – ${r.appliesToYear}`)
const life = (c: Pick<DepreciationCategory, 'lifeYears'>) => c.lifeYears ?? 'Ghi riêng từng tài sản'

const importColumns: TableColumnsType<DepreciationCategory> = [
  { title: 'Mã loại', dataIndex: 'code' },
  { title: 'Tên loại tài sản', dataIndex: 'name' },
  { title: 'Nhóm tài sản', dataIndex: 'groupName' },
  { title: 'Số năm sử dụng', align: 'right', render: (_, row) => life(row) },
  { title: 'Tỷ lệ', dataIndex: 'ratePercent', align: 'right', render: (v: number | null) => formatRate(v) },
]

function Categories({ detail }: { detail: DepreciationRegulationDetail }) {
  const [editing, setEditing] = useState<DepreciationCategory | 'new' | null>(null)
  const [importing, setImporting] = useState(false)
  const saved = useDepreciationSaved()
  const download = useFileDownload()
  const { message } = App.useApp()
  const regulation = detail.regulation
  const editable = detail.canManage && !regulation.locked
  const remove = useMutation({
    mutationFn: (categoryId: string) => depreciationApi.deleteCategory(regulation.id, categoryId),
    onSuccess: () => {
      saved()
      void message.success('Đã xóa loại tài sản.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const columns: TableColumnsType<DepreciationCategory> = [
    { title: 'Mã loại', dataIndex: 'code', width: 110 },
    { title: 'Tên loại tài sản', dataIndex: 'name' },
    { title: 'Nhóm tài sản', dataIndex: 'groupName' },
    { title: 'Số năm sử dụng', align: 'right', render: (_, row) => life(row) },
    { title: 'Tỷ lệ hao mòn (% năm)', dataIndex: 'ratePercent', align: 'right', render: (v: number | null) => formatRate(v) },
    ...(editable
      ? ([
          {
            title: '',
            width: 150,
            render: (_, row) => (
              <Space size={0}>
                <Button type="link" size="small" icon={<EditOutlined />} aria-label={`Sửa loại ${row.code}`} onClick={() => setEditing(row)}>
                  Sửa
                </Button>
                <Popconfirm
                  title={`Xóa loại ${row.code}?`}
                  description="Loại đang gắn với loại thiết bị hoặc tài sản thì không xóa được."
                  okText="Xóa"
                  cancelText="Không"
                  okButtonProps={{ danger: true }}
                  onConfirm={() => remove.mutate(row.id)}
                >
                  <Button type="link" size="small" danger icon={<DeleteOutlined />} aria-label={`Xóa loại ${row.code}`}>
                    Xóa
                  </Button>
                </Popconfirm>
              </Space>
            ),
          },
        ] satisfies TableColumnsType<DepreciationCategory>)
      : []),
  ]
  return (
    <Card
      size="small"
      style={{ marginBottom: 16 }}
      title={`Danh mục loại tài sản cố định (${detail.categories.length})`}
      extra={
        <Space wrap>
          <Button
            size="small"
            icon={<FileExcelOutlined />}
            loading={download.isPending}
            onClick={() => download.mutate(() => depreciationApi.categoryFile(regulation.id))}
          >
            Xuất Excel
          </Button>
          {editable ? (
            <>
              <Button size="small" icon={<UploadOutlined />} onClick={() => setImporting(true)}>
                Nhập từ Excel
              </Button>
              <Button size="small" type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>
                Thêm loại
              </Button>
            </>
          ) : null}
        </Space>
      }
    >
      <Table
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={detail.categories}
        scroll={{ x: 'max-content' }}
        locale={{ emptyText: 'Chưa có loại tài sản: thêm từng loại hoặc nhập từ Excel.' }}
        pagination={{ pageSize: 20, showSizeChanger: false, hideOnSinglePage: true }}
      />
      {editing ? (
        <CategoryModal
          regulationId={regulation.id}
          category={editing === 'new' ? null : editing}
          groups={[...new Set(detail.categories.map((c) => c.groupName))]}
          nextOrder={Math.max(0, ...detail.categories.map((c) => c.sortOrder)) + 1}
          onClose={() => setEditing(null)}
        />
      ) : null}
      {importing ? (
        <DepreciationImportModal<DepreciationCategory, CategoryImportResult>
          title={`Nhập danh mục loại tài sản: ${regulation.name}`}
          unit="loại tài sản"
          intro={
            <>
              Bấm <Typography.Text strong>Tải danh mục hiện có</Typography.Text>, sửa hoặc thêm dòng trong Excel rồi chọn lại file. Mã loại
              đã có thì cập nhật, mã mới thì thêm; loại không có trong file được giữ nguyên. Có lỗi thì không nhập dòng nào.
            </>
          }
          templateLabel="Tải danh mục hiện có"
          template={() => depreciationApi.categoryFile(regulation.id)}
          send={(file) => depreciationApi.importCategories(regulation.id, file)}
          columns={importColumns}
          rowKey={(row) => row.code}
          onImported={(result) => {
            saved()
            void message.success(`Đã nhập danh mục: thêm ${result.added}, cập nhật ${result.updated} loại tài sản.`)
          }}
          onClose={() => setImporting(false)}
        />
      ) : null}
    </Card>
  )
}

function Mappings({ detail }: { detail: DepreciationRegulationDetail }) {
  // Chỉ giữ các dòng người dùng đã đổi; dòng chưa đổi lấy theo máy chủ.
  const [changes, setChanges] = useState<Record<string, string | null>>({})
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const regulation = detail.regulation
  const editable = detail.canManage && !regulation.locked
  const current = (m: DepreciationTypeMapping) => (m.typeId in changes ? changes[m.typeId] : m.categoryId)
  const dirty = detail.mappings.some((m) => current(m) !== m.categoryId)
  const save = useMutation({
    mutationFn: () => depreciationApi.saveMappings(regulation.id, detail.mappings.map((m) => ({ typeId: m.typeId, categoryId: current(m) ?? null }))),
    onSuccess: () => {
      setChanges({})
      saved()
      void message.success('Đã lưu phần gắn loại thiết bị.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const options = detail.categories.map((c) => ({
    value: c.id,
    label: `${c.code} · ${c.name}${c.lifeYears ? ` (${c.lifeYears} năm)` : ''}`,
  }))
  const unmapped = detail.mappings.filter((m) => m.isActive && !current(m)).length
  const columns: TableColumnsType<DepreciationTypeMapping> = [
    {
      title: 'Loại thiết bị',
      render: (_, row) => (
        <Space size={4} wrap>
          <span>{`${row.typeCode} · ${row.typeName}`}</span>
          <EquipmentGroupTag group={row.group} />
          {row.isActive ? null : <Tag>Ngưng dùng</Tag>}
        </Space>
      ),
    },
    {
      title: 'Loại tài sản cố định',
      render: (_, row) =>
        editable ? (
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            placeholder="Chưa gắn"
            aria-label={`Loại tài sản của ${row.typeCode}`}
            style={{ width: '100%', minWidth: 320 }}
            options={options}
            value={current(row) ?? undefined}
            onChange={(value: string | undefined) => setChanges((c) => ({ ...c, [row.typeId]: value ?? null }))}
          />
        ) : (
          (options.find((o) => o.value === row.categoryId)?.label ?? <Typography.Text type="secondary">Chưa gắn</Typography.Text>)
        ),
    },
  ]
  return (
    <Card
      size="small"
      title="Gắn loại thiết bị với loại tài sản cố định"
      extra={
        editable ? (
          <Button size="small" type="primary" disabled={!dirty} loading={save.isPending} onClick={() => save.mutate()}>
            Lưu phần gắn
          </Button>
        ) : null
      }
    >
      <Typography.Paragraph type="secondary">
        Thiết bị lấy thời gian sử dụng và tỷ lệ hao mòn theo loại tài sản gắn với loại thiết bị của nó; riêng từng tài sản có thể ghi loại khác
        ở hồ sơ tài sản.
      </Typography.Paragraph>
      {unmapped > 0 ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`${unmapped} loại thiết bị đang dùng chưa gắn loại tài sản: thiết bị thuộc các loại này chưa tính được hao mòn.`}
        />
      ) : null}
      <Table rowKey="typeId" size="small" columns={columns} dataSource={detail.mappings} pagination={false} scroll={{ x: 'max-content' }} />
    </Card>
  )
}

function Detail({ id, onEdit }: { id: string; onEdit: (regulation: DepreciationRegulation) => void }) {
  const query = useDepreciationRegulation(id)
  const detail = query.data?.regulation.id === id ? query.data : undefined
  if (!detail) {
    return query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />
  }
  const r = detail.regulation
  return (
    <>
      <Card
        size="small"
        style={{ marginBottom: 16 }}
        title={r.name}
        extra={
          detail.canManage && !r.locked ? (
            <Button size="small" icon={<EditOutlined />} onClick={() => onEdit(r)}>
              Sửa bộ quy định
            </Button>
          ) : null
        }
      >
        {r.locked ? (
          <Alert
            type="info"
            showIcon
            style={{ marginBottom: 12 }}
            title={`Bộ quy định đã dùng để chốt hao mòn năm ${r.closedYears.join(', ')}: không sửa được nữa (mở chốt các năm đó mới sửa được). Quy định thay đổi thì thêm bộ mới áp dụng từ năm sau.`}
          />
        ) : null}
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Số văn bản">{r.documentNumber ?? '—'}</Descriptions.Item>
          <Descriptions.Item label="Ngày có hiệu lực">{formatDate(r.effectiveFrom)}</Descriptions.Item>
          <Descriptions.Item label="Năm áp dụng">{years(r)}</Descriptions.Item>
          <Descriptions.Item label="Nguyên giá tối thiểu">{`${formatAmount(r.minCost)} đ`}</Descriptions.Item>
          <Descriptions.Item label="Thời gian sử dụng tối thiểu">{`${r.minLifeYears} năm`}</Descriptions.Item>
          <Descriptions.Item label="Tài sản đang dùng dở">{TRANSITION_METHOD_LABELS[r.transitionMethod]}</Descriptions.Item>
          <Descriptions.Item label="Ghi chú" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{r.note ?? '—'}</span>
          </Descriptions.Item>
        </Descriptions>
      </Card>
      <Categories detail={detail} />
      <Mappings key={r.id} detail={detail} />
    </>
  )
}

/**
 * Bộ quy định hao mòn (quyết định 91): mỗi bộ có văn bản, ngày hiệu lực, năm bắt đầu áp dụng, tiêu chuẩn tài sản cố định, danh mục loại
 * tài sản và phần gắn loại thiết bị. Quy định đổi thì thêm bộ mới (chép từ bộ cũ rồi sửa); năm đã chốt giữ số theo bộ đã dùng.
 */
export function DepreciationRegulationsTab({
  canManage,
  selectedId,
  onSelect,
}: {
  canManage: boolean
  selectedId: string | null
  onSelect: (id: string | null) => void
}) {
  const query = useDepreciationRegulations()
  const [editing, setEditing] = useState<DepreciationRegulation | 'new' | null>(null)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const remove = useMutation({
    mutationFn: (id: string) => depreciationApi.deleteRegulation(id),
    onSuccess: (_, id) => {
      if (id === selectedId) onSelect(null)
      saved()
      void message.success('Đã xóa bộ quy định.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const list = query.data
  if (!list) {
    return query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />
  }
  // Chưa chọn: mở bộ đang áp dụng (bộ chưa có năm kết thúc), không có thì bộ cuối.
  const shownId = list.some((r) => r.id === selectedId) ? selectedId : (list.find((r) => r.appliesToYear === null)?.id ?? list.at(-1)?.id ?? null)

  const columns: TableColumnsType<DepreciationRegulation> = [
    {
      title: 'Bộ quy định',
      render: (_, row) => (
        <Space size={4} wrap>
          <Button type="link" style={{ padding: 0, height: 'auto' }} onClick={() => onSelect(row.id)}>
            {row.name}
          </Button>
          {row.appliesToYear === null ? <Tag color="success">Đang áp dụng</Tag> : null}
          {row.locked ? <Tag>Đã dùng để chốt</Tag> : null}
        </Space>
      ),
    },
    { title: 'Ngày có hiệu lực', render: (_, row) => formatDate(row.effectiveFrom) },
    { title: 'Năm áp dụng', render: (_, row) => years(row) },
    { title: 'Nguyên giá tối thiểu', align: 'right', render: (_, row) => formatAmount(row.minCost) },
    { title: 'Số loại tài sản', dataIndex: 'categoryCount', align: 'right' },
    ...(canManage
      ? ([
          {
            title: '',
            width: 80,
            render: (_, row) =>
              row.locked ? null : (
                <Popconfirm
                  title={`Xóa bộ quy định ${row.name}?`}
                  description="Xóa cả danh mục loại tài sản và phần gắn loại thiết bị của bộ này."
                  okText="Xóa"
                  cancelText="Không"
                  okButtonProps={{ danger: true }}
                  onConfirm={() => remove.mutate(row.id)}
                >
                  <Button type="link" size="small" danger icon={<DeleteOutlined />} aria-label={`Xóa bộ quy định ${row.name}`}>
                    Xóa
                  </Button>
                </Popconfirm>
              ),
          },
        ] satisfies TableColumnsType<DepreciationRegulation>)
      : []),
  ]

  return (
    <>
      <Flex justify="space-between" gap={8} wrap style={{ marginBottom: 12 }}>
        <Typography.Text type="secondary">
          Hao mòn của mỗi năm tính theo bộ quy định áp dụng cho năm đó. Khi Nhà nước đổi quy định: thêm bộ mới, năm cũ đã chốt không đổi.
        </Typography.Text>
        {canManage ? (
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>
            Thêm bộ quy định
          </Button>
        ) : null}
      </Flex>
      <Table
        rowKey="id"
        size="small"
        style={{ marginBottom: 16 }}
        columns={columns}
        dataSource={list}
        pagination={false}
        scroll={{ x: 'max-content' }}
        rowClassName={(row) => (row.id === shownId ? 'ant-table-row-selected' : '')}
        locale={{ emptyText: 'Chưa có bộ quy định.' }}
      />
      {shownId ? <Detail key={shownId} id={shownId} onEdit={setEditing} /> : null}
      {editing ? (
        <RegulationModal regulation={editing === 'new' ? null : editing} regulations={list} onSaved={onSelect} onClose={() => setEditing(null)} />
      ) : null}
    </>
  )
}
