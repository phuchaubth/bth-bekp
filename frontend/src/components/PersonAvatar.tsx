import { Avatar } from 'antd'
import { useAvatars } from '../api/avatars'
import { AvatarArt } from './AvatarArt'
import { findAvatar } from './avatars'
import { nameInitials } from './layout/accountLabels'

/** Chữ trắng trên các màu này đều đạt tương phản 4,5:1. */
const COLORS = ['#0d7c74', '#1d4ed8', '#7c3aed', '#b4235a', '#a14a0b', '#3f6212', '#0369a1', '#6b4f3a']

/** Mỗi người một màu cố định theo mã tài khoản. */
function colorOf(userId: string): string {
  let sum = 0
  for (const c of userId) sum = (sum * 31 + c.charCodeAt(0)) >>> 0
  return COLORS[sum % COLORS.length]
}

/** Hình đại diện (quyết định 157); chưa chọn thì chữ viết tắt của tên. Tên luôn ghi ngay bên cạnh nên trình đọc màn hình bỏ qua. */
export function PersonAvatar({ userId, name, size = 32, background }: { userId: string | undefined; name: string | undefined; size?: number; background?: string }) {
  const art = findAvatar(useAvatars().data?.[userId ?? ''])
  if (art) {
    return (
      <span style={{ flex: 'none', width: size, height: size, borderRadius: '50%', overflow: 'hidden', display: 'inline-block' }}>
        <AvatarArt avatar={art} />
      </span>
    )
  }
  return (
    <Avatar
      aria-hidden
      size={size}
      style={{ flex: 'none', background: background ?? colorOf(userId ?? ''), color: '#ffffff', fontSize: Math.round(size * 0.375), fontWeight: 600 }}
    >
      {nameInitials(name)}
    </Avatar>
  )
}
