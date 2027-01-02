import { describe, expect, it } from 'vitest'
import { fakeTrack } from '../../test/fakeCamera'
import { cameraAbilities, focusContinuously, setTorch, setZoom } from './cameraTrack'

const asTrack = (track: ReturnType<typeof fakeTrack>) => track as unknown as MediaStreamTrack

describe('Điều khiển camera (quyết định 106)', () => {
  it('camera sau của máy tính bảng: có đèn, các mức phóng to trong khả năng camera, lấy nét liên tục', () => {
    const track = fakeTrack('environment', { torch: true, zoom: { min: 1, max: 8 }, focusMode: ['continuous', 'manual'] })

    expect(cameraAbilities(asTrack(track))).toEqual({ torch: true, zoomLevels: [1, 1.5, 2, 3], continuousFocus: true })
  })

  it('webcam, trình duyệt không cho biết khả năng: không có gì', () => {
    expect(cameraAbilities(asTrack(fakeTrack(undefined, {})))).toEqual({ torch: false, zoomLevels: [], continuousFocus: false })
    expect(cameraAbilities({ getSettings: () => ({}) } as unknown as MediaStreamTrack).zoomLevels).toEqual([])
    expect(cameraAbilities(null).torch).toBe(false)
  })

  it('camera chỉ phóng được rất ít (dưới 1,5×): không hiện mức phóng', () => {
    expect(cameraAbilities(asTrack(fakeTrack('environment', { zoom: { min: 1, max: 1.2 } }))).zoomLevels).toEqual([])
  })

  it('áp đèn, phóng to; camera từ chối thì trả false, không báo lỗi', async () => {
    const track = fakeTrack('environment', { torch: true })

    await expect(setTorch(asTrack(track), true)).resolves.toBe(true)
    expect(track.applyConstraints).toHaveBeenCalledWith({ advanced: [{ torch: true }] })
    track.applyConstraints.mockImplementation(async () => {
      throw new DOMException('Không hỗ trợ (giả lập)', 'OverconstrainedError')
    })
    await expect(setZoom(asTrack(track), 2)).resolves.toBe(false)
  })

  it('chỉ bật lấy nét liên tục khi camera có chế độ này', () => {
    const fixed = fakeTrack('environment', { focusMode: ['manual'] })
    focusContinuously(asTrack(fixed))
    expect(fixed.applyConstraints).not.toHaveBeenCalled()

    const auto = fakeTrack('environment', { focusMode: ['continuous'] })
    focusContinuously(asTrack(auto))
    expect(auto.applyConstraints).toHaveBeenCalledWith({ advanced: [{ focusMode: 'continuous' }] })
  })
})
