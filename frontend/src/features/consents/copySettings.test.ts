import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { assignKey, isTypingKey, isUsableKey, keyName, readCopySettings, useCopySettings } from './copySettings'

const press = (code: string, key: string, held: Partial<Record<'ctrlKey' | 'altKey' | 'shiftKey' | 'metaKey', boolean>> = {}) =>
  keyName({ code, key, ctrlKey: false, altKey: false, shiftKey: false, metaKey: false, ...held })

afterEach(() => window.localStorage.clear())

describe('Phím tắt của khung chép (quyết định 197)', () => {
  it('đặt tên theo vị trí phím: bộ gõ tiếng Việt, Shift, Caps Lock không làm đổi phím', () => {
    expect(press('F2', 'F2')).toBe('F2')
    expect(press('Digit1', '&', { altKey: true })).toBe('Alt+1')
    expect(press('KeyA', 'ă')).toBe('A')
    expect(press('KeyA', 'A', { shiftKey: true })).toBe('Shift+A')
    expect(press('Numpad5', '5')).toBe('Num 5')
    expect(press('ShiftLeft', 'Shift', { shiftKey: true })).toBeNull()
  })

  it('chỉ nhận phím mà trình duyệt, Windows và khung chép không giữ', () => {
    expect(['F1', 'F2', 'F10', 'A', '5', 'Alt+1', 'Alt+Shift+K', 'Num 5', 'Num +', 'Insert', '`'].filter((name) => !isUsableKey(name))).toEqual([])
    expect(
      ['F5', 'F11', 'F12', 'Enter', 'ArrowDown', 'Escape', 'Tab', 'Space', 'Backspace', 'Ctrl+C', 'Ctrl+1', 'Windows+V'].filter(isUsableKey),
    ).toEqual([])
    expect(['Alt+F4', 'Alt+Home', 'Alt+D', 'Alt+E', 'Alt+F', 'Alt+Num 5'].filter(isUsableKey)).toEqual([])
  })

  it('đang gõ trong ô nhập thì chữ, số, phím sửa chữ không phải phím tắt; F2, Alt+1 vẫn là phím tắt', () => {
    expect(['A', '5', 'Shift+A', 'Num 5', 'Delete', 'Home'].filter((name) => !isTypingKey(name))).toEqual([])
    expect(['F2', 'Shift+F2', 'Alt+1'].filter(isTypingKey)).toEqual([])
  })

  it('một phím chỉ dùng cho một việc: đặt lại thì chuyển sang việc mới; bỏ được', () => {
    const keys = assignKey({ 'field:fullName': 'F2', next: 'F9' }, 'field:citizenId', 'F2')
    expect(keys).toEqual({ next: 'F9', 'field:citizenId': 'F2' })
    expect(assignKey(keys, 'next', null)).toEqual({ 'field:citizenId': 'F2' })
  })

  it('nhớ riêng từng tài khoản trên máy; nội dung hỏng hoặc phím không còn hợp lệ thì bỏ qua', () => {
    const { result } = renderHook(() => useCopySettings('u-1'))
    act(() => result.current[1]({ keys: { next: 'F9' }, layout: 'row' }))
    expect(result.current[0]).toEqual({ keys: { next: 'F9' }, layout: 'row' })
    expect(readCopySettings('u-1')).toEqual({ keys: { next: 'F9' }, layout: 'row' })
    expect(readCopySettings('u-2')).toEqual({ keys: {}, layout: 'lines' })

    window.localStorage.setItem('consent.copyPanel.u-3', JSON.stringify({ keys: { next: 'F5', all: 'F9', 'field:gender': 'F9' }, layout: 'x' }))
    expect(readCopySettings('u-3')).toEqual({ keys: { 'field:gender': 'F9' }, layout: 'lines' })
    window.localStorage.setItem('consent.copyPanel.u-4', '{hỏng')
    expect(readCopySettings('u-4')).toEqual({ keys: {}, layout: 'lines' })
  })

  it('đặt phím ở thẻ trình duyệt khác thì thẻ đang mở theo luôn; của tài khoản khác thì không', () => {
    const { result } = renderHook(() => useCopySettings('u-1'))
    const other = (userId: string) => {
      const key = `consent.copyPanel.${userId}`
      window.localStorage.setItem(key, JSON.stringify({ keys: { next: 'F9' }, layout: 'row' }))
      act(() => void window.dispatchEvent(new StorageEvent('storage', { key })))
    }
    other('u-2')
    expect(result.current[0]).toEqual({ keys: {}, layout: 'lines' })
    other('u-1')
    expect(result.current[0]).toEqual({ keys: { next: 'F9' }, layout: 'row' })
  })

  it('trình duyệt không cho lưu thì vẫn dùng được trong lần mở này', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('đầy', 'QuotaExceededError')
    })
    const { result } = renderHook(() => useCopySettings('u-1'))
    act(() => result.current[1]({ keys: { next: 'F9' }, layout: 'lines' }))
    expect(result.current[0].keys).toEqual({ next: 'F9' })
  })
})
