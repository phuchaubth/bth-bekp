import { BulbFilled, BulbOutlined } from '@ant-design/icons'
import { Button, Flex, Segmented, Typography } from 'antd'
import { useMemo, useState, type ReactNode } from 'react'
import { cameraAbilities, setTorch, setZoom } from './cameraTrack'

/**
 * Nút đèn và mức phóng to của camera đang quét (quyết định 106). Chỉ hiện khi camera có các khả năng này (thường là camera sau
 * của máy tính bảng, điện thoại trên Chrome Android). Quầy thiếu sáng thì bật đèn; mã nhỏ khó lấy nét thì phóng to rồi đưa
 * thẻ ra xa hơn một chút. `extra`: nút khác đặt đầu hàng (nút đổi camera, quyết định 123).
 */
export default function CameraTools({ track, extra }: { track: MediaStreamTrack; extra?: ReactNode }) {
  const abilities = useMemo(() => cameraAbilities(track), [track])
  const [torchOn, setTorchOn] = useState(false)
  const [zoom, setZoomLevel] = useState(1)

  if (!extra && !abilities.torch && abilities.zoomLevels.length === 0) {
    return null
  }
  return (
    <Flex gap={12} wrap align="center" style={{ marginTop: 12 }}>
      {extra}
      {abilities.torch && (
        <Button
          icon={torchOn ? <BulbFilled /> : <BulbOutlined />}
          aria-pressed={torchOn}
          onClick={() => {
            const next = !torchOn
            void setTorch(track, next).then((ok) => ok && setTorchOn(next))
          }}
        >
          {torchOn ? 'Tắt đèn' : 'Bật đèn'}
        </Button>
      )}
      {abilities.zoomLevels.length > 0 && (
        <Flex gap={8} align="center">
          <Typography.Text type="secondary">Phóng to</Typography.Text>
          <Segmented
            aria-label="Phóng to"
            value={zoom}
            options={abilities.zoomLevels.map((level) => ({ value: level, label: `${String(level).replace('.', ',')}×` }))}
            onChange={(level) => {
              void setZoom(track, level).then((ok) => ok && setZoomLevel(level))
            }}
          />
        </Flex>
      )}
    </Flex>
  )
}
