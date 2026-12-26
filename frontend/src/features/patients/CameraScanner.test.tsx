import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fakeCameras, fakeTrack, installFakeMediaDevices, type FakeDevice } from '../../test/fakeCamera'
import { saveCamera, savedCamera } from './cameraChoice'
import { resetNativeQrDetector } from './nativeQrDetector'
import { QrScanInput } from './QrScanInput'

vi.mock('@zxing/browser', () => import('../../test/fakeCamera').then((m) => m.fakeZxing))
const decodeQrPhoto = vi.fn<(file: Blob) => Promise<string | null>>()
/** Ảnh hỏng: hàm đọc ảnh báo lỗi (không qua vi.fn, vì Vitest tính lời hứa bị từ chối của vi.fn là lỗi của test). */
let photoBroken = false
vi.mock('./qrPhotoDecoder', () => ({
  decodeQrPhoto: async (file: Blob) => {
    if (photoBroken) {
      throw new Error('Ảnh hỏng (giả lập)')
    }
    return decodeQrPhoto(file)
  },
}))

// Dữ liệu giả lập, không phải người thật.
const QR = '079090000999||Trần Văn Giả Lập|15081990|Nam|Số 5 Đường Thử Nghiệm, Phường Mẫu|10102022'

let removeCamera: () => void

beforeEach(() => {
  removeCamera = installFakeMediaDevices()
})

afterEach(() => removeCamera())

async function openCamera(onScan = vi.fn()) {
  const user = userEvent.setup()
  const view = render(<QrScanInput onScan={onScan} />)
  await user.click(screen.getByRole('button', { name: /Quét bằng camera/ }))
  const dialog = await screen.findByRole('dialog')
  await waitFor(() => expect(fakeCameras).toHaveLength(1))
  return { user, view, dialog, camera: fakeCameras[0], onScan }
}

const closeButton = (dialog: HTMLElement) => within(dialog).getByRole('button', { name: /close|đóng/i })

