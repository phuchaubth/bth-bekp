import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fakeCameras, fakeTrack, installFakeMediaDevices } from '../../test/fakeCamera'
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
