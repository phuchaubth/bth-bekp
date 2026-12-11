import { CameraOutlined, PictureOutlined, ScanOutlined } from '@ant-design/icons'
import { Alert, Button, Flex, Input, type InputRef } from 'antd'
import { lazy, Suspense, useRef, useState } from 'react'

const CameraScannerModal = lazy(() => import('./CameraScannerModal'))

const PHOTO_NOT_FOUND =
  'Không đọc được mã QR trong ảnh. Chụp lại: để mã QR ở giữa ảnh, chiếm khoảng một phần ba khung hình, rõ nét, không bị lóa đèn.'

interface Props {
  onScan: (raw: string) => void
  autoFocus?: boolean
  disabled?: boolean
}

/**
 * Nhận mã QR trên CCCD theo hai cách:
 * 1. Máy quét mã vạch 2D ở chế độ bàn phím: đặt con trỏ vào ô, quét, máy quét tự gõ nội dung rồi nhấn Enter.
 * 2. Camera của máy tính bảng/điện thoại/webcam (cần HTTPS).
 * 3. Chụp ảnh mã QR bằng ứng dụng camera của máy (quyết định 106): ảnh nét hơn khung hình video nên đọc được mã nhỏ khi quét
 *    camera bị trượt; trên máy tính thì chọn file ảnh. Ảnh chỉ đọc ngay trên máy, không lưu, không gửi lên máy chủ.
 */
export function QrScanInput({ onScan, autoFocus = false, disabled = false }: Props) {
  const [value, setValue] = useState('')
  const [cameraOpen, setCameraOpen] = useState(false)
  const inputRef = useRef<InputRef>(null)
  const photoRef = useRef<HTMLInputElement>(null)
  const [readingPhoto, setReadingPhoto] = useState(false)
  const [photoError, setPhotoError] = useState<string | null>(null)

  const submit = (raw: string) => {
    const text = raw.trim()
    if (text) {
      onScan(text)
    }
    setValue('')
  }

  const readPhoto = async (file: File | undefined) => {
    if (!file) {
      return
    }
    setPhotoError(null)
    setReadingPhoto(true)
    try {
      // Thư viện đọc mã chỉ tải khi cần.
      const { decodeQrPhoto } = await import('./qrPhotoDecoder')
      const text = await decodeQrPhoto(file)
      if (text) {
        submit(text)
      } else {
        setPhotoError(PHOTO_NOT_FOUND)
      }
    } catch {
      setPhotoError('Không mở được ảnh này. Hãy chụp lại.')
    } finally {
      setReadingPhoto(false)
    }
  }

  return (
    <Flex gap={8} wrap>
      <Input
        ref={inputRef}
        aria-label="Mã QR trên CCCD"
        prefix={<ScanOutlined />}
        placeholder="Đặt con trỏ vào đây rồi quét mã QR trên CCCD (máy quét 2D)"
        value={value}
        autoFocus={autoFocus}
        disabled={disabled}
        autoComplete="off"
        spellCheck={false}
        style={{ flex: '1 1 320px' }}
        onChange={(e) => setValue(e.target.value)}
        onPressEnter={() => submit(value)}
      />
      <Button icon={<CameraOutlined />} disabled={disabled} onClick={() => setCameraOpen(true)}>
        Quét bằng camera
      </Button>
      <Button
        icon={<PictureOutlined />}
        disabled={disabled}
        loading={readingPhoto}
        onClick={() => {
          setPhotoError(null)
          photoRef.current?.click()
        }}
      >
        {readingPhoto ? 'Đang đọc ảnh…' : 'Chụp ảnh mã QR'}
      </Button>
      <input
        ref={photoRef}
        type="file"
        accept="image/*"
        capture="environment"
        hidden
        data-testid="qr-photo-input"
        onChange={(e) => {
          const file = e.target.files?.[0]
          // Xóa lựa chọn để chụp lại cùng tên file vẫn đọc.
          e.target.value = ''
          void readPhoto(file)
        }}
      />
      {photoError && (
        <Alert type="warning" showIcon title={photoError} style={{ flex: '1 1 100%' }} closable onClose={() => setPhotoError(null)} />
      )}
      {cameraOpen && (
        <Suspense fallback={null}>
          <CameraScannerModal
            onClose={() => {
              setCameraOpen(false)
              inputRef.current?.focus()
            }}
            onDetected={(raw) => {
              setCameraOpen(false)
              submit(raw)
            }}
          />
        </Suspense>
      )}
    </Flex>
  )
}
