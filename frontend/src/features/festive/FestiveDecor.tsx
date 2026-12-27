import type { CSSProperties, ReactNode } from 'react'
import { useFestive } from './festivePreview'
import { festiveBackground, type FestiveTheme } from './festiveThemes'
import './festive.css'

function Art({ children, size, className = 'festive-art', style }: { children: ReactNode; size: number; className?: string; style?: CSSProperties }) {
  return (
    <svg viewBox="0 0 48 48" width={size} height={size} className={className} style={style} aria-hidden="true" focusable="false">
      {children}
    </svg>
  )
}

/** Dải chào mừng ở đầu trang Tổng quan. */
export function FestiveBanner() {
  const festive = useFestive()
  if (!festive) return null
  const { theme, greeting } = festive
  return (
    <div className="festive-banner" style={{ background: festiveBackground(theme) }}>
      <Art size={52}>{theme.main}</Art>
      <strong>{greeting}</strong>
      {theme.small.slice(0, 2).map((art, i) => (
        <Art key={i} size={36}>
          {art}
        </Art>
      ))}
    </div>
  )
}

/** Hàng hình nhỏ ở cuối menu bên trái, trên tên tài khoản. */
export function FestiveLine({ collapsed }: { collapsed: boolean }) {
  const festive = useFestive()
  if (!festive) return null
  const arts = [festive.theme.main, ...festive.theme.small]
  return (
    <div className="festive-line" data-testid="festive-line" style={{ margin: collapsed ? '6px 0' : '6px 12px' }}>
      {Array.from({ length: collapsed ? 1 : 7 }, (_, i) => (
        <Art key={i} size={22}>
          {arts[i % arts.length]}
        </Art>
      ))}
    </div>
  )
}

/** Hình nhỏ rơi nhẹ sau khung đăng nhập. */
export function FestiveFall({ theme }: { theme: FestiveTheme }) {
  const arts = [...theme.small, theme.main]
  return (
    <div className="festive-fall" aria-hidden="true">
      {Array.from({ length: 16 }, (_, i) => (
        <Art
          key={i}
          size={22 + (i % 4) * 7}
          className=""
          style={
            {
              left: `${(i * 37 + 4) % 100}%`,
              animationDuration: `${12 + (i % 5) * 3}s`,
              animationDelay: `-${(i * 5) % 24}s`,
              '--festive-rest': `${(i * 23 + 6) % 92}%`,
            } as CSSProperties
          }
        >
          {arts[i % arts.length]}
        </Art>
      ))}
    </div>
  )
}
