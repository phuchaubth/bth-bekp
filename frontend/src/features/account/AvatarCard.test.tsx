import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it } from 'vitest'
import { AVATAR_GROUPS } from '../../components/avatars'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

it('mã hình đúng dạng máy chủ nhận, không trùng', () => {
  const codes = AVATAR_GROUPS.flatMap((g) => g.items.map((a) => a.code))
  expect(new Set(codes).size).toBe(70)
  for (const code of codes) expect(code).toMatch(/^[a-z]{2,5}-[0-9]{2}$/)
})

it('chọn hình vẽ sẵn, hình hiện ở thẻ và menu; bỏ thì về chữ viết tắt; không có chỗ tải hay chụp ảnh', async () => {
  let avatars: Record<string, string> = {}
  const { calls } = mockApi({
    ...baseRoutes(session()),
    'GET /api/v1/avatars': () => avatars,
    'PUT /api/v1/avatars/mine': (request: { body: unknown }) => {
      const { avatar } = request.body as { avatar: string | null }
      avatars = avatar ? { 'u-bacsi': avatar } : {}
      return noContent()
    },
  })
  const { container } = renderApp('/tai-khoan')
  const user = userEvent.setup()
  await user.click(await screen.findByRole('button', { name: /Chọn hình/ }))
  const dialog = await screen.findByRole('dialog', { name: 'Chọn hình đại diện' })
  expect(document.querySelector('input[type=file]')).toBeNull()
  await user.click(within(within(dialog).getByRole('region', { name: 'Nhân viên y tế' })).getByRole('button', { name: 'Điều dưỡng nữ' }))
  expect(await screen.findByRole('button', { name: /Đổi hình/ })).toBeInTheDocument()
  expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({ avatar: 'yte-04' })
  await waitFor(() => expect(container.querySelectorAll('[data-avatar="yte-04"]').length).toBeGreaterThanOrEqual(2))

  await user.click(screen.getByRole('button', { name: 'Dùng chữ viết tắt' }))
  await waitFor(() => expect(container.querySelector('[data-avatar]')).toBeNull())
  expect(calls.filter((c) => c.method === 'PUT').at(-1)!.body).toEqual({ avatar: null })
}, 15_000)
