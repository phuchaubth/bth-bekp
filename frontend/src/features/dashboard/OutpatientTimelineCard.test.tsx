import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { OutpatientTimeline } from '../../api/reports'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { formatMinutes } from './formatMinutes'

// Dữ liệu giả lập.
const URL = 'GET /api/v1/dashboard/outpatient-timeline'
const hours = Array.from({ length: 24 }, (_, hour) => ({ hour, created: hour === 7 ? 2 : 0, completed: hour === 19 ? 1 : 0 }))

const registration = (overrides: Partial<OutpatientTimeline> = {}): OutpatientTimeline => ({
  kind: 'Registration',
  from: '2026-12-29',
  to: '2026-12-29',
  total: 12,
  steps: [
    { milestone: 'Created', reached: 12, waiting: 0, medianMinutes: 4 },
    { milestone: 'PatientSigned', reached: 11, waiting: 1, medianMinutes: 7 },
    { milestone: 'Completed', reached: 11, waiting: 0, medianMinutes: 11 },
  ],
  medianMinutes: 22,
  maxMinutes: 85,
  limitMinutes: 60,
  overdue: 2,
  hours,
  items: [
    { id: 'f-3', number: 'PDT-2026-000103', receivedAt: null, createdAtUtc: '2026-12-29T03:00:00Z', patientSignedAtUtc: null, completedAtUtc: null, overdue: false },
    {
      id: 'f-2', number: 'PDT-2026-000102', receivedAt: '2026-12-29T08:00:00+07:00', createdAtUtc: '2026-12-29T01:05:40Z',
      patientSignedAtUtc: '2026-12-29T01:12:10Z', completedAtUtc: '2026-12-29T02:20:00Z', overdue: true,
    },
    {
      id: 'f-1', number: 'PDT-2026-000101', receivedAt: '2026-12-29T07:30:00+07:00', createdAtUtc: '2026-12-29T00:20:00Z',
      patientSignedAtUtc: '2026-12-29T00:25:00Z', completedAtUtc: '2026-12-29T00:40:00Z', overdue: false,
    },
  ],
  ...overrides,
})

const account = (...permissions: string[]) => session({ permissions })
const card = () => screen.findByRole('group', { name: 'Thời gian thực hiện phiếu ngoại trú' })

