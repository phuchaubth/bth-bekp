import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { adminSession, baseRoutes } from '../../../test/fixtures'
import { mockApi, problem } from '../../../test/mockApi'
import { renderApp } from '../../../test/renderApp'
import { matchingRows, viewOf } from './permissionTable'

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

describe('Kiểm soát tài khoản HIS (quyết định 149)', () => {
  it('lọc tài khoản, bấm một tài khoản thì thấy từng bảng quyền và tìm được trong đó', async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/his-accounts': accounts,
      'POST /api/v1/his-accounts/permissions': tables,
    })
    renderApp('/quan-tri/tai-khoan-his')
    const user = userEvent.setup()

    expect(await screen.findByRole('button', { name: 'tk.hai' })).toBeInTheDocument()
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
