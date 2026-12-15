import { Radio, Typography } from 'antd'
import { useEffect, useState } from 'react'
import { cameraChoices, listCameras, saveCamera, savedCamera, type CameraOption } from '../patients/cameraChoice'
import { cameraBlocked, canUseCamera, hasCamera } from '../patients/cameraSupport'

type Found =
  | { state: 'checking' }
  /** Không có camera, trình duyệt chặn camera, hoặc chỉ có một camera dùng được: không có gì để chọn. */
  | { state: 'none' }
  /** Có camera nhưng trình duyệt chưa cho biết là camera nào (chưa được cho phép dùng camera). */
  | { state: 'locked' }
  | { state: 'ready'; choices: CameraOption[] }

async function findChoices(): Promise<Found> {
  if (!canUseCamera() || !(await hasCamera()) || (await cameraBlocked())) {
    return { state: 'none' }
  }
  const cameras = await listCameras()
  if (cameras.length === 0) {
    return { state: 'locked' }
  }
  const choices = cameraChoices(cameras)
  return choices.length > 1 ? { state: 'ready', choices } : { state: 'none' }
}

function choiceLabel(camera: CameraOption, index: number): string {
  if (camera.facing === 'user') {
    return 'Camera trước'
  }
  if (camera.facing === 'environment') {
    return 'Camera sau'
  }
  return camera.label || `Camera ${index + 1}`
}

/**
 * Chọn camera kiosk dùng để quét thẻ căn cước (quyết định 123), trong hộp dành cho nhân viên (giữ logo 3 giây). Kiosk là máy
 * tính bảng thì mặc định mở camera trước; nhân viên chọn camera sau nếu cần. Lựa chọn được nhớ trên máy cho mọi lượt sau;
 * người bệnh không đổi được camera. Máy chỉ có một camera dùng được thì không hiện.
 */
export function KioskCameraSetting({ onChange }: { onChange: () => void }) {
  const [found, setFound] = useState<Found>({ state: 'checking' })
  const [selected, setSelected] = useState(() => savedCamera('kiosk'))

  useEffect(() => {
    let active = true
    void findChoices().then((result) => {
      if (active) {
        setFound(result)
      }
    })
    return () => {
      active = false
    }
  }, [])

  if (found.state === 'checking' || found.state === 'none') {
    return null
  }
  if (found.state === 'locked') {
    return (
      <Typography.Paragraph type="secondary">
        Chọn camera quét thẻ: trình duyệt chưa cho biết máy có những camera nào. Chạm “Quét CCCD” để mở camera (lần đầu trình
        duyệt hỏi quyền dùng camera, chọn Cho phép), rồi giữ biểu tượng bệnh viện 3 giây để mở lại hộp này.
      </Typography.Paragraph>
    )
  }
  // Chưa chọn (hoặc camera đã chọn không còn): kiosk mở camera trước như mặc định; camera trước đứng đầu danh sách.
  const { choices } = found
  const current = choices.find((camera) => camera.deviceId === selected) ?? choices[0]
  return (
    <section>
      <Typography.Title level={5} id="kiosk-camera-title">
        Camera quét thẻ căn cước
      </Typography.Title>
      <Radio.Group
        aria-labelledby="kiosk-camera-title"
        name="kiosk-camera"
        optionType="button"
        buttonStyle="solid"
        size="large"
        value={current.deviceId}
        options={choices.map((camera, index) => ({ value: camera.deviceId, label: choiceLabel(camera, index) }))}
        onChange={(event) => {
          const id = String(event.target.value)
          saveCamera('kiosk', id)
          setSelected(id)
          onChange()
        }}
      />
      <Typography.Paragraph type="secondary" style={{ marginTop: 8 }}>
        Máy nhớ camera đã chọn cho mọi lượt sau. Camera đã chọn đang bận thì lượt đó kiosk mở camera trước.
      </Typography.Paragraph>
    </section>
  )
}
