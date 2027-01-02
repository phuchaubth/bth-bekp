import type { KeyboardEvent } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { isEnterKey, isPhoneOrTablet, saveKeyboard, savedKeyboard, usesDeviceKeyboard } from './kioskKeyboard'

// Chuỗi nhận dạng trình duyệt mẫu (máy giả lập).
const ANDROID_PHONE = 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Mobile Safari/537.36'
const ANDROID_TABLET = 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36'
const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1'
/** iPadOS 13 trở lên báo là máy Mac. */
const MAC = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Safari/605.1.15'
const WINDOWS = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36'
/** Máy tính bảng Android mở "trang web cho máy tính" (Chrome, Samsung Internet trên máy 10 inch trở lên). */
const DESKTOP_SITE = 'Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36'

const media =
  (...on: string[]) =>
  (query: string) =>
    on.includes(query)

describe('nhận ra điện thoại, máy tính bảng (quyết định 128)', () => {
  it.each([
    ['điện thoại Android', ANDROID_PHONE, 5, true],
    ['máy tính bảng Android', ANDROID_TABLET, 10, true],
    ['iPhone', IPHONE, 5, true],
    ['iPad (iPadOS báo là máy Mac, có cảm ứng)', MAC, 5, true],
    ['máy Mac thật (không cảm ứng)', MAC, 0, false],
    ['kiosk màn hình lớn Windows cảm ứng', WINDOWS, 10, false],
  ] as const)('%s', (_, userAgent, touchPoints, expected) => {
    expect(isPhoneOrTablet(userAgent, touchPoints, media())).toBe(expected)
  })

  it('máy tính bảng Android mở trang cho máy tính: tính là máy tính bảng khi không gắn chuột', () => {
    // Máy tính Linux màn hình cảm ứng không gắn chuột báo y như vậy nên cũng tính là máy tính bảng (không phân biệt được);
    // tài liệu triển khai mục 9b dặn chọn Bàn phím trên màn hình cho máy đó.
    expect(isPhoneOrTablet(DESKTOP_SITE, 10, media('(pointer: coarse)'))).toBe(true)
    // Gắn chuột, hoặc máy tính Linux thật (không cảm ứng): giữ bàn phím trên màn hình của phần mềm.
    expect(isPhoneOrTablet(DESKTOP_SITE, 10, media('(pointer: coarse)', '(any-pointer: fine)'))).toBe(false)
    expect(isPhoneOrTablet(DESKTOP_SITE, 10, media())).toBe(false)
    expect(isPhoneOrTablet(DESKTOP_SITE, 0, media('(pointer: coarse)'))).toBe(false)
  })

  it('nhân viên chọn thì theo lựa chọn; để tự động thì theo loại máy', () => {
    expect(usesDeviceKeyboard('auto', true)).toBe(true)
    expect(usesDeviceKeyboard('auto', false)).toBe(false)
    expect(usesDeviceKeyboard('device', false)).toBe(true)
    expect(usesDeviceKeyboard('app', true)).toBe(false)
  })
})

describe('lựa chọn bàn phím nhớ trên máy', () => {
  afterEach(() => {
    localStorage.clear()
    vi.restoreAllMocks()
  })

  it('mặc định tự động; nhớ lựa chọn; chọn lại tự động thì xóa lựa chọn đã nhớ', () => {
    expect(savedKeyboard()).toBe('auto')
    saveKeyboard('device')
    expect(localStorage.getItem('consent.kioskKeyboard')).toBe('device')
    expect(savedKeyboard()).toBe('device')
    saveKeyboard('app')
    expect(savedKeyboard()).toBe('app')
    saveKeyboard('auto')
    expect(localStorage.getItem('consent.kioskKeyboard')).toBeNull()
    expect(savedKeyboard()).toBe('auto')
  })

  it('giá trị lạ hoặc trình duyệt không cho đọc, ghi (chế độ riêng tư): tự động, không báo lỗi', () => {
    localStorage.setItem('consent.kioskKeyboard', 'banphim')
    expect(savedKeyboard()).toBe('auto')
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('SecurityError')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('QuotaExceededError')
    })
    expect(savedKeyboard()).toBe('auto')
    expect(() => saveKeyboard('device')).not.toThrow()
  })
})

describe('phím Enter của bàn phím máy', () => {
  const press = (key: string, keyCode: number, isComposing: boolean) =>
    ({ key, keyCode, nativeEvent: { isComposing } }) as unknown as KeyboardEvent<HTMLInputElement>

  it('Enter chuyển ô; Enter chốt chữ đang gõ dấu tiếng Việt thì không', () => {
    expect(isEnterKey(press('Enter', 13, false))).toBe(true)
    expect(isEnterKey(press('Enter', 13, true))).toBe(false)
    // Safari báo Enter của bộ gõ là phím 229.
    expect(isEnterKey(press('Enter', 229, false))).toBe(false)
    expect(isEnterKey(press('a', 65, false))).toBe(false)
  })
})