describe('Quét CCCD bằng camera (màn hình nhân viên)', () => {
  // Ant Design 6 vẽ nội dung hộp thoại sau lần vẽ đầu: trước đây camera không bao giờ bật, khung hình đen, không báo lỗi.
  it('camera bật khi hộp thoại hiện ra; đọc được mã thì điền mã, đóng hộp thoại và tắt camera', async () => {
    const { dialog, camera, onScan } = await openCamera()

    expect(dialog).toContainElement(camera.video)
    expect(camera.constraints).toEqual({ video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } } })
    // Khung vuông hướng dẫn đưa mã vào vùng giữa (vùng bộ đọc phóng to).
    expect(within(dialog).getByTestId('camera-target')).toHaveStyle({ width: '46%' })
    expect(within(dialog).getByRole('status')).toHaveTextContent('Đang mở camera… Nếu trình duyệt hỏi quyền dùng camera, hãy chọn Cho phép.')

    await act(async () => camera.start())
    expect(within(dialog).getByRole('status')).toHaveTextContent(
      'Đưa mã QR ở mặt trước thẻ CCCD vào khung vuông, cách camera khoảng một gang tay, giữ yên 1–2 giây. Hình bị mờ thì đưa thẻ ra xa hơn một chút.',
    )
    // Webcam máy tính hướng về người dùng: hình lật như soi gương để đưa thẻ đúng hướng.
    expect(camera.video).toHaveStyle({ transform: 'scaleX(-1)' })

    act(() => {
      camera.read(QR)
      camera.read(QR)
    })
    expect(onScan).toHaveBeenCalledTimes(1)
    expect(onScan).toHaveBeenCalledWith(QR)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(camera.stop).toHaveBeenCalled())
  })

  it('camera sau của máy tính bảng, điện thoại: hình không lật', async () => {
    const { camera } = await openCamera()

    await act(async () => camera.start('environment'))

    expect(camera.video.style.transform).toBe('')
  })

  it('trang vẽ lại khi hộp thoại đang mở: camera không bị tắt rồi bật lại, mã đọc được chuyển cho hàm mới nhất', async () => {
    const { view, camera, onScan } = await openCamera()
    const latest = vi.fn()

    view.rerender(<QrScanInput onScan={latest} />)
    await act(async () => camera.start())
    act(() => camera.read(QR))

    expect(fakeCameras).toHaveLength(1)
    expect(camera.stop).toHaveBeenCalledTimes(1)
    expect(latest).toHaveBeenCalledWith(QR)
    expect(onScan).not.toHaveBeenCalled()
  })

  it('đóng hộp thoại khi camera đang chạy thì tắt camera', async () => {
    const { user, dialog, camera } = await openCamera()
    await act(async () => camera.start())

    await user.click(closeButton(dialog))

    await waitFor(() => expect(camera.stop).toHaveBeenCalled())
  })

  it('đóng hộp thoại khi trình duyệt còn đang hỏi quyền: camera tắt ngay khi được mở', async () => {
    const { user, dialog, camera } = await openCamera()

    await user.click(closeButton(dialog))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await act(async () => camera.start())

    expect(camera.stop).toHaveBeenCalled()
  })

  it.each([
    ['NotAllowedError', 'Bạn chưa cho phép trang này dùng camera'],
    ['NotFoundError', 'Không tìm thấy camera trên thiết bị này'],
    ['NotReadableError', 'Camera đang được ứng dụng khác sử dụng'],
    ['AbortError', 'Không mở được camera (AbortError). Hãy dùng máy quét 2D hoặc nhập tay.'],
  ])('không mở được camera (%s): báo lý do', async (name, message) => {
    const { dialog, camera } = await openCamera()

    await act(async () => camera.fail(name))

    expect(await within(dialog).findByText((text) => text.includes(message))).toBeInTheDocument()
    expect(within(dialog).queryByRole('status')).not.toBeInTheDocument()
  })

  // Quyết định 106: camera sau của máy tính bảng có đèn, phóng to.
  it('camera có đèn và phóng to: hiện nút Bật đèn và mức phóng to, bấm thì áp cho camera', async () => {
    const { user, dialog, camera } = await openCamera()
    const track = fakeTrack('environment', { torch: true, zoom: { min: 1, max: 2.5 }, focusMode: ['manual', 'continuous'] })

    await act(async () => camera.start('environment', track))

    // Camera lấy nét được liên tục thì bật ngay khi mở.
    expect(track.applyConstraints).toHaveBeenCalledWith({ advanced: [{ focusMode: 'continuous' }] })
    await user.click(within(dialog).getByRole('button', { name: /Bật đèn/ }))
    expect(track.applyConstraints).toHaveBeenCalledWith({ advanced: [{ torch: true }] })
    expect(await within(dialog).findByRole('button', { name: /Tắt đèn/ })).toHaveAttribute('aria-pressed', 'true')

    // Mức 3× vượt quá khả năng camera (2,5×) nên không có.
    expect(within(dialog).queryByText('3×')).not.toBeInTheDocument()
    await user.click(within(dialog).getByText('2×'))
    expect(track.applyConstraints).toHaveBeenCalledWith({ advanced: [{ zoom: 2 }] })
  })

  it('camera không có đèn, không phóng được (webcam): không hiện nút', async () => {
    const { dialog, camera } = await openCamera()

    await act(async () => camera.start(undefined, fakeTrack(undefined, {})))

    expect(within(dialog).queryByRole('button', { name: /Bật đèn/ })).not.toBeInTheDocument()
    expect(within(dialog).queryByText('Phóng to')).not.toBeInTheDocument()
  })
})

