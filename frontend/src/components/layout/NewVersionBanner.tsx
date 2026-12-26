import { ReloadOutlined } from '@ant-design/icons'
import { useQuery } from '@tanstack/react-query'
import { Alert, Button } from 'antd'
import { webVersion } from '../../features/admin/maintenance/appVersion'

/** Bao lâu hỏi lại một lần; mở lại trang, mở lại ứng dụng trên điện thoại cũng hỏi. */
const CHECK_MS = 5 * 60_000

/** Số gói giao diện đang nằm trên máy chủ (file version.json do quy trình đóng gói ghi cạnh index.html); không đọc được thì `null`. */
async function deployedPackage(signal: AbortSignal): Promise<number | null> {
  try {
    const response = await fetch('/version.json', { cache: 'no-store', signal })
    const body: unknown = response.ok ? await response.json() : null
    const value = body && typeof body === 'object' && 'package' in body ? body.package : null
    return typeof value === 'number' && Number.isInteger(value) && value > 0 ? value : null
  } catch {
    // Mất mạng, hoặc máy chủ không có file: chưa biết thì không báo.
    return null
  }
}

/**
 * Dải "Đã có bản mới" (quyết định 154): trang hoặc ứng dụng mở sẵn từ trước khi cài gói vẫn chạy giao diện cũ tới khi tải lại. Không tự
 * tải lại vì người dùng có thể đang nhập dở. Bản phát triển không có số gói thì không hỏi.
 */
export function NewVersionBanner() {
  const running = webVersion().package
  const { data } = useQuery({
    queryKey: ['version', 'web-deployed'],
    queryFn: ({ signal }) => deployedPackage(signal),
    enabled: running !== null,
    staleTime: 60_000,
    refetchInterval: CHECK_MS,
    refetchOnWindowFocus: true,
  })
  if (running === null || !data || data === running) return null
  return (
    <Alert
      banner
      type="info"
      showIcon
      role="status"
      title="Phần mềm đã có bản mới. Lưu việc đang làm, rồi bấm Tải lại."
      action={
        <Button size="small" type="primary" icon={<ReloadOutlined />} onClick={() => window.location.reload()}>
          Tải lại
        </Button>
      }
    />
  )
}
