import { QueryClient } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { StrictMode } from 'react'
import { createMemoryRouter } from 'react-router'
import { App } from '../app/App'
import { appRoutes } from '../app/routes'

/**
 * Render toàn bộ ứng dụng tại một đường dẫn, dùng router trong bộ nhớ. `strictMode`: bọc trong StrictMode như lúc phát triển
 * (React gắn, gỡ rồi gắn lại hiệu ứng của mỗi trang mới hiện).
 */
export function renderApp(path = '/', { strictMode = false }: { strictMode?: boolean } = {}) {
  const router = createMemoryRouter(appRoutes, { initialEntries: [path] })
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const app = <App router={router} queryClient={queryClient} />
  return { router, queryClient, ...render(strictMode ? <StrictMode>{app}</StrictMode> : app) }
}
