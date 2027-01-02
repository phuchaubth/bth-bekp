import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { installFakeMediaDevices } from '../../test/fakeCamera'
import { saveCamera, savedCamera } from '../patients/cameraChoice'
import { KioskCameraSetting } from './KioskCameraSetting'

// Quyết định 123: nhân viên chọn camera quét thẻ của kiosk trong hộp dành cho nhân viên. Thiết bị giả lập.
describe('Chọn camera quét thẻ của kiosk', () => {
  let removeCamera: (() => void) | undefined

  afterEach(() => {
    removeCamera?.()
    removeCamera = undefined
    localStorage.clear()
  })

  it('máy có hai webcam không rõ mặt: hiện tên camera, camera không có tên thì đánh số; chưa chọn thì camera đầu tiên', async () => {
    removeCamera = installFakeMediaDevices([
      { deviceId: 'usb-1', label: 'USB Document Camera' },
      { deviceId: 'usb-2', label: '' },
    ])
    const onChange = vi.fn()
    const user = userEvent.setup()
    render(<KioskCameraSetting onChange={onChange} />)

    expect(await screen.findByRole('radio', { name: 'USB Document Camera' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'Camera 2' })).not.toBeChecked()

    await user.click(screen.getByText('Camera 2'))

    expect(screen.getByRole('radio', { name: 'Camera 2' })).toBeChecked()
    expect(savedCamera('kiosk')).toBe('usb-2')
    expect(savedCamera('staff')).toBeNull()
    expect(onChange).toHaveBeenCalledTimes(1)
  })

  it('webcam có chữ "Wide" trong tên (máy HP) cùng camera USB: có đủ hai camera để chọn, camera hồng ngoại không có', async () => {
    removeCamera = installFakeMediaDevices([
      { deviceId: 'hp', label: 'HP Wide Vision HD Camera' },
      { deviceId: 'hp-ir', label: 'HP IR Camera' },
      { deviceId: 'usb', label: 'USB2.0 PC CAMERA' },
    ])
    render(<KioskCameraSetting onChange={vi.fn()} />)

    expect(await screen.findByRole('radio', { name: 'HP Wide Vision HD Camera' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'USB2.0 PC CAMERA' })).not.toBeChecked()
    expect(screen.queryByRole('radio', { name: 'HP IR Camera' })).not.toBeInTheDocument()
  })

  it('camera đã chọn không còn trên máy: đánh dấu camera trước (kiosk mở camera trước như mặc định), không tự đổi lựa chọn', async () => {
    saveCamera('kiosk', 'cam-cu')
    removeCamera = installFakeMediaDevices([
      { deviceId: 'cam-sau', label: 'Back Camera', facingMode: 'environment' },
      { deviceId: 'cam-truoc', label: 'Front Camera', facingMode: 'user' },
    ])
    render(<KioskCameraSetting onChange={vi.fn()} />)

    expect(await screen.findByRole('radio', { name: 'Camera trước' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'Camera sau' })).not.toBeChecked()
    expect(savedCamera('kiosk')).toBe('cam-cu')
  })

  it('trang không chạy HTTPS (trình duyệt không cho dùng camera): không hiện phần chọn camera', async () => {
    const { container } = render(<KioskCameraSetting onChange={vi.fn()} />)
    await waitFor(() => expect(container).toBeEmptyDOMElement())
  })
})
