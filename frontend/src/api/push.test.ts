import { describe, expect, it } from 'vitest'
import { base64UrlToBytes, deviceName, isIos } from './push'

const UA = {
  iphone: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1',
  ipadDesktop: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15',
  android: 'Mozilla/5.0 (Linux; Android 14; SM-A546E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36',
  samsung: 'Mozilla/5.0 (Linux; Android 14; SM-A546E) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0.0.0 Mobile Safari/537.36',
  edge: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0',
  firefox: 'Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0',
}

describe('thông báo đẩy: nhận diện máy, khóa (quyết định 98)', () => {
  it('tên máy gợi ý theo hệ điều hành và trình duyệt', () => {
    expect(deviceName(UA.iphone, 5)).toBe('iPhone · Safari')
    expect(deviceName(UA.ipadDesktop, 5)).toBe('iPad · Safari')
    expect(deviceName(UA.ipadDesktop, 0)).toBe('Mac · Safari')
    expect(deviceName(UA.android, 5)).toBe('Android · Chrome')
    expect(deviceName(UA.samsung, 5)).toBe('Android · Samsung Internet')
    expect(deviceName(UA.edge, 0)).toBe('Windows · Edge')
    expect(deviceName(UA.firefox, 0)).toBe('Linux · Firefox')
  })

  it('iPhone, iPad (kể cả iPad báo là Mac) cần cài lên màn hình chính', () => {
    expect(isIos(UA.iphone, 5)).toBe(true)
    expect(isIos(UA.ipadDesktop, 5)).toBe(true)
    expect(isIos(UA.ipadDesktop, 0)).toBe(false)
    expect(isIos(UA.android, 5)).toBe(false)
  })

  it('đọc khóa VAPID Base64url không đệm', () => {
    expect([...base64UrlToBytes('-_8')]).toEqual([0xfb, 0xff])
    expect(base64UrlToBytes('B' + 'A'.repeat(86))).toHaveLength(65)
  })
})
