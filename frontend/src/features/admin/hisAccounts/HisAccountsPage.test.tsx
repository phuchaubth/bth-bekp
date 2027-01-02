import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { adminSession, baseRoutes } from '../../../test/fixtures'
import { mockApi, problem } from '../../../test/mockApi'
import { renderApp } from '../../../test/renderApp'
import { matchingRows, permissionTree, viewOf } from './permissionTable'

const accounts = [
  { accountName: 'tk.mot', fullName: 'Người Dùng Một (giả lập)', employeeCode: 'NV01', department: 'Khoa A (giả lập)', isActive: true },
  { accountName: 'tk.hai', fullName: 'Người Dùng Hai (giả lập)', employeeCode: null, department: null, isActive: false },
]

const tables = [
  { columns: ['Nhom', 'MaNV'], rows: [['Tài khoản', 'NV01']], truncated: false },
  {
    columns: ['Nhom', 'TenQuyen', 'Nguon'],
    rows: [
      ['Màn hình', 'Duyệt hóa đơn (giả lập)', 'Nhóm A'],
      ['Màn hình', '  Thu tiền (giả lập)', null],
    ],
    truncated: true,
  },
]

const moduleTable = {
  columns: ['Nhom', 'NhomChucNang', 'Ma', 'TenQuyen'],
  rows: [
    ['Màn hình', null, 'X9', 'Xác nhận'],
    ['Màn hình', 'Viện phí (giả lập)', 'X1', 'Thu tiền'],
    ['Màn hình', 'Viện phí (giả lập)', 'X1', '      └─ Lưu'],
    ['Màn hình', 'Viện phí (giả lập)', 'X1', '      └─ In'],
  ],
  truncated: false,
}

describe('Kiểm soát tài khoản HIS (quyết định 149)', () => {
  it('lọc tài khoản, bấm một tài khoản thì thấy từng bảng quyền và tìm được trong đó', async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/his-accounts': accounts,
      'POST /api/v1/his-accounts/permissions': tables,
    })
    renderApp('/quan-tri/tai-khoan-his')
    const user = userEvent.setup()

    // Mỗi khoa/phòng là một thư mục, đóng sẵn; tài khoản chưa ghi khoa nằm ở thư mục cuối.
    const noDepartment = await screen.findByText(/\(Chưa ghi khoa\/phòng\) \(1\)/)
    expect(screen.getByText(/Khoa A \(giả lập\) \(1\)/).compareDocumentPosition(noDepartment)).toBe(Node.DOCUMENT_POSITION_FOLLOWING)
    expect(screen.queryByRole('button', { name: 'tk.hai' })).not.toBeInTheDocument()
    await user.click(noDepartment)
    expect(screen.getByRole('button', { name: 'tk.hai' })).toBeInTheDocument()
    // Tìm thì tự mở khoa có kết quả.
    await user.type(screen.getByRole('searchbox', { name: 'Tìm tài khoản HIS' }), 'nguoi dung mot')
    expect(screen.queryByRole('button', { name: 'tk.hai' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'tk.mot' }))

    const drawer = await screen.findByRole('dialog')
    expect(await within(drawer).findByRole('tab', { name: 'Tài khoản (1)' })).toBeInTheDocument()
    expect(calls.find((c) => c.path === '/api/v1/his-accounts/permissions')!.body).toEqual({ accountName: 'tk.mot' })

    await user.click(within(drawer).getByRole('tab', { name: 'Màn hình (2+)' }))
    expect(within(drawer).getByText(/chỉ lấy 2 dòng đầu/)).toBeInTheDocument()
    await user.type(within(drawer).getByRole('searchbox', { name: 'Tìm quyền' }), 'thu tien')
    expect(within(drawer).getByRole('tab', { name: 'Màn hình (1+)' })).toBeInTheDocument()
    expect(within(drawer).queryByText('Duyệt hóa đơn (giả lập)')).not.toBeInTheDocument()
  })

  it('bảng quyền gom theo phân hệ, nút nằm dưới màn hình của nó; tìm nút thì vẫn thấy màn hình cha', async () => {
    mockApi({ ...baseRoutes(adminSession()), 'GET /api/v1/his-accounts': accounts, 'POST /api/v1/his-accounts/permissions': [moduleTable] })
    renderApp('/quan-tri/tai-khoan-his')
    const user = userEvent.setup()
    await user.click(await screen.findByText(/Khoa A/))
    await user.click(screen.getByRole('button', { name: 'tk.mot' }))

    const drawer = await screen.findByRole('dialog')
    await user.click(await within(drawer).findByText(/Viện phí \(giả lập\) \(3\)/))
    expect(within(drawer).getByText('Thu tiền')).toBeInTheDocument()
    expect(within(drawer).queryByText('Lưu')).not.toBeInTheDocument()
    await user.click(within(drawer).getByText('Thu tiền'))
    expect(within(drawer).getByText('Lưu')).toBeInTheDocument()

    await user.type(within(drawer).getByRole('searchbox', { name: 'Tìm quyền' }), 'luu')
    expect(within(drawer).getByText(/Viện phí \(giả lập\) \(1\)/)).toBeInTheDocument()
    expect(within(drawer).getByText('Thu tiền')).toBeInTheDocument()
    expect(within(drawer).getByText('Lưu')).toBeInTheDocument()
    expect(within(drawer).queryByText('In')).not.toBeInTheDocument()
  })

  it('cây quyền: dòng không ghi phân hệ ở cuối, cột đầu không lặp lại thì để dạng danh sách', () => {
    const tree = permissionTree(moduleTable, viewOf(moduleTable, 0).columns, moduleTable.rows)!
    expect(tree.rows.map((r) => [r.folder, r.count])).toEqual([['Viện phí (giả lập)', 3], ['(Không ghi phân hệ)', 1]])
    expect(tree.columns).toEqual([3, 2])
    expect(permissionTree(tables[0], [1], tables[0].rows)).toBeNull()
    const codes = { columns: ['Ma', 'Ten'], rows: [['1', 'a'], ['2', 'b'], ['3', 'c']], truncated: false }
    expect(permissionTree(codes, [0, 1], codes.rows)).toBeNull()
  })

  it('HIS chưa cấu hình thì nói rõ', async () => {
    mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/his-accounts': () => problem(422, 'API thông tin người bệnh chưa cấu hình phần tài khoản HIS.'),
    })
    renderApp('/quan-tri/tai-khoan-his')

    expect(await screen.findByText(/chưa cấu hình phần tài khoản HIS/)).toBeInTheDocument()
  })

  it('tên bảng lấy ở cột đầu khi mọi dòng giống nhau; bảng trống hoặc lẫn lộn thì đánh số', () => {
    expect(viewOf(tables[1], 1)).toEqual({ title: 'Màn hình', columns: [1, 2] })
    expect(viewOf({ columns: ['Nhom', 'B'], rows: [], truncated: false }, 2)).toEqual({ title: 'Bảng 3', columns: [0, 1] })
    expect(viewOf({ columns: ['A', 'B'], rows: [['x', '1'], ['y', '2']], truncated: false }, 0)).toEqual({ title: 'Bảng 1', columns: [0, 1] })
    expect(matchingRows(tables[1], 'NHÓM a')).toHaveLength(1)
  })
})