describe('Thống kê phiếu ngoại trú theo mốc thời gian (quyết định 180)', () => {
  it('số phiếu, phiếu đang chờ và số phút của từng mốc; bảng ghi giờ từng mốc', async () => {
    const { calls } = mockApi({ ...baseRoutes(account(Permissions.ConsentsRead)), [URL]: registration() })
    renderApp('/')

    const signed = await screen.findByRole('group', { name: '2. Người bệnh ký' })
    expect(signed).toHaveTextContent('11')
    expect(signed).toHaveTextContent('Thường mất 7 phút từ lúc lập phiếu')
    expect(signed).toHaveTextContent('1 phiếu đang chờ mốc này')
    expect(screen.getByRole('group', { name: '3. Nhân viên ký hoàn tất' })).toHaveTextContent('Không còn phiếu chờ')
    const overall = screen.getByRole('group', { name: 'Từ tiếp nhận đến hoàn tất' })
    expect(overall).toHaveTextContent('22 phút')
    expect(overall).toHaveTextContent('Lâu nhất 1 giờ 25 phút')
    expect(overall).toHaveTextContent('2 phiếu quá hạn ký 1 giờ')

    const table = within(screen.getByRole('region', { name: 'Mốc thời gian từng phiếu' }))
    const row = (number: string) => table.getByRole('link', { name: number }).closest('tr')!
    expect(row('PDT-2026-000103')).toHaveTextContent('Chưa gắn lượt')
    expect(within(row('PDT-2026-000103')).getAllByText('Đang chờ')).toHaveLength(2)
    expect(row('PDT-2026-000102')).toHaveTextContent(/:05\+5 phút\d\d:12\+7 phút\d\d:20\+1 giờ 8 phút1 giờ 20 phút \(quá hạn ký\)/)
    expect(row('PDT-2026-000101')).toHaveTextContent('trước khi tiếp nhận')
    expect(table.getByRole('link', { name: 'PDT-2026-000102' })).toHaveAttribute('href', '/phieu-dong-thuan/f-2')
    expect(table.getByText(/Hiện 3 trong 12 phiếu/)).toBeInTheDocument()

    // Phiếu ngoài giờ hành chính vẫn có trên biểu đồ.
    const chart = within(screen.getByRole('region', { name: 'Theo giờ trong ngày' }))
    expect(chart.getByRole('rowheader', { name: '6 giờ' })).toBeInTheDocument()
    expect(chart.getByRole('rowheader', { name: '19 giờ' })).toBeInTheDocument()
    // Chỉ có quyền xem phiếu đăng ký: không có lựa chọn loại phiếu.
    expect(within(await card()).queryByText('Nhận định – Bác sĩ')).not.toBeInTheDocument()
    expect(calls.find((c) => c.path.endsWith('/outpatient-timeline'))!.search).toBe('?kind=Registration&days=1')
  })

  it('đổi loại phiếu và khoảng ngày; chưa đặt hạn ký thì không nhắc quá hạn', async () => {
    const { calls } = mockApi({
      ...baseRoutes(account(Permissions.AssessmentsRead)),
      [URL]: registration({
        kind: 'Doctor',
        steps: [
          { milestone: 'Created', reached: 12, waiting: 0, medianMinutes: null },
          { milestone: 'Completed', reached: 9, waiting: 3, medianMinutes: 8 },
        ],
        limitMinutes: 0,
        overdue: 0,
      }),
    })
    renderApp('/')
    const user = userEvent.setup()
    const box = within(await card())

    expect(box.queryByText('Phiếu đăng ký khám bệnh')).not.toBeInTheDocument()
    await user.click(box.getByText('Nhận định – Bác sĩ'))
    await user.click(box.getByText('7 ngày'))

    const done = await box.findByRole('group', { name: '2. Bác sĩ ký hoàn tất' })
    expect(done).toHaveTextContent('3 phiếu đang chờ mốc này')
    expect(box.getByRole('group', { name: '1. Lập phiếu' })).toHaveTextContent('Chưa có số phút từ lúc tiếp nhận')
    expect(box.getByRole('group', { name: 'Từ tiếp nhận đến hoàn tất' })).not.toHaveTextContent('quá hạn')
    expect(box.getByRole('link', { name: 'PDT-2026-000102' })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/f-2')
    expect(box.getByText(/^\d\d\/12 \d\d:05$/)).toBeInTheDocument()
    expect(calls.filter((c) => c.path.endsWith('/outpatient-timeline')).map((c) => c.search)).toEqual([
      '?kind=Nurse&days=1',
      '?kind=Doctor&days=1',
      '?kind=Doctor&days=7',
    ])
  })

  it('chưa có phiếu thì ghi rõ; máy chủ lỗi thì chỉ khung này báo lỗi', async () => {
    mockApi({ ...baseRoutes(account(Permissions.AssessmentsRecord)), [URL]: registration({ kind: 'Nurse', total: 0, items: [] }) })
    const { unmount } = renderApp('/')
    expect(await within(await card()).findByText('Hôm nay chưa có phiếu nào được lập.')).toBeInTheDocument()
    unmount()

    mockApi({ ...baseRoutes(account(Permissions.AssessmentsRecord)), [URL]: () => problem(500, 'Máy chủ gặp lỗi (giả lập).') })
    renderApp('/')
    expect(await within(await card()).findByRole('alert', {}, { timeout: 5000 })).toHaveTextContent('Máy chủ gặp lỗi (giả lập).')
  })

  it('không có quyền xem phiếu ngoại trú thì không có khung, không gọi máy chủ', async () => {
    const { calls } = mockApi(baseRoutes(account(Permissions.EquipmentReport)))
    renderApp('/')

    expect(await screen.findByRole('group', { name: 'Tổng quan Trang thiết bị' })).toBeInTheDocument()
    expect(screen.queryByText('Ngoại trú: thời gian thực hiện phiếu')).not.toBeInTheDocument()
    expect(calls.some((c) => c.path.endsWith('/outpatient-timeline'))).toBe(false)
  })

  it('số phút dài thì ghi giờ', () => {
    expect([0, 59, 60, 85, 2880].map(formatMinutes)).toEqual(['0 phút', '59 phút', '1 giờ', '1 giờ 25 phút', '48 giờ'])
  })
})
