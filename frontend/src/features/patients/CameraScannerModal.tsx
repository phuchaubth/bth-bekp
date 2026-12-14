import { SwapOutlined } from '@ant-design/icons'
import { Alert, Button, Modal, Typography } from 'antd'
import { useCallback, useRef, useState, type CSSProperties, type ReactNode } from 'react'
import { switchFailureMessage, switchLabel, useCameraChoice } from './cameraChoice'
import { cameraErrorName, canUseCamera } from './cameraSupport'
import CameraTools from './CameraTools'
import QrCameraView from './QrCameraView'

interface Props {
  onDetected: (raw: string) => void
  onClose: () => void
  /** Tiêu đề, hướng dẫn khi camera đã mở; mặc định là quét CCCD (thiết bị CNTT dùng lại để quét tem tài sản). */
  title?: string
  hint?: string
  /**
   * Quét liên tục (thư ký quét mã cá nhân của nhiều người dự họp): chuyển mọi mã mới, bỏ qua mã đã chuyển trong lần mở này; hộp
   * thoại không tự đóng. Mặc định chỉ chuyển mã đầu tiên.
   */
  continuous?: boolean
  /** Nội dung dưới khung camera (kết quả các lần quét). */
  footer?: ReactNode
}

const CCCD_HINT =
  'Đưa mã QR ở mặt trước thẻ CCCD vào khung vuông, cách camera khoảng một gang tay, giữ yên 1–2 giây. Hình bị mờ thì đưa thẻ ra xa hơn một chút.'

const INSECURE_CONNECTION =
  'Trình duyệt không cho phép dùng camera trên kết nối này. Camera chỉ hoạt động khi truy cập qua HTTPS (hoặc localhost).'

/** Khung vuông hướng dẫn, như trên kiosk: nằm trong vùng giữa khung hình mà bộ đọc phóng to để đọc mã nhỏ trên thẻ. */
const TARGET_STYLE: CSSProperties = {
  position: 'absolute',
  top: '50%',
  left: '50%',
  width: '46%',
  aspectRatio: '1',
  transform: 'translate(-50%, -50%)',
  border: '3px dashed rgba(255, 255, 255, 0.9)',
  borderRadius: 12,
  boxShadow: '0 0 0 100vmax rgba(0, 0, 0, 0.3)',
  pointerEvents: 'none',
}

function cameraErrorMessage(error: unknown): string {
  const name = cameraErrorName(error)
  if (name === 'NotAllowedError' || name === 'SecurityError') {
    return 'Bạn chưa cho phép trang này dùng camera. Hãy cho phép trong cài đặt trình duyệt rồi thử lại.'
  }
  if (name === 'NotFoundError' || name === 'OverconstrainedError') {
    return 'Không tìm thấy camera trên thiết bị này. Hãy dùng máy quét 2D hoặc nhập tay.'
  }
  if (name === 'NotReadableError') {
    return 'Camera đang được ứng dụng khác sử dụng. Hãy đóng ứng dụng đó rồi thử lại.'
  }
  // Ghi kèm tên lỗi của trình duyệt để bộ phận CNTT tra cứu khi người dùng chụp màn hình gửi.
  return `Không mở được camera${name ? ` (${name})` : ''}. Hãy dùng máy quét 2D hoặc nhập tay.`
}

/**
 * Quét mã QR trên CCCD bằng camera (ưu tiên camera sau trên máy tính bảng/điện thoại). Máy có từ hai camera thì có nút đổi
 * camera; camera đã chọn được nhớ trên máy cho mọi màn hình quét của nhân viên (quyết định 123). Được tải khi cần.
 */
export default function CameraScannerModal({
  onDetected,
  onClose,
  title = 'Quét mã QR trên CCCD bằng camera',
  hint = CCCD_HINT,
  continuous = false,
  footer,
}: Props) {
  const [error, setError] = useState<string | null>(() => (canUseCamera() ? null : INSECURE_CONNECTION))
  const [started, setStarted] = useState(false)
  const [track, setTrack] = useState<MediaStreamTrack | null>(null)
  const camera = useCameraChoice('staff')
  // Nút đổi camera tạm biến mất trong lúc mở camera mới: hiện lại thì trả con trỏ bàn phím về nút (người dùng bàn phím, trình đọc
  // màn hình không bị mất chỗ). Camera vừa chọn không mở được thì con trỏ về dòng báo lỗi trước; máy chỉ còn một camera dùng
  // được thì nút không hiện lại, con trỏ ở lại dòng báo lỗi, vẫn trong hộp thoại.
  const refocusSwitch = useRef(false)
  const focusFailure = useCallback((notice: HTMLDivElement | null) => {
    if (notice && refocusSwitch.current) {
      notice.focus()
    }
  }, [])
  // Camera đọc liên tục; mặc định chỉ chuyển mã đầu tiên (hộp thoại đóng ngay sau đó), quét liên tục thì chuyển mỗi mã một lần.
  const detected = useRef(false)
  const seen = useRef(new Set<string>())

  return (
    <Modal open title={title} footer={null} onCancel={onClose} destroyOnHidden>
      {error ? (
        <Alert type="warning" showIcon title={error} />
      ) : (
        <>
          <div style={{ position: 'relative', overflow: 'hidden', borderRadius: 8, aspectRatio: '4 / 3', background: '#000' }}>
            <QrCameraView
              style={{ height: '100%' }}
              deviceId={camera.deviceId}
              onStarted={(cameraTrack) => {
                setStarted(true)
                setTrack(cameraTrack)
                camera.started(cameraTrack)
              }}
              onError={(failure) => {
                // Camera đã chọn không mở được: mở camera khác thay (camera mặc định, hoặc camera đang dùng trước khi bấm đổi).
                if (!camera.fallBack(failure)) {
                  setError(cameraErrorMessage(failure))
                }
              }}
              onDetected={(text) => {
                if (continuous) {
                  if (!seen.current.has(text)) {
                    seen.current.add(text)
                    onDetected(text)
                  }
                } else if (!detected.current) {
                  detected.current = true
                  onDetected(text)
                }
              }}
            />
            <span aria-hidden="true" data-testid="camera-target" style={TARGET_STYLE} />
          </div>
          <Typography.Paragraph type="secondary" role="status" style={{ marginTop: 12, marginBottom: 0 }}>
            {started ? hint : 'Đang mở camera… Nếu trình duyệt hỏi quyền dùng camera, hãy chọn Cho phép.'}
          </Typography.Paragraph>
          {camera.failure && (
            <div ref={focusFailure} tabIndex={-1} style={{ marginTop: 12 }}>
              <Alert type="warning" showIcon title={switchFailureMessage(camera.failure)} />
            </div>
          )}
          {track && (
            <CameraTools
              track={track}
              extra={
                camera.next && (
                  <Button
                    ref={(button) => {
                      if (button && refocusSwitch.current) {
                        refocusSwitch.current = false
                        button.focus()
                      }
                    }}
                    icon={<SwapOutlined />}
                    onClick={() => {
                      // Tắt camera đang chạy rồi mở camera đã chọn; đèn, phóng to tính lại theo camera mới.
                      refocusSwitch.current = true
                      setStarted(false)
                      setTrack(null)
                      camera.switchCamera()
                    }}
                  >
                    {switchLabel(camera.next, camera.facing)}
                  </Button>
                )
              }
            />
          )}
          {footer}
        </>
      )}
    </Modal>
  )
}
