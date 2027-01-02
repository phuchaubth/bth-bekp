import { INK, type Avatar } from './avatars'

const dots = (
  <g fill={INK}>
    <circle cx="26.5" cy="31" r="1.9" />
    <circle cx="37.5" cy="31" r="1.9" />
  </g>
)

/** Hình vẽ đại diện; chỉ để trang trí, tên người luôn ghi bên cạnh. */
export function AvatarArt({ avatar: art }: { avatar: Avatar }) {
  const skin = art.skin ?? '#fbd3b0'
  return (
    <svg viewBox="0 0 64 64" width="100%" height="100%" aria-hidden focusable="false" data-avatar={art.code} style={{ display: 'block' }}>
      <rect width="64" height="64" fill={art.background} />
      {art.animal ?? (
        <>
          {art.back}
          <path d="M10 66q0-17 15-18h14q15 1 15 18z" fill={art.shirt} />
          <path d="M27 41h10v7q-5 5-10 0z" fill={skin} />
          <circle cx="18" cy="32" r="3.2" fill={skin} />
          <circle cx="46" cy="32" r="3.2" fill={skin} />
          <rect x="18.5" y="15" width="27" height="32" rx="13.5" fill={skin} />
          <g fill="#ff8f8f" fillOpacity=".55">
            <circle cx="22.5" cy="36.5" r="2.5" />
            <circle cx="41.5" cy="36.5" r="2.5" />
          </g>
          {art.eyes === undefined ? dots : art.eyes}
          {art.mouth}
          {art.front}
        </>
      )}
    </svg>
  )
}
