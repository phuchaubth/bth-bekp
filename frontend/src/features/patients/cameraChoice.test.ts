import { afterEach, describe, expect, it, vi } from 'vitest'
import { installFakeMediaDevices } from '../../test/fakeCamera'
import {
  facingFromLabel,
  listCameras,
  nextCamera,
  saveCamera,
  savedCamera,
  switchLabel,
  trackFacing,
  type CameraOption,
} from './cameraChoice'

// Tên camera như trình duyệt các máy trả về (giả lập), không phải thiết bị của bệnh viện.
const front: CameraOption = { deviceId: 'cam-truoc', label: 'Front Camera', facing: 'user' }
const back: CameraOption = { deviceId: 'cam-sau', label: 'Back Camera', facing: 'environment' }
const backWide: CameraOption = { deviceId: 'cam-sau-goc-rong', label: 'Back Ultra Wide Camera', facing: 'environment' }
const usb = (n: number): CameraOption => ({ deviceId: `usb-${n}`, label: `USB Camera ${n}`, facing: undefined })

afterEach(() => localStorage.clear())

describe('Đoán mặt camera theo tên (quyết định 123)', () => {
  it.each([
    ['Back Camera', 'environment'],
    ['camera2 0, facing back', 'environment'],
    ['Microsoft Camera Rear', 'environment'],
    ['Camera mặt sau', 'environment'],
    ['Front Camera', 'user'],
    ['camera2 1, facing front', 'user'],
    ['Microsoft Camera Front', 'user'],
    ['FaceTime HD Camera', 'user'],
    ['Camera mặt trước', 'user'],
    ['Integrated Webcam', undefined],
    ['USB2.0 HD UVC WebCam', undefined],
    ['Sausage Cam', undefined],
    ['', undefined],
  ])('"%s" → %s', (label, facing) => {
    expect(facingFromLabel(label)).toBe(facing)
  })

  it('camera đang chạy: dùng mặt trình duyệt cho biết, không có thì đoán theo tên', () => {
    const track = (facingMode: string | undefined, label: string) =>
      ({ label, getSettings: () => (facingMode ? { facingMode } : {}) }) as unknown as MediaStreamTrack

    expect(trackFacing(track('environment', 'Camera 1'))).toBe('environment')
    expect(trackFacing(track(undefined, 'Microsoft Camera Rear'))).toBe('environment')
    expect(trackFacing(track(undefined, 'Integrated Webcam'))).toBeUndefined()
    expect(trackFacing(null)).toBeUndefined()
  })
})

describe('Camera chuyển sang khi bấm đổi camera', () => {
  it('máy chỉ có một camera: không đổi được', () => {
    expect(nextCamera([front], 'cam-truoc', 'user')).toBeNull()
    expect(nextCamera([], undefined, undefined)).toBeNull()
  })

  it('máy tính bảng camera trước, camera sau: chuyển qua lại', () => {
    expect(nextCamera([front, back], 'cam-truoc', 'user')).toBe(back)
    expect(nextCamera([front, back], 'cam-sau', 'environment')).toBe(front)
  })

  it('máy có nhiều ống kính sau: từ camera trước chuyển sang camera sau đầu tiên (camera chính), không phải góc rộng', () => {
    const cameras = [front, back, backWide]

    expect(nextCamera(cameras, 'cam-truoc', 'user')).toBe(back)
    expect(nextCamera(cameras, 'cam-sau-goc-rong', 'environment')).toBe(front)
  })

  it('điện thoại Android liệt kê xen kẽ (sau chính, trước, sau phụ): luôn chuyển sang mặt bên kia, không sang ống kính phụ', () => {
    const android: CameraOption[] = [
      { deviceId: 'a0', label: 'camera2 0, facing back', facing: 'environment' },
      { deviceId: 'a1', label: 'camera2 1, facing front', facing: 'user' },
      { deviceId: 'a2', label: 'camera2 2, facing back', facing: 'environment' },
      { deviceId: 'a3', label: 'camera2 3, facing back', facing: 'environment' },
    ]

    expect(nextCamera(android, 'a1', 'user')).toBe(android[0])
    expect(nextCamera(android, 'a2', 'environment')).toBe(android[1])
  })

  it('không rõ mặt camera (camera USB): lần lượt camera kế tiếp, hết danh sách thì quay lại đầu', () => {
    const cameras = [usb(1), usb(2), usb(3)]

    expect(nextCamera(cameras, 'usb-2', undefined)).toBe(cameras[2])
    expect(nextCamera(cameras, 'usb-3', undefined)).toBe(cameras[0])
    // Trình duyệt không cho biết camera đang chạy: chọn camera khác đầu tiên.
    expect(nextCamera(cameras, undefined, undefined)).toBe(cameras[0])
  })

  it('chữ trên nút theo camera sẽ chuyển sang', () => {
    expect(switchLabel(back)).toBe('Đổi sang camera sau')
    expect(switchLabel(front)).toBe('Đổi sang camera trước')
    expect(switchLabel(usb(1))).toBe('Đổi camera')
  })
})

describe('Danh sách camera của máy', () => {
  it('chỉ lấy camera có mã (đã được cho phép), bỏ trùng; mặt camera từ trình duyệt hoặc đoán theo tên', async () => {
    const remove = installFakeMediaDevices([
      { kind: 'audioinput', deviceId: 'micro', label: 'Microphone' },
      { deviceId: 'cam-truoc', label: 'camera2 1, facing front', facingMode: 'user' },
      { deviceId: 'cam-sau', label: 'Microsoft Camera Rear' },
      { deviceId: 'cam-sau', label: 'Microsoft Camera Rear' },
      { deviceId: '', label: '' },
    ])
    try {
      expect(await listCameras()).toEqual([
        { deviceId: 'cam-truoc', label: 'camera2 1, facing front', facing: 'user' },
        { deviceId: 'cam-sau', label: 'Microsoft Camera Rear', facing: 'environment' },
      ])
    } finally {
      remove()
    }
  })

  it('trình duyệt chưa cho biết camera, hoặc lỗi: danh sách rỗng', async () => {
    const remove = installFakeMediaDevices(['videoinput'])
    try {
      expect(await listCameras()).toEqual([])
      vi.mocked(navigator.mediaDevices.enumerateDevices).mockRejectedValueOnce(new Error('Lỗi giả lập'))
      expect(await listCameras()).toEqual([])
    } finally {
      remove()
    }
  })
})

describe('Nhớ camera đã chọn trên máy', () => {
  it('nhớ riêng cho màn hình nhân viên và kiosk; quên thì về camera mặc định', () => {
    saveCamera('staff', 'cam-sau')

    expect(savedCamera('staff')).toBe('cam-sau')
    expect(savedCamera('kiosk')).toBeNull()

    saveCamera('staff', null)
    expect(savedCamera('staff')).toBeNull()
  })

  it('trình duyệt không cho lưu (chế độ riêng tư): không lỗi, dùng camera mặc định', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Hết chỗ (giả lập)', 'QuotaExceededError')
    })
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Bị chặn (giả lập)', 'SecurityError')
    })

    expect(() => saveCamera('kiosk', 'cam-sau')).not.toThrow()
    expect(savedCamera('kiosk')).toBeNull()
  })
})
