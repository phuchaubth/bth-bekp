import { EditOutlined, FileExcelOutlined, UploadOutlined } from '@ant-design/icons'
import { Alert, App, Button, Flex, Form, Input, InputNumber, Space, Spin, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useMemo, useState } from 'react'
import { Link } from 'react-router'
import {
  depreciationApi,
  formatAmount,
  useAssetBalances,
  type AssetBalance,
  type BalanceImportResult,
  type BalanceImportRow,
} from '../../api/equipmentDepreciation'
import { errorMessage } from '../../utils/formErrors'
import { useDepreciationSaved, useFileDownload } from './depreciationHelpers'
import { DepreciationImportModal } from './DepreciationImportModal'
import { AssetFinanceModal } from './DepreciationModals'
import { EquipmentGroupTag } from './EquipmentParts'

const orDash = (value: string | number | null) => value ?? '—'

const importColumns: TableColumnsType<BalanceImportRow> = [
  { title: 'Dòng', dataIndex: 'row', width: 70 },
  { title: 'Mã tài sản', dataIndex: 'assetCode' },
  { title: 'Tên tài sản', dataIndex: 'assetName' },
  { title: 'Nguyên giá', dataIndex: 'cost', align: 'right', render: (v: number) => formatAmount(v) },
  { title: 'Năm bắt đầu', dataIndex: 'startYear', align: 'right', render: orDash },
  { title: 'Hao mòn lũy kế', dataIndex: 'openingAccumulated', align: 'right', render: (v: number | null) => formatAmount(v) },
  { title: 'Mã loại', dataIndex: 'categoryCode', render: orDash },
  { title: 'Số năm riêng', dataIndex: 'lifeYears', align: 'right', render: orDash },
  { title: 'Đặc thù', dataIndex: 'special', render: (v: boolean) => (v ? 'Có' : '') },
]

function BalanceImportModal({ onClose }: { onClose: () => void }) {
  const [openingYear, setOpeningYear] = useState<number | null>(dayjs().year() - 1)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  return (
    <DepreciationImportModal<BalanceImportRow, BalanceImportResult>
      title="Nhập nguyên giá và số dư đầu kỳ từ Excel"
      unit="tài sản"
      intro={
        <>
          Bấm <Typography.Text strong>Tải file số dư</Typography.Text> để lấy danh sách tài sản đang có (mỗi dòng một mã tài sản), ghi nguyên
          giá, năm bắt đầu tính hao mòn và hao mòn lũy kế theo sổ kế toán rồi chọn lại file. Dòng để trống hao mòn lũy kế thì giữ số đang
          có. Phần mềm kiểm tra cả file trước: có lỗi thì không nhập dòng nào.
        </>
      }
      extra={
        <Form layout="vertical">
          <Form.Item
            label="Số dư tính đến 31/12 năm"
            htmlFor="balance-opening-year"
            extra="Phần mềm tính hao mòn tiếp từ năm sau năm này."
            validateStatus={openingYear === null ? 'error' : undefined}
            help={openingYear === null ? 'Nhập năm của số dư.' : undefined}
          >
            <InputNumber id="balance-opening-year" min={1950} max={2100} precision={0} value={openingYear} onChange={setOpeningYear} />
          </Form.Item>
        </Form>
      }
      extraKey={openingYear ?? ''}
      templateLabel="Tải file số dư"
      template={() => depreciationApi.balanceFile()}
      send={(file) => depreciationApi.importBalances({ ...file, openingYear: openingYear ?? 0 })}
      columns={importColumns}
      rowKey={(row) => row.row}
      onImported={(result) => {
        saved()
        void message.success(`Đã nhập số dư của ${result.rows.length} tài sản (đến 31/12/${result.openingYear}).`)
      }}
      onClose={onClose}
    />
  )
}

/**
 * Nguyên giá và số dư đầu kỳ (quyết định 91): mỗi tài sản một dòng với nguyên giá, năm bắt đầu tính hao mòn, hao mòn lũy kế lấy từ sổ kế
 * toán. Phòng TCKT sửa từng tài sản hoặc nhập cả danh sách từ Excel; tài sản đã có năm chốt thì bị khóa.
 */
