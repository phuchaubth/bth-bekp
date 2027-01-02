import { ReloadOutlined } from '@ant-design/icons'
import { Button, Flex, Switch, Typography } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { useNow } from './criticalUtils'

/**
 * Dòng tự cập nhật ở đầu các trang kết quả nguy cấp (quyết định 139): công tắc bật/tắt (máy nhớ lựa chọn), giờ cập nhật gần nhất,
 * nút Làm mới. Tắt ở đây không tắt dải cảnh báo và chuông: khoa vẫn được báo khi có kết quả nguy cấp mới.
 */
export function AutoRefreshBar({
  on,
  onChange,
  seconds,
  updatedAt,
  onRefresh,
}: {
  on: boolean
  onChange: (on: boolean) => void
  seconds: number
  updatedAt: number
  onRefresh: () => Promise<unknown>
}) {
  const now = useNow()
  const [refreshing, setRefreshing] = useState(false)
  const stale = on && updatedAt > 0 && now - updatedAt > Math.max(3 * seconds, 45) * 1000

  const refresh = async () => {
    setRefreshing(true)
    try {
      await onRefresh()
    } finally {
      setRefreshing(false)
    }
  }

  return (
    <Flex align="center" gap={12} wrap role="group" aria-label="Tự cập nhật" style={{ marginBottom: 12 }}>
      <Flex align="center" gap={8}>
        <Switch checked={on} onChange={(next) => {
            onChange(next)
            // Bật lại thì tải ngay, không chờ hết chu kỳ đầu.
            if (next) void refresh()
          }}
          aria-label="Tự cập nhật" />
        <span>{on ? `Tự cập nhật mỗi ${seconds} giây` : 'Đã tắt tự cập nhật'}</span>
      </Flex>
      {updatedAt > 0 && (
        <Typography.Text type={stale ? 'danger' : 'secondary'}>
          {stale ? 'Chưa cập nhật được, kiểm tra mạng · ' : ''}Cập nhật lúc {dayjs(updatedAt).format('HH:mm:ss')}
        </Typography.Text>
      )}
      <Button size="small" icon={<ReloadOutlined />} loading={refreshing} onClick={() => void refresh()}>
        Làm mới
      </Button>
    </Flex>
  )
}
