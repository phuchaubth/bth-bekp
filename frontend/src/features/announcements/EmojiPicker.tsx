import { Button, Flex, Typography } from 'antd'
import { EMOJI_GROUPS } from './announcementStyles'

/** Bảng chọn biểu tượng cảm xúc. */
export function EmojiPicker({ onPick }: { onPick: (emoji: string) => void }) {
  return (
    // Giữ nguyên chỗ con trỏ trong khung soạn khi bấm chọn.
    <div style={{ width: 300, maxWidth: '80vw', maxHeight: 320, overflowY: 'auto' }} onMouseDown={(e) => e.preventDefault()}>
      {EMOJI_GROUPS.map((group) => (
        <div key={group.label}>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {group.label}
          </Typography.Text>
          <Flex wrap>
            {group.items.map((emoji) => (
              <Button key={emoji} type="text" aria-label={`Biểu tượng ${emoji}`} onClick={() => onPick(emoji)} style={{ fontSize: 20, width: 40, padding: 0 }}>
                {emoji}
              </Button>
            ))}
          </Flex>
        </div>
      ))}
    </div>
  )
}
