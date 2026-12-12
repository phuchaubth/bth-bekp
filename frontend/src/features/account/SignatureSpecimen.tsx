import { DeleteOutlined, EditOutlined, PictureOutlined, RotateRightOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Modal, Popconfirm, Slider, Spin, Typography } from 'antd'
import { useEffect, useMemo, useRef, useState } from 'react'
import { accountApi, accountKeys, useSignatureSpecimen } from '../../api/account'
import { errorMessage } from '../../utils/formErrors'
import { SignatureFrameBox } from '../signing/SignatureFrame'
import { SignaturePad, type SignaturePadHandle } from '../signing/SignaturePad'
import {
  adjustedThreshold,
  extractSignature,
  grayToPngBase64,
  MAX_PHOTO_FILE_BYTES,
  otsuThreshold,
  readPhotoAsGray,
  type GrayImage,
} from './signaturePhoto'

/**
 * Ảnh chữ ký mẫu của mình (tải có xác thực, hiển thị qua blob URL), mực xanh như khi in. Chưa có thì hiện `empty`. `fill`: phủ
 * vừa vùng chứa (trong khung chữ ký), giữ tỉ lệ.
 */
export function SpecimenImage({ height = 72, empty, fill = false }: { height?: number; empty?: React.ReactNode; fill?: boolean }) {
  const specimen = useSignatureSpecimen()
  const url = useMemo(() => (specimen.data ? URL.createObjectURL(specimen.data) : null), [specimen.data])
  useEffect(() => () => {
    if (url) URL.revokeObjectURL(url)
  }, [url])

  if (specimen.isPending) return <Spin size="small" />
  if (!url) return <>{empty ?? null}</>
  return (
    <img
      src={url}
      alt="Chữ ký mẫu của bạn"
      style={fill ? { width: '100%', height: '100%', objectFit: 'contain' } : { height, maxWidth: '100%', objectFit: 'contain' }}
    />
  )
}

/** Thẻ "Chữ ký mẫu" ở trang Tài khoản: ký trong khung hoặc tải ảnh chữ ký để lưu hoặc thay, xóa chữ ký mẫu. */
export function SignatureSpecimenCard() {
  const specimen = useSignatureSpecimen()
  const [drawing, setDrawing] = useState(false)
  const [uploading, setUploading] = useState(false)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const remove = useMutation({
    mutationFn: () => accountApi.deleteSignatureSpecimen(),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: accountKeys.signatureSpecimen })
      message.success('Đã xóa chữ ký mẫu.')
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  return (
    <Flex vertical gap={12}>
      <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
        Khi ký xác nhận phiếu, bạn ký bằng chữ ký mẫu chỉ với một lần bấm, không phải vẽ lại. Có thể ký trong khung hoặc tải
        ảnh chụp chữ ký của bạn trên giấy trắng.
      </Typography.Paragraph>
      <SignatureFrameBox plainHeight={112}>
        <SpecimenImage fill empty={<Typography.Text type="secondary">Chưa có chữ ký mẫu</Typography.Text>} />
      </SignatureFrameBox>
      {specimen.isError && <Alert type="error" showIcon title={errorMessage(specimen.error)} />}
      <Flex gap={8} wrap>
        <Button type="primary" icon={<EditOutlined />} onClick={() => setDrawing(true)}>
          {specimen.data ? 'Ký lại chữ ký mẫu' : 'Ký chữ ký mẫu'}
        </Button>
        <Button icon={<PictureOutlined />} onClick={() => setUploading(true)}>
          Tải ảnh chữ ký
        </Button>
        {specimen.data && (
          <Popconfirm
            title="Xóa chữ ký mẫu?"
            description="Phiếu đã ký giữ nguyên chữ ký đã ký."
            okText="Xóa"
            cancelText="Hủy"
            okButtonProps={{ danger: true }}
            onConfirm={() => remove.mutate()}
          >
            <Button danger icon={<DeleteOutlined />} loading={remove.isPending}>
              Xóa
            </Button>
          </Popconfirm>
        )}
      </Flex>
      {drawing && <DrawSpecimenModal onClose={() => setDrawing(false)} />}
      {uploading && <UploadSpecimenModal onClose={() => setUploading(false)} />}
    </Flex>
  )
}

function DrawSpecimenModal({ onClose }: { onClose: () => void }) {
  const pad = useRef<SignaturePadHandle>(null)
  const [hasInk, setHasInk] = useState(false)
  const save = useSaveSpecimen(onClose)

  return (
    <Modal
      open
      title="Ký chữ ký mẫu"
      okText="Lưu chữ ký mẫu"
      cancelText="Đóng"
      width={640}
      okButtonProps={{ disabled: !hasInk, loading: save.isPending }}
      onOk={() => pad.current && save.mutate(pad.current.toPngBase64())}
      onCancel={onClose}
    >
      <Typography.Paragraph>Ký như khi ký giấy tờ thường ngày. Chữ ký này dùng để đối chiếu khi bạn ký xác nhận phiếu.</Typography.Paragraph>
      <SignaturePad ref={pad} onInkChange={setHasInk} disabled={save.isPending} />
    </Modal>
  )
}

function useSaveSpecimen(onClose: () => void) {
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  return useMutation({
    mutationFn: (image: string) => accountApi.saveSignatureSpecimen(image),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: accountKeys.signatureSpecimen })
      message.success('Đã lưu chữ ký mẫu.')
      onClose()
    },
    onError: (e) => message.error(errorMessage(e)),
  })
}

