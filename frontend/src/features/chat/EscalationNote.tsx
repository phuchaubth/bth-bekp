import { Typography } from 'antd'
import type { ChatEscalation } from '../../api/chat'

/** Dưới tin ưu tiên của mình: tin đã tự chuyển cho ai, ai đã đọc (quyết định 152). Hết bước mà chưa ai đọc thì nhắc gọi điện. */
export function EscalationNote({ escalation }: { escalation: ChatEscalation | undefined }) {
  if (!escalation) return null
  const { people, step } = escalation
  return (
    <Typography.Text style={{ fontSize: 12, maxWidth: '82%' }} role="status">
      {people.length > 0 && <>Chưa đọc nên đã tự chuyển cho: {people.map((p) => `${p.fullName}${p.step === 2 ? ' (Trưởng khoa)' : ''}${p.read ? ', đã xem' : ''}`).join('; ')}. </>}
      {step === 2 && !people.some((p) => p.read) && (
        <Typography.Text type="danger" strong style={{ fontSize: 12 }}>
          {people.length === 0 ? 'Chưa đọc, không có người trực khác hay Trưởng khoa để chuyển.' : 'Không còn ai để chuyển.'} Hãy gọi điện thoại.
        </Typography.Text>
      )}
    </Typography.Text>
  )
}
