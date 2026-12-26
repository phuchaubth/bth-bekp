import { FolderOutlined } from '@ant-design/icons'
import { Table, type TableColumnsType } from 'antd'
import type { ReactNode } from 'react'
import type { TreeRow } from './permissionTable'

export interface TreeColumn<T> {
  title: string
  render: (item: T) => ReactNode
}

/** Nhiều kết quả hơn thì không tự mở hết: vẽ hàng nghìn dòng một lúc làm điện thoại đứng. */
const AUTO_OPEN_LIMIT = 300

interface Props<T> {
  rows: TreeRow<T>[]
  columns: TreeColumn<T>[]
  /** Chữ đang tìm: có thì mở sẵn các nhánh có kết quả; trống thì mọi thư mục đóng. */
  search: string
  loading?: boolean
}

/** Bảng dạng cây thư mục: bấm vào dòng thư mục để mở, đóng. */
export function TreeTable<T>({ rows, columns, search, loading }: Props<T>) {
  const total = rows.reduce((sum, row) => sum + (row.count ?? 1), 0)
  const open = search.trim() !== '' && total > 0 && total <= AUTO_OPEN_LIMIT
  const tableColumns: TableColumnsType<TreeRow<T>> = columns.map((column, index) => ({
    title: column.title,
    key: String(index),
    onCell: (row) => (row.folder === undefined ? {} : { colSpan: index === 0 ? columns.length : 0 }),
    render: (_, row) =>
      row.folder === undefined ? (
        column.render(row.item!)
      ) : index === 0 ? (
        <strong>
          <FolderOutlined aria-hidden /> {row.folder} ({row.count})
        </strong>
      ) : null,
  }))
  return (
    <Table
      // Việc mở sẵn chỉ tính lúc dựng bảng, nên đổi chữ tìm thì dựng lại.
      key={open ? `tim:${search}` : 'dong'}
      size="small"
      columns={tableColumns}
      dataSource={rows}
      loading={loading}
      pagination={false}
      expandable={{ defaultExpandAllRows: open, expandRowByClick: true }}
      onRow={(row) => (row.children ? { style: { cursor: 'pointer' } } : {})}
      scroll={{ x: 'max-content' }}
    />
  )
}