// Quyết định 123: máy tính bảng mở nhầm camera trước thì đổi sang camera sau; máy nhớ lựa chọn.
describe('Đổi camera khi quét (màn hình nhân viên)', () => {
  // Tên camera như trình duyệt trả (giả lập).
  const TABLET: FakeDevice[] = [
    { deviceId: 'cam-truoc', label: 'Front Camera', facingMode: 'user' },
    { deviceId: 'cam-sau', label: 'Back Camera', facingMode: 'environment' },
  ]
  const useDevices = (devices: FakeDevice[]) => {
    removeCamera()
    removeCamera = installFakeMediaDevices(devices)
  }
  const switchButton = (dialog: HTMLElement) => within(dialog).queryByRole('button', { name: /Đổi sang camera|Đổi camera/ })

  afterEach(() => localStorage.clear())

  it('máy tính bảng mở camera trước: bấm Đổi sang camera sau thì tắt camera trước, mở camera sau; lần sau mở thẳng camera sau', async () => {
    useDevices(TABLET)
    const { user, dialog, camera } = await openCamera()
    // Màn hình xin camera sau nhưng trình duyệt của máy mở camera trước.
    expect(camera.constraints).toMatchObject({ video: { facingMode: 'environment' } })
    await act(async () => camera.start('user'))
    expect(camera.video).toHaveStyle({ transform: 'scaleX(-1)' })

    await user.click(await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ }))

    expect(camera.stop).toHaveBeenCalled()
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    const rear = fakeCameras[1]
    expect(rear.constraints).toEqual({ video: { deviceId: { exact: 'cam-sau' }, width: { ideal: 1920 }, height: { ideal: 1080 } } })
    expect(rear.video).toBe(camera.video)
    expect(within(dialog).getByRole('status')).toHaveTextContent('Đang mở camera…')
    expect(switchButton(dialog)).not.toBeInTheDocument()
    // Chưa nhớ khi camera sau chưa bật được.
    expect(savedCamera('staff')).toBeNull()

    await act(async () => rear.start())
    expect(rear.video.style.transform).toBe('')
    expect(await within(dialog).findByRole('button', { name: /Đổi sang camera trước/ })).toBeInTheDocument()
    expect(savedCamera('staff')).toBe('cam-sau')
    expect(savedCamera('kiosk')).toBeNull()

    await user.click(closeButton(dialog))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(rear.stop).toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: /Quét bằng camera/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(3))
    expect(fakeCameras[2].constraints).toEqual({
      video: { deviceId: { exact: 'cam-sau' }, width: { ideal: 1920 }, height: { ideal: 1080 } },
    })
  })

  it('đổi camera rồi vẫn đọc mã như thường; đèn, phóng to theo camera mới, không giữ của camera cũ', async () => {
    useDevices(TABLET)
    const { user, dialog, camera, onScan } = await openCamera()
    const abilities = { torch: true, zoom: { min: 1, max: 4 } }
    await act(async () => camera.start('user', fakeTrack('user', abilities, { deviceId: 'cam-truoc', label: 'Front Camera' })))
    await user.click(within(dialog).getByRole('button', { name: /Bật đèn/ }))
    expect(await within(dialog).findByRole('button', { name: /Tắt đèn/ })).toHaveAttribute('aria-pressed', 'true')
    await user.click(within(dialog).getByText('2×'))
    await waitFor(() => expect(within(dialog).getByRole('radio', { name: '2×' })).toBeChecked())

    await user.click(await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    const rear = fakeTrack('environment', abilities, { deviceId: 'cam-sau', label: 'Back Camera' })
    await act(async () => fakeCameras[1].start('environment', rear))

    expect(within(dialog).getByRole('button', { name: /Bật đèn/ })).toHaveAttribute('aria-pressed', 'false')
    expect(within(dialog).getByRole('radio', { name: '1×' })).toBeChecked()
    expect(rear.applyConstraints).not.toHaveBeenCalled()
    act(() => fakeCameras[1].read(QR))
    expect(onScan).toHaveBeenCalledWith(QR)
  })

  it('máy tính bảng Windows (trình duyệt chỉ biết tên camera): vẫn nhận ra camera sau, hình camera sau không lật', async () => {
    useDevices([
      { deviceId: 'cam-a', label: 'Microsoft Camera Front' },
      { deviceId: 'cam-b', label: 'Microsoft Camera Rear' },
    ])
    const { user, dialog, camera } = await openCamera()
    await act(async () => camera.start())
    expect(camera.video).toHaveStyle({ transform: 'scaleX(-1)' })

    await user.click(await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    await act(async () => fakeCameras[1].start())

    expect(fakeCameras[1].video.style.transform).toBe('')
    expect(await within(dialog).findByRole('button', { name: /Đổi sang camera trước/ })).toBeInTheDocument()
  })

  it('camera vừa chọn không mở được (đang bị ứng dụng khác dùng): mở lại camera đang dùng, báo, không nhớ, không đề nghị lại', async () => {
    useDevices(TABLET)
    const { user, dialog, camera } = await openCamera()
    await act(async () => camera.start('user'))

    await user.click(await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    await act(async () => fakeCameras[1].fail('NotReadableError'))

    // Mở lại đúng như trước khi bấm (camera mặc định), không báo lỗi chặn cả hộp thoại.
    await waitFor(() => expect(fakeCameras).toHaveLength(3))
    expect(fakeCameras[2].constraints).toEqual({ video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } } })
    expect(within(dialog).getByRole('alert')).toHaveTextContent(
      'Không mở được camera sau (camera đang được ứng dụng khác sử dụng). Máy dùng lại camera vừa dùng.',
    )
    await act(async () => fakeCameras[2].start('user'))
    expect(within(dialog).getByRole('status')).toHaveTextContent('Đưa mã QR ở mặt trước thẻ CCCD vào khung vuông')
    await waitFor(() => expect(navigator.mediaDevices.enumerateDevices).toHaveBeenCalledTimes(2))
    await act(async () => undefined)
    expect(switchButton(dialog)).not.toBeInTheDocument()
    expect(savedCamera('staff')).toBeNull()

    // Mở lại hộp thoại: vẫn camera mặc định; camera sau được đề nghị lại (có thể đã hết bận).
    await user.click(closeButton(dialog))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: /Quét bằng camera/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(4))
    expect(fakeCameras[3].constraints).toMatchObject({ video: { facingMode: 'environment' } })
    await act(async () => fakeCameras[3].start('user'))
    const reopened = screen.getByRole('dialog')
    expect(await within(reopened).findByRole('button', { name: /Đổi sang camera sau/ })).toBeInTheDocument()
    expect(within(reopened).queryByRole('alert')).not.toBeInTheDocument()
  })

  it('camera đã chọn từ trước vẫn dùng được, camera vừa chọn không mở được: quay lại đúng camera đã chọn, vẫn nhớ camera đó', async () => {
    useDevices(TABLET)
    saveCamera('staff', 'cam-truoc')
    const { user, dialog, camera } = await openCamera()
    expect(camera.constraints).toMatchObject({ video: { deviceId: { exact: 'cam-truoc' } } })
    await act(async () => camera.start())

    await user.click(await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    await act(async () => fakeCameras[1].fail('AbortError'))

    await waitFor(() => expect(fakeCameras).toHaveLength(3))
    expect(fakeCameras[2].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-truoc' } } })
    expect(within(dialog).getByRole('alert')).toHaveTextContent('Không mở được camera sau (AbortError).')
    await act(async () => fakeCameras[2].start())
    expect(savedCamera('staff')).toBe('cam-truoc')
  })

  it('ba camera không rõ mặt, camera kế tiếp không mở được: nút chuyển sang camera còn lại', async () => {
    useDevices([
      { deviceId: 'cam-1', label: 'Integrated Webcam' },
      { deviceId: 'cam-2', label: 'USB Document Camera' },
      { deviceId: 'cam-3', label: 'USB2.0 HD UVC WebCam' },
    ])
    const { user, dialog, camera } = await openCamera()
    await act(async () => camera.start())

    await user.click(await within(dialog).findByRole('button', { name: /Đổi camera/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    expect(fakeCameras[1].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-2' } } })
    await act(async () => fakeCameras[1].fail('NotReadableError'))
    await waitFor(() => expect(fakeCameras).toHaveLength(3))
    await act(async () => fakeCameras[2].start())
    expect(within(dialog).getByRole('alert')).toHaveTextContent('Không mở được camera vừa chọn')
    // Còn camera khác để đổi: con trỏ về lại nút đổi camera.
    expect(await within(dialog).findByRole('button', { name: /Đổi camera/ })).toHaveFocus()

    await user.click(await within(dialog).findByRole('button', { name: /Đổi camera/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(4))
    expect(fakeCameras[3].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-3' } } })
    // Bấm đổi camera lần nữa thì bỏ thông báo cũ.
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument()
    await act(async () => fakeCameras[3].start())
    expect(savedCamera('staff')).toBe('cam-3')
  })

  it('tên camera không nói mặt nào, Chrome cho biết qua getCapabilities: nút vẫn ghi Đổi sang camera sau', async () => {
    useDevices([
      { deviceId: 'cam-1', label: 'Integrated Camera', facingMode: 'user' },
      { deviceId: 'cam-2', label: 'Integrated Camera 2', facingMode: 'environment' },
    ])
    const { dialog, camera } = await openCamera()
    await act(async () => camera.start('user'))

    expect(await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ })).toBeInTheDocument()
  })

  it('dùng bàn phím: đổi camera xong, con trỏ trở lại nút đổi camera', async () => {
    useDevices(TABLET)
    const { user, dialog, camera } = await openCamera()
    await act(async () => camera.start('user'))
    const button = await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ })
    act(() => button.focus())

    await user.keyboard('{Enter}')
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    await act(async () => fakeCameras[1].start())

    const back = await within(dialog).findByRole('button', { name: /Đổi sang camera trước/ })
    expect(back).toHaveFocus()
  })

  it('dùng bàn phím, máy hai camera, camera vừa chọn không mở được: con trỏ ở dòng báo lỗi, vẫn trong hộp thoại', async () => {
    useDevices(TABLET)
    const { user, dialog, camera } = await openCamera()
    await act(async () => camera.start('user'))
    const button = await within(dialog).findByRole('button', { name: /Đổi sang camera sau/ })
    act(() => button.focus())

    await user.keyboard('{Enter}')
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    await act(async () => fakeCameras[1].fail('NotReadableError'))
    await waitFor(() => expect(fakeCameras).toHaveLength(3))
    await act(async () => fakeCameras[2].start('user'))
    await waitFor(() => expect(navigator.mediaDevices.enumerateDevices).toHaveBeenCalledTimes(2))
    await act(async () => undefined)

    // Không còn camera nào để đổi nên không có nút: con trỏ không rơi ra ngoài hộp thoại.
    expect(switchButton(dialog)).not.toBeInTheDocument()
    const notice = within(dialog).getByRole('alert')
    expect(notice).toHaveTextContent('Không mở được camera sau')
    expect(document.activeElement).not.toBe(document.body)
    expect(document.activeElement).toContainElement(notice)
    expect(dialog).toContainElement(document.activeElement as HTMLElement)
  })

  it('máy chỉ có một camera: không có nút đổi camera', async () => {
    useDevices([{ deviceId: 'webcam', label: 'Integrated Webcam' }])
    const { dialog, camera } = await openCamera()

    await act(async () => camera.start())
    await waitFor(() => expect(navigator.mediaDevices.enumerateDevices).toHaveBeenCalled())
    await act(async () => undefined)

    expect(switchButton(dialog)).not.toBeInTheDocument()
  })

  it('camera đã chọn không còn trên máy: mở camera mặc định (camera sau), quên lựa chọn, không báo lỗi', async () => {
    useDevices(TABLET)
    saveCamera('staff', 'cam-da-thao')
    const { dialog, camera } = await openCamera()
    expect(camera.constraints).toMatchObject({ video: { deviceId: { exact: 'cam-da-thao' } } })

    await act(async () => camera.fail('OverconstrainedError'))

    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    expect(fakeCameras[1].constraints).toEqual({ video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } } })
    expect(savedCamera('staff')).toBeNull()
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument()
    await act(async () => fakeCameras[1].start('environment'))
    expect(within(dialog).getByRole('status')).toHaveTextContent('Đưa mã QR ở mặt trước thẻ CCCD vào khung vuông')
  })

  it('camera đã chọn đang bị ứng dụng khác dùng: lần này mở camera mặc định, vẫn nhớ lựa chọn; camera mặc định cũng không mở được thì báo lỗi', async () => {
    useDevices(TABLET)
    saveCamera('staff', 'cam-sau')
    const { dialog, camera } = await openCamera()

    await act(async () => camera.fail('NotReadableError'))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    expect(fakeCameras[1].constraints).toMatchObject({ video: { facingMode: 'environment' } })
    expect(savedCamera('staff')).toBe('cam-sau')

    await act(async () => fakeCameras[1].fail('NotReadableError'))
    expect(await within(dialog).findByText(/Camera đang được ứng dụng khác sử dụng/)).toBeInTheDocument()
    expect(fakeCameras).toHaveLength(2)
  })

  it('trình duyệt chặn camera: báo lỗi như trước, không thử camera khác, vẫn nhớ lựa chọn', async () => {
    useDevices(TABLET)
    saveCamera('staff', 'cam-sau')
    const { dialog, camera } = await openCamera()

    await act(async () => camera.fail('NotAllowedError'))

    expect(await within(dialog).findByText(/Bạn chưa cho phép trang này dùng camera/)).toBeInTheDocument()
    expect(fakeCameras).toHaveLength(1)
    expect(savedCamera('staff')).toBe('cam-sau')
  })
})

describe('Bộ đọc QR của trình duyệt (Chrome Android, quyết định 106)', () => {
  const detect = vi.fn<(source: unknown) => Promise<{ rawValue: string }[]>>()
  let stream: { getTracks: () => { stop: () => void }[]; getVideoTracks: () => ReturnType<typeof fakeTrack>[] }
  let track: ReturnType<typeof fakeTrack>

  beforeEach(() => {
    resetNativeQrDetector()
    detect.mockReset().mockResolvedValue([])
    track = fakeTrack('environment', {})
    stream = { getTracks: () => [track], getVideoTracks: () => [track] }
    vi.mocked(navigator.mediaDevices.getUserMedia).mockResolvedValue(stream as unknown as MediaStream)
    class FakeBarcodeDetector {
      static getSupportedFormats = async () => ['qr_code', 'ean_13']
      detect = detect
    }
    vi.stubGlobal('BarcodeDetector', FakeBarcodeDetector)
    vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue(undefined)
    vi.spyOn(HTMLMediaElement.prototype, 'readyState', 'get').mockReturnValue(4)
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
    resetNativeQrDetector()
  })

  it('dùng bộ đọc của trình duyệt thay thư viện; đọc được mã thì điền và tắt camera', async () => {
    const user = userEvent.setup()
    const onScan = vi.fn()
    render(<QrScanInput onScan={onScan} />)
    detect.mockResolvedValueOnce([]).mockResolvedValue([{ rawValue: QR }])

    await user.click(screen.getByRole('button', { name: /Quét bằng camera/ }))

    await waitFor(() => expect(onScan).toHaveBeenCalledWith(QR))
    expect(onScan).toHaveBeenCalledTimes(1)
    expect(fakeCameras).toHaveLength(0)
    expect(navigator.mediaDevices.getUserMedia).toHaveBeenCalledWith({
      video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } },
    })
    await waitFor(() => expect(track.stop).toHaveBeenCalled())
  })
})

