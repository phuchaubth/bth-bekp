import { ReloadOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Drawer, Empty, Flex, Input, Segmented, Spin, Table, Tabs, Tag, Typography, type TableColumnsType } from 'antd'
import { useMemo, useState } from 'react'
import { useHisAccountPermissions, useHisAccounts, type HisAccount, type HisPermissionTable } from '../../../api/hisAccounts'
import { PageHeader } from '../../../components/PageHeader'
import { errorMessage } from '../../../utils/formErrors'
import { normalizeForSearch } from '../../../utils/text'
import { matchingRows, viewOf } from './permissionTable'

type StatusFilter = 'all' | 'active' | 'locked'

const pagination = { defaultPageSize: 50, showSizeChanger: true, showTotal: (total: number) => `${total} dòng` }

function StatusTag({ active }: { active: boolean | null }) {
  if (active === null) return <>—</>
  return active ? <Tag color="green">Đang dùng</Tag> : <Tag>Đã khóa</Tag>
}

/** Kiểm soát tài khoản HIS (quyết định 149): danh sách tài khoản và quyền của từng tài khoản. Chỉ xem, không sửa gì trên HIS. */
export function HisAccountsPage() {
  const accounts = useHisAccounts()
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState<StatusFilter>('all')
  const [opened, setOpened] = useState<HisAccount | null>(null)

  const items = useMemo(() => {
    const wanted = normalizeForSearch(search)
    return (accounts.data ?? []).filter(
      (a) =>
        (status === 'all' || a.isActive === (status === 'active')) &&
        (!wanted || [a.accountName, a.fullName, a.employeeCode, a.department].some((v) => v && normalizeForSearch(v).includes(wanted))),
    )
  }, [accounts.data, search, status])
  const knowsStatus = accounts.data?.some((a) => a.isActive !== null) ?? false

  const columns: TableColumnsType<HisAccount> = [
    {
      title: 'Tài khoản',
      dataIndex: 'accountName',
      render: (name: string, a) => (
        <Button type="link" style={{ padding: 0, height: 'auto', whiteSpace: 'normal', textAlign: 'start' }} onClick={() => setOpened(a)}>
          {name}
        </Button>
      ),
    },
    { title: 'Họ tên', dataIndex: 'fullName', render: (v: string | null) => v ?? '—' },
    { title: 'Mã nhân viên', dataIndex: 'employeeCode', render: (v: string | null) => v ?? '—' },
    { title: 'Khoa/phòng', dataIndex: 'department', render: (v: string | null) => v ?? '—' },
    ...(knowsStatus ? [{ title: 'Trạng thái', dataIndex: 'isActive', render: (v: boolean | null) => <StatusTag active={v} /> }] : []),
  ]

  return (
    <>
      <PageHeader
        title="Tài khoản HIS"
        extra={
          <Button icon={<ReloadOutlined />} loading={accounts.isFetching} onClick={() => void accounts.refetch()}>
            Tải lại từ HIS
          </Button>
        }
      />
      {accounts.isError ? (
        <Alert type="error" showIcon title="Không tải được danh sách tài khoản HIS." description={errorMessage(accounts.error)} />
      ) : (
        <Card>
          <Flex vertical gap={16}>
            <Typography.Text type="secondary">
              Bấm tên tài khoản để xem quyền trên HIS. Trang này chỉ xem; muốn đổi quyền thì làm trên HIS. Mỗi lần xem quyền được ghi nhật ký.
            </Typography.Text>
            <Flex gap={12} wrap>
              <Input.Search
                allowClear
                placeholder="Tìm tài khoản, họ tên, mã nhân viên, khoa"
                aria-label="Tìm tài khoản HIS"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                style={{ maxWidth: 400 }}
              />
              {knowsStatus && (
                <Segmented<StatusFilter>
                  value={status}
                  onChange={setStatus}
                  options={[
                    { value: 'all', label: 'Tất cả' },
                    { value: 'active', label: 'Đang dùng' },
                    { value: 'locked', label: 'Đã khóa' },
                  ]}
                />
              )}
            </Flex>
            <Table
              rowKey="accountName"
              size="small"
              columns={columns}
              dataSource={items}
              loading={accounts.isPending}
              pagination={{ ...pagination, showTotal: (total) => `${total} tài khoản` }}
              scroll={{ x: 'max-content' }}
            />
          </Flex>
        </Card>
      )}
      <Drawer open={opened !== null} onClose={() => setOpened(null)} size={Math.min(1200, window.innerWidth)} title={opened && `Quyền của ${opened.accountName}`} destroyOnHidden>
        {opened && <Permissions account={opened} />}
      </Drawer>
    </>
  )
}

function Permissions({ account }: { account: HisAccount }) {
  const permissions = useHisAccountPermissions(account.accountName)
  const [search, setSearch] = useState('')

  if (permissions.isPending) {
    return (
      <Flex vertical align="center" gap={12} style={{ padding: 48 }}>
        <Spin />
        <Typography.Text type="secondary">Đang đọc quyền từ HIS, có thể mất nửa phút.</Typography.Text>
      </Flex>
    )
  }

  if (permissions.isError) {
    return (
      <Flex vertical gap={12} align="start">
        <Alert type="error" showIcon title="Không đọc được quyền của tài khoản." description={errorMessage(permissions.error)} style={{ width: '100%' }} />
        <Button onClick={() => void permissions.refetch()}>Thử lại</Button>
      </Flex>
    )
  }

  const tables = permissions.data
  if (tables.every((t) => t.rows.length === 0)) {
    return <Empty description="HIS không trả về quyền nào của tài khoản này." />
  }

  return (
    <Flex vertical gap={12}>
      <Typography.Text>{[account.fullName, account.employeeCode, account.department].filter(Boolean).join(' · ')}</Typography.Text>
      <Input.Search
        allowClear
        placeholder="Tìm trong tất cả các bảng quyền"
        aria-label="Tìm quyền"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        style={{ maxWidth: 400 }}
      />
      <Tabs
        items={tables.map((table, index) => {
          const view = viewOf(table, index)
          const rows = matchingRows(table, search)
          return {
            key: String(index),
            label: `${view.title} (${rows.length}${table.truncated ? '+' : ''})`,
            children: <PermissionTable table={table} columns={view.columns} rows={rows} />,
          }
        })}
      />
    </Flex>
  )
}

function PermissionTable({ table, columns, rows }: { table: HisPermissionTable; columns: number[]; rows: (string | null)[][] }) {
  return (
    <Flex vertical gap={12}>
      {table.truncated && <Alert type="warning" showIcon title={`Bảng này quá dài, chỉ lấy ${table.rows.length} dòng đầu.`} />}
      <Table
        size="small"
        rowKey="key"
        columns={columns.map((i) => ({
          title: table.columns[i],
          key: String(i),
          // Khoảng trắng đầu dòng là cấp cha, con của danh mục trên HIS.
          render: (_: unknown, row: { cells: (string | null)[] }) => <span style={{ whiteSpace: 'pre-wrap' }}>{row.cells[i] ?? '—'}</span>,
        }))}
        dataSource={rows.map((cells, key) => ({ key, cells }))}
        pagination={pagination}
        scroll={{ x: 'max-content' }}
      />
    </Flex>
  )
}
