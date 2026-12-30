import { Alert } from 'antd'
import type { EmrTarget } from '../../api/emr'

/** Cho biết PDF sẽ đi tới đâu: HIS giả lập (không gửi gì), HIS thử nghiệm. HIS thật thì không cần nhắc. */
export function EmrTargetBanner({ target }: { target: EmrTarget }) {
  if (target === 'Production') {
    return null
  }
  return (
    <Alert
      type="info"
      showIcon
      title={
        target === 'Simulated'
          ? 'Đang dùng HIS giả lập để thử thao tác: không gửi gì lên HIS thật.'
          : 'Đang nối HIS thử nghiệm: PDF không lên HIS đang dùng thật.'
      }
      style={{ marginBottom: 16 }}
    />
  )
}