const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp']

/**
 * Tải ảnh chụp hoặc scan chữ ký làm chữ ký mẫu: phần mềm xóa nền giấy, cắt sát nét ký, cho xem trước; chỉnh độ đậm và xoay
 * ảnh nếu cần. Ảnh gốc không gửi lên máy chủ, chỉ gửi ảnh chữ ký đã xử lý (như chữ ký vẽ trong khung).
 */
function UploadSpecimenModal({ onClose }: { onClose: () => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [rotation, setRotation] = useState(0)
  const [darkness, setDarkness] = useState(0)
  const [photo, setPhoto] = useState<{ gray: GrayImage; otsu: number } | null>(null)
  const [reading, setReading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const save = useSaveSpecimen(onClose)

  // Chỉ dùng kết quả của lần đọc ảnh mới nhất (chọn ảnh khác hoặc xoay trong lúc đang đọc).
  const lastLoad = useRef(0)
  const load = (picked: File, turn: number) => {
    const id = ++lastLoad.current
    setReading(true)
    setError(null)
    readPhotoAsGray(picked, turn)
      .then((gray) => {
        if (id === lastLoad.current) setPhoto({ gray, otsu: otsuThreshold(gray.pixels) })
      })
      .catch(() => {
        if (id === lastLoad.current) {
          setPhoto(null)
          setError('Không đọc được ảnh. Hãy chọn ảnh JPG hoặc PNG khác.')
        }
      })
      .finally(() => {
        if (id === lastLoad.current) setReading(false)
      })
  }

  const result = useMemo(
    () => (photo ? extractSignature(photo.gray, adjustedThreshold(photo.otsu, darkness)) : null),
    [photo, darkness],
  )
  const preview = useMemo(() => (result ? `data:image/png;base64,${grayToPngBase64(result, true)}` : null), [result])

  const choose = (picked: File | undefined) => {
    if (!picked) return
    if (!PHOTO_TYPES.includes(picked.type)) {
      setError('Chỉ nhận ảnh JPG, PNG hoặc WebP.')
      return
    }
    if (picked.size > MAX_PHOTO_FILE_BYTES) {
      setError('Ảnh quá lớn (tối đa 15 MB).')
      return
    }
    setPhoto(null)
    setRotation(0)
    setDarkness(0)
    setFile(picked)
    load(picked, 0)
  }

  return (
    <Modal
      open
      title="Tải ảnh chữ ký"
      okText="Lưu chữ ký mẫu"
      cancelText="Đóng"
      width={640}
      okButtonProps={{ disabled: !result || reading, loading: save.isPending }}
      onOk={() => result && save.mutate(grayToPngBase64(result))}
      onCancel={onClose}
    >
      <Typography.Paragraph>
        Ký bằng bút bi xanh hoặc đen lên giấy trắng, chụp thẳng và đủ sáng (hoặc scan), rồi chọn ảnh. Phần mềm tự xóa nền giấy
        và cắt sát chữ ký. Chỉ tải ảnh chữ ký của chính bạn.
      </Typography.Paragraph>
      <input
        ref={input}
        type="file"
        accept={PHOTO_TYPES.join(',')}
        aria-label="Chọn ảnh chữ ký"
        style={{ display: 'none' }}
        onChange={(e) => {
          choose(e.target.files?.[0])
          e.target.value = ''
        }}
      />
      <Flex gap={8} wrap style={{ marginBottom: 12 }}>
        <Button icon={<PictureOutlined />} onClick={() => input.current?.click()} disabled={save.isPending}>
          {file ? 'Chọn ảnh khác' : 'Chọn ảnh'}
        </Button>
        {file && (
          <Button icon={<RotateRightOutlined />} onClick={() => {
              const next = (rotation + 90) % 360
              setRotation(next)
              load(file, next)
            }} disabled={reading || save.isPending}>
            Xoay ảnh
          </Button>
        )}
      </Flex>
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} />}
      {reading ? (
        <Spin />
      ) : photo ? (
        <Flex vertical gap={8}>
          <SignatureFrameBox plainHeight={112}>
            {preview ? (
              <img src={preview} alt="Xem trước chữ ký mẫu" style={{ width: '100%', height: '100%', objectFit: 'contain' }} />
            ) : (
              <Typography.Text type="secondary">Chưa thấy chữ ký</Typography.Text>
            )}
          </SignatureFrameBox>
          {!result && (
            <Alert
              type="warning"
              showIcon
              title="Không tách được chữ ký khỏi nền. Kéo độ đậm sang phải, hoặc chụp lại ảnh rõ hơn trên giấy trắng."
            />
          )}
          <Flex align="center" gap={12}>
            <Typography.Text style={{ whiteSpace: 'nowrap' }}>Độ đậm nét</Typography.Text>
            <Slider
              style={{ flex: 1 }}
              min={-60}
              max={60}
              step={5}
              value={darkness}
              onChange={setDarkness}
              tooltip={{ formatter: null }}
              ariaLabelForHandle="Độ đậm nét"
            />
          </Flex>
          <Typography.Text type="secondary">
            Nền còn vết bẩn: kéo sang trái. Nét bị đứt hoặc mờ: kéo sang phải. Chữ ký sẽ in màu xanh như khung xem trước.
          </Typography.Text>
        </Flex>
      ) : null}
    </Modal>
  )
}