export function DepreciationBalancesTab({ canManage }: { canManage: boolean }) {
  const query = useAssetBalances()
  const download = useFileDownload()
  const [search, setSearch] = useState('')
  const [importing, setImporting] = useState(false)
  const [editing, setEditing] = useState<string | null>(null)
  const [onlyMissing, setOnlyMissing] = useState(false)
  const rows = useMemo(() => {
    const text = search.trim().toLocaleLowerCase('vi')
    return (query.data ?? []).filter(
      (b) =>
        (!onlyMissing || b.openingAccumulated === null) &&
        (text === '' || `${b.assetCode} ${b.assetName} ${b.departmentName}`.toLocaleLowerCase('vi').includes(text)),
    )
  }, [query.data, search, onlyMissing])

  if (!query.data) {
    return query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />
  }
  const missing = query.data.filter((b) => b.openingAccumulated === null).length

  const columns: TableColumnsType<AssetBalance> = [
    {
      title: 'Tài sản',
      render: (_, row) => (
        <>
          <Link to={`/thiet-bi/tai-san/${row.assetId}`}>{row.assetCode}</Link>
          <div>{row.assetName}</div>
        </>
      ),
    },
    {
      title: 'Khoa, loại thiết bị',
      render: (_, row) => (
        <>
          <div>{row.departmentName}</div>
          <Space size={4} wrap>
            <Typography.Text type="secondary">{row.typeName}</Typography.Text>
            <EquipmentGroupTag group={row.group} />
          </Space>
        </>
      ),
    },
    { title: 'Nguyên giá', dataIndex: 'cost', align: 'right', render: (v: number) => formatAmount(v) },
    { title: 'Năm bắt đầu', dataIndex: 'startYear', align: 'right', render: orDash },
    {
      title: 'Hao mòn lũy kế đầu kỳ',
      align: 'right',
      render: (_, row) =>
        row.openingAccumulated === null ? (
          <Typography.Text type="secondary">Chưa nhập</Typography.Text>
        ) : (
          <>
            <div>{formatAmount(row.openingAccumulated)}</div>
            <Typography.Text type="secondary">{`đến 31/12/${row.openingYear}`}</Typography.Text>
          </>
        ),
    },
    { title: 'Loại ghi riêng', dataIndex: 'categoryCode', render: orDash },
    { title: 'Số năm riêng', dataIndex: 'lifeYears', align: 'right', render: orDash },
    {
      title: 'Ghi chú',
      render: (_, row) => (
        <Space size={4} wrap>
          {row.special ? <Tag color="purple">Đặc thù</Tag> : null}
          {row.locked ? <Tag>Đã có năm chốt</Tag> : null}
        </Space>
      ),
    },
    ...(canManage
      ? ([
          {
            title: '',
            width: 70,
            render: (_, row) => (
              <Button type="link" size="small" icon={<EditOutlined />} aria-label={`Sửa ${row.assetCode}`} onClick={() => setEditing(row.assetId)}>
                Sửa
              </Button>
            ),
          },
        ] satisfies TableColumnsType<AssetBalance>)
      : []),
  ]

  return (
    <>
      <Flex justify="space-between" gap={8} wrap style={{ marginBottom: 12 }}>
        <Space wrap>
          <Input.Search allowClear placeholder="Tìm mã, tên tài sản, khoa" aria-label="Tìm tài sản" style={{ width: 260 }} onSearch={setSearch} />
          {missing > 0 ? (
            <Button type={onlyMissing ? 'primary' : 'default'} onClick={() => setOnlyMissing((v) => !v)}>
              {`Chưa nhập số dư: ${missing}`}
            </Button>
          ) : null}
        </Space>
        {canManage ? (
          <Space wrap>
            <Button icon={<FileExcelOutlined />} loading={download.isPending} onClick={() => download.mutate(() => depreciationApi.balanceFile())}>
              Tải file số dư
            </Button>
            <Button type="primary" icon={<UploadOutlined />} onClick={() => setImporting(true)}>
              Nhập từ Excel
            </Button>
          </Space>
        ) : null}
      </Flex>
      <Table
        rowKey="assetId"
        size="small"
        columns={columns}
        dataSource={rows}
        scroll={{ x: 'max-content' }}
        locale={{ emptyText: 'Không có tài sản phù hợp.' }}
        pagination={{ pageSize: 20, showSizeChanger: false, hideOnSinglePage: true, showTotal: (total) => `${total} tài sản` }}
      />
      {importing ? <BalanceImportModal onClose={() => setImporting(false)} /> : null}
      {editing ? <AssetFinanceModal assetId={editing} onClose={() => setEditing(null)} /> : null}
    </>
  )
}
