import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { HisAccountLink } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const account = (overrides: Partial<HisAccountLink> = {}): HisAccountLink => ({
  target: 'Test',
  enabled: true,
  linked: false,
  employeeId: null,
  employeeName: null,
  linkedAtUtc: null,
  waitingForms: 3,
  ...overrides,
})

const ACCOUNT = '/api/v1/emr/account-link'

const open = (permissions: string[], saved: HisAccountLink, emrFiling = true) => {
  const { calls } = mockApi({
    ...baseRoutes(session({ permissions })),
    'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling },
    [`GET ${ACCOUNT}`]: saved,
  })
  const asked = () => calls.some((c) => c.path === ACCOUNT)
  return { ...renderApp('/'), asked }
}

const reminder = () => screen.queryByText(/đang chờ liên kết tài khoản HIS/)

describe('Tổng quan nhắc người ký liên kết tài khoản HIS (quyết định 206)', () => {
  it.each([
    ['ký phiếu đăng ký khám, cam kết nhập viện', Permissions.ConsentsSign],
    ['ký phiếu nhận định của điều dưỡng', Permissions.AssessmentsRecord],
    ['ký phiếu nhận định của bác sĩ', Permissions.AssessmentsRecordDoctor],
  ])('người %s: báo số phiếu đang chờ, bấm vào thì sang trang liên kết', async (_, permission) => {
    const { router } = open([permission], account())
    const user = userEvent.setup()

    expect(await screen.findByText('Bạn có 3 phiếu đã ký đang chờ liên kết tài khoản HIS.')).toBeInTheDocument()
    await user.click(screen.getByRole('link', { name: 'Liên kết ngay' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/tai-khoan'))
    expect(await screen.findByRole('button', { name: 'Liên kết tài khoản HIS' })).toBeInTheDocument()
  })

  it.each([
    ['không có phiếu nào chờ', account({ waitingForms: 0 })],
    ['đã liên kết rồi', account({ linked: true, employeeId: 'GL-01', employeeName: 'Nhân viên HIS (giả lập)' })],
  ])('%s thì không nhắc', async (_, saved) => {
    const { asked, queryClient } = open([Permissions.ConsentsSign], saved)

    await waitFor(() => expect(asked()).toBe(true))
    await waitFor(() => expect(queryClient.isFetching()).toBe(0))
    expect(reminder()).not.toBeInTheDocument()
  })

  it.each([
    ['tài khoản không ký phiếu', [Permissions.ConsentsRead], true],
    ['máy chủ chưa nối HIS', [Permissions.ConsentsSign], false],
  ])('%s thì không nhắc và không hỏi tài khoản HIS', async (_, permissions, emrFiling) => {
    const { asked, queryClient } = open(permissions, account(), emrFiling)

    expect(await screen.findByRole('heading', { name: 'Tổng quan' })).toBeInTheDocument()
    await waitFor(() => expect(queryClient.getQueryData(['features'])).toBeDefined())
    await waitFor(() => expect(queryClient.isFetching()).toBe(0))
    expect(asked()).toBe(false)
    expect(reminder()).not.toBeInTheDocument()
  })
})
