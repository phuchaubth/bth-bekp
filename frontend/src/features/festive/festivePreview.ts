import { useSyncExternalStore } from 'react'
import { useFestiveNow } from '../../api/branding'
import { FESTIVE_THEMES, greetingOf, type FestiveTheme } from './festiveThemes'

/** Dịp quản trị đang xem thử: chỉ trên thẻ trình duyệt này, tải lại trang là hết. */
let preview: string | null = null
const listeners = new Set<() => void>()

export function setFestivePreview(code: string | null) {
  preview = code
  listeners.forEach((notify) => notify())
}

const subscribe = (notify: () => void) => {
  listeners.add(notify)
  return () => {
    listeners.delete(notify)
  }
}

export const useFestivePreview = () => useSyncExternalStore(subscribe, () => preview)

export interface ActiveFestive {
  code: string
  theme: FestiveTheme
  greeting: string
}

/** Giao diện dịp lễ đang dùng: đang xem thử thì theo xem thử, không thì theo máy chủ; mã lạ (máy chủ bản mới hơn) là giao diện thường. */
export function useFestive(): ActiveFestive | null {
  const now = useFestiveNow().data
  const previewing = useFestivePreview()
  const code = previewing ?? now?.code
  if (!code || !Object.hasOwn(FESTIVE_THEMES, code)) return null
  const theme = FESTIVE_THEMES[code]
  return { code, theme, greeting: greetingOf(theme, previewing ? null : (now?.years ?? null)) }
}
