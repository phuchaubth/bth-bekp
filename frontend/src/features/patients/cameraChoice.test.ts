import { afterEach, describe, expect, it, vi } from 'vitest'
import { installFakeMediaDevices } from '../../test/fakeCamera'
import {
  cameraChoices,
  facingFromLabel,
  listCameras,
  nextCamera,
  saveCamera,
  savedCamera,
  switchFailureMessage,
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

  it('Chrome trên Android (camera trước đứng đầu, camera sau theo số giảm dần): sang camera sau chính, không sang ống kính phụ', () => {
    // Thứ tự Chrome trên Android liệt kê: camera trước theo số tăng dần, rồi camera sau theo số giảm dần (camera 0 đứng cuối).
    const android: CameraOption[] = [
      { deviceId: 'a1', label: 'camera2 1, facing front', facing: 'user' },
      { deviceId: 'a3', label: 'camera2 3, facing front', facing: 'user' },
      { deviceId: 'a2', label: 'camera2 2, facing back', facing: 'environment' },
      { deviceId: 'a0', label: 'camera2 0, facing back', facing: 'environment' },
    ]
    const [a1, , , a0] = android

    expect(nextCamera(android, 'a1', 'user')).toBe(a0)
    expect(nextCamera(android, 'a3', 'user')).toBe(a0)
    expect(nextCamera(android, 'a0', 'environment')).toBe(a1)
    // Trình duyệt tự mở ống kính phụ (camera sau đầu danh sách): bấm sang camera trước, bấm lần nữa về camera sau chính.
    expect(nextCamera(android, 'a2', 'environment')).toBe(a1)
  })

  it('ống kính phụ đứng trước trong danh sách: vẫn sang camera chính; camera hồng ngoại của Windows không được chọn', () => {
    expect(nextCamera([backWide, back, front], 'cam-truoc', 'user')).toBe(back)

    const windows: CameraOption[] = [
      { deviceId: 'w-ir', label: 'Microsoft IR Camera Front', facing: 'user' },
      { deviceId: 'w-truoc', label: 'Microsoft Camera Front', facing: 'user' },
      { deviceId: 'w-sau', label: 'Microsoft Camera Rear', facing: 'environment' },
    ]
    expect(nextCamera(windows, 'w-sau', 'environment')).toBe(windows[1])
    // Chỉ còn ống kính phụ ở mặt bên kia thì vẫn chuyển sang.
    expect(nextCamera([backWide, front], 'cam-truoc', 'user')).toBe(backWide)
  })

  it('máy chỉ có camera trước và camera hồng ngoại (Windows Hello): không có nút; đang chạy camera hồng ngoại thì sang camera thường', () => {
    const frontCam: CameraOption = { deviceId: 'w-truoc', label: 'Microsoft Camera Front', facing: 'user' }
    const ir: CameraOption = { deviceId: 'w-ir', label: 'Microsoft IR Camera Front', facing: 'user' }

    expect(nextCamera([frontCam, ir], 'w-truoc', 'user')).toBeNull()
    expect(nextCamera([ir, frontCam], 'w-truoc', 'user')).toBeNull()
    expect(nextCamera([ir, frontCam], 'w-ir', 'user')).toBe(frontCam)
    expect(switchLabel(frontCam, 'user')).toBe('Đổi camera')
    // Webcam không rõ mặt kèm camera hồng ngoại: cũng không có nút.
    expect(nextCamera([usb(1), { deviceId: 'ir', label: 'Integrated IR Webcam', facing: undefined }], 'usb-1', undefined)).toBeNull()
  })

  it('webcam có chữ "Wide", "Ultra" trong tên (HP Wide Vision, 4K Ultra HD) là camera thường, không phải ống kính phụ', () => {
    // Tên kiểu Windows báo cho webcam của nhiều máy tính HP và webcam 4K (giả lập).
    const hp: CameraOption = { deviceId: 'hp', label: 'HP Wide Vision HD Camera', facing: undefined }
    const hpIr: CameraOption = { deviceId: 'hp-ir', label: 'HP IR Camera', facing: undefined }
    const uhd: CameraOption = { deviceId: 'uhd', label: '4K Ultra HD Webcam', facing: undefined }

    expect(cameraChoices([hp, usb(1)])).toEqual([hp, usb(1)])
    expect(nextCamera([hp, usb(1)], 'usb-1', undefined)).toBe(hp)
    expect(nextCamera([usb(1), uhd], 'usb-1', undefined)).toBe(uhd)
    // Máy HP có camera hồng ngoại (Windows Hello): trình duyệt mở camera hồng ngoại thì sang webcam; webcam không sang camera
    // hồng ngoại.
    expect(nextCamera([hpIr, hp], 'hp-ir', undefined)).toBe(hp)
    expect(nextCamera([hpIr, hp], 'hp', undefined)).toBeNull()
    // Cả hai được báo là camera trước, camera hồng ngoại đứng đầu danh sách: camera trước chính vẫn là webcam.
    const hpFront: CameraOption = { ...hp, facing: 'user' }
    const hpIrFront: CameraOption = { ...hpIr, facing: 'user' }
    expect(cameraChoices([hpIrFront, hpFront])).toEqual([hpFront])
    expect(nextCamera([hpIrFront, hpFront], 'hp-ir', 'user')).toBe(hpFront)
    // Ống kính góc siêu rộng vẫn là ống kính phụ, viết liền hay có gạch nối.
    expect(cameraChoices([{ deviceId: 'uw', label: 'Back UltraWide Camera', facing: 'environment' }, back])).toEqual([back])
    expect(cameraChoices([{ deviceId: 'uw2', label: 'Rear Ultra-Wide Camera', facing: 'environment' }, back])).toEqual([back])
  })

  it('camera USB cùng máy có camera trước, camera sau: nút đi qua đủ ba camera, không mất camera USB', () => {
    const cameras = [usb(1), front, back]

    expect(nextCamera(cameras, 'usb-1', undefined)).toBe(front)
    expect(nextCamera(cameras, 'cam-truoc', 'user')).toBe(back)
    expect(nextCamera(cameras, 'cam-sau', 'environment')).toBe(cameras[0])
    expect(switchLabel(cameras[0], 'environment')).toBe('Đổi camera')
  })

  it('đang chạy ống kính phụ, máy không có camera trước: sang camera sau chính, nút ghi "Đổi camera"', () => {
    const target = nextCamera([backWide, back], 'cam-sau-goc-rong', 'environment')

    expect(target).toBe(back)
    expect(switchLabel(back, 'environment')).toBe('Đổi camera')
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

  it('báo camera vừa chọn không mở được', () => {
    const named = (name: string) => Object.assign(new Error(name), { name })

    expect(switchFailureMessage({ camera: back, error: named('NotReadableError') })).toBe(
      'Không mở được camera sau (camera đang được ứng dụng khác sử dụng). Máy dùng lại camera vừa dùng.',
    )
    expect(switchFailureMessage({ camera: front, error: named('OverconstrainedError') })).toBe(
      'Không mở được camera trước (camera không còn trên máy). Máy dùng lại camera vừa dùng.',
    )
    expect(switchFailureMessage({ camera: usb(2), error: named('AbortError') })).toBe(
      'Không mở được camera vừa chọn (AbortError). Máy dùng lại camera vừa dùng.',
    )
    expect(switchFailureMessage({ camera: usb(2), error: false })).toBe('Không mở được camera vừa chọn. Máy dùng lại camera vừa dùng.')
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

  it('mặt camera trình duyệt cho biết (Chrome) dùng cả khi tên không nói rõ; trình duyệt không cho biết thì đoán theo tên', async () => {
    const remove = installFakeMediaDevices([
      { deviceId: 'tb-1', label: 'Integrated Camera', facingMode: 'user' },
      { deviceId: 'tb-2', label: 'Integrated Camera 2', facingMode: 'environment' },
      { deviceId: 'ff-1', label: 'Back Camera', noCapabilities: true },
      { deviceId: 'ff-2', label: 'HD Webcam', noCapabilities: true },
    ])
    try {
      expect(await listCameras()).toEqual([
        { deviceId: 'tb-1', label: 'Integrated Camera', facing: 'user' },
        { deviceId: 'tb-2', label: 'Integrated Camera 2', facing: 'environment' },
        { deviceId: 'ff-1', label: 'Back Camera', facing: 'environment' },
        { deviceId: 'ff-2', label: 'HD Webcam', facing: undefined },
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