describe('Chụp ảnh mã QR (quyết định 106)', () => {
  beforeEach(() => {
    decodeQrPhoto.mockReset()
    photoBroken = false
  })

  const photo = () => new File(['anh'], 'qr.jpg', { type: 'image/jpeg' })

  it('chụp ảnh bằng camera sau của máy, đọc được mã thì điền như quét', async () => {
    const user = userEvent.setup()
    const onScan = vi.fn()
    render(<QrScanInput onScan={onScan} />)
    decodeQrPhoto.mockResolvedValue(QR)

    const input = screen.getByTestId('qr-photo-input')
    expect(input).toHaveAttribute('accept', 'image/*')
    expect(input).toHaveAttribute('capture', 'environment')
    expect(screen.getByRole('button', { name: /Chụp ảnh mã QR/ })).toBeEnabled()
    await user.upload(input, photo())

    await waitFor(() => expect(onScan).toHaveBeenCalledWith(QR))
    expect(decodeQrPhoto).toHaveBeenCalledTimes(1)
  })

  it('ảnh không có mã đọc được: hướng dẫn chụp lại, không điền gì', async () => {
    const user = userEvent.setup()
    const onScan = vi.fn()
    render(<QrScanInput onScan={onScan} />)
    decodeQrPhoto.mockResolvedValue(null)

    await user.upload(screen.getByTestId('qr-photo-input'), photo())

    expect(await screen.findByText(/Không đọc được mã QR trong ảnh. Chụp lại/)).toBeInTheDocument()
    expect(onScan).not.toHaveBeenCalled()
  })

  it('file không phải ảnh: báo không mở được ảnh', async () => {
    const user = userEvent.setup({ applyAccept: false })
    render(<QrScanInput onScan={vi.fn()} />)
    photoBroken = true

    await user.upload(screen.getByTestId('qr-photo-input'), photo())

    expect(await screen.findByText('Không mở được ảnh này. Hãy chụp lại.')).toBeInTheDocument()
  })
})
