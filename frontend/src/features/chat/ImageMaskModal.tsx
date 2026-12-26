import { UndoOutlined } from '@ant-design/icons'
import { Alert, App, Button, Flex, Modal, Radio, Typography } from 'antd'
import { useCallback, useEffect, useRef, useState, type PointerEvent } from 'react'
import { errorMessage } from '../../utils/formErrors'
import { encodeCanvas } from '../announcements/imageFile'
import type { Box } from './privateText'

/** Hình đã che và, khi người gửi cho mở phần che, hình gốc. */
export interface MaskedImage {
  image: string
  original: string | null
}

/** Gửi hai hình trong một yêu cầu (máy chủ nhận tối đa 2 MB, Base64 dài thêm một phần ba) nên mỗi hình nhỏ hơn. */
const PAIR_BYTES = 700 * 1024

/** Chạm nhẹ thì không tính là che: chạm vào chỗ đã che là bỏ che chỗ đó. */
const MIN_SIDE = 4

/** Điểm có nằm trong chỗ che không, kể cả chỗ che nằm nghiêng. */
function covers(box: Box, p: { x: number; y: number }): boolean {
  const dx = p.x - box.x - box.width / 2
  const dy = p.y - box.y - box.height / 2
  const [c, s] = [Math.cos(box.angle ?? 0), Math.sin(box.angle ?? 0)]
  return Math.abs(dx * c + dy * s) <= box.width / 2 && Math.abs(dy * c - dx * s) <= box.height / 2
}

/**
 * Bắt buộc xem lại hình trước khi gửi (quyết định 145): kéo để che kín tên, mã, mặt người bệnh. Vùng che là màu đặc vẽ thẳng vào hình
 * (không làm nhòe vì chữ nhòe có khi khôi phục được). Máy của người gửi tự tìm và che sẵn chỗ giống thông tin người bệnh (quyết định 153);
 * chỉ là gợi ý, người gửi vẫn phải xem lại rồi bấm xác nhận. Mặc định "Che hẳn": máy chủ chỉ nhận hình đã che. Quản trị đã cho phép và người gửi
 * chọn "Che, cho mở xem" thì mới gửi kèm hình gốc.
 */
export function ImageMaskModal({
  source,
  allowReveal,
  onDone,
  onCancel,
}: {
  source: HTMLCanvasElement
  allowReveal: boolean
  onDone: (result: MaskedImage) => void
  onCancel: () => void
}) {
  const { message } = App.useApp()
  // Hộp thoại dựng khung hình sau lần chạy effect đầu tiên: giữ bằng state để có khung là vẽ ngay, không đợi tới lúc kéo.
  const [canvas, setCanvas] = useState<HTMLCanvasElement | null>(null)
  const start = useRef<{ x: number; y: number } | null>(null)
  const [boxes, setBoxes] = useState<Box[]>([])
  const [drawing, setDrawing] = useState<Box | null>(null)
  const [reveal, setReveal] = useState(false)
  const [saving, setSaving] = useState(false)
  /** Kết quả tự tìm: null là đang tìm. */
  const [search, setSearch] = useState<{ count: number; complete: boolean } | null>(null)

  useEffect(() => {
    let active = true
    let stop: () => void = () => {}
    const stopped = new Promise<void>((resolve) => (stop = resolve))
    // Bộ đọc chữ chỉ tải khi có hình cần xem lại.
    import('./findPrivate')
      .then(({ findPrivate }) => findPrivate(source, stopped))
      .catch(() => ({ boxes: [], complete: false }))
      .then(({ boxes: found, complete }) => {
        if (!active) return
        setBoxes((all) => [...found, ...all])
        setSearch({ count: found.length, complete })
      })
    return () => {
      active = false
      stop()
    }
  }, [source])

  const paint = useCallback(
    (target: HTMLCanvasElement, areas: Box[]) => {
      const context = target.getContext('2d')
      if (!context) return
      context.drawImage(source, 0, 0)
      context.fillStyle = '#000'
      for (const box of areas) {
        if (!box.angle) {
          context.fillRect(box.x, box.y, box.width, box.height)
          continue
        }
        context.save()
        context.translate(box.x + box.width / 2, box.y + box.height / 2)
        context.rotate(box.angle)
        context.fillRect(-box.width / 2, -box.height / 2, box.width, box.height)
        context.restore()
      }
    },
    [source],
  )
  useEffect(() => {
    if (canvas) paint(canvas, drawing ? [...boxes, drawing] : boxes)
  }, [canvas, paint, boxes, drawing])

  /** Vị trí con trỏ theo điểm ảnh của hình, không ra ngoài hình. */
  const at = (e: PointerEvent<HTMLCanvasElement>) => {
    const rect = e.currentTarget.getBoundingClientRect()
    return {
      x: Math.min(source.width, Math.max(0, ((e.clientX - rect.left) / rect.width) * source.width)),
      y: Math.min(source.height, Math.max(0, ((e.clientY - rect.top) / rect.height) * source.height)),
    }
  }
  const boxTo = (p: { x: number; y: number }): Box | null => {
    const s = start.current
    if (!s) return null
    const x = Math.floor(Math.min(s.x, p.x))
    const y = Math.floor(Math.min(s.y, p.y))
    return { x, y, width: Math.ceil(Math.max(s.x, p.x)) - x, height: Math.ceil(Math.max(s.y, p.y)) - y }
  }
  const finish = (e: PointerEvent<HTMLCanvasElement>) => {
    const point = at(e)
    const box = boxTo(point)
    start.current = null
    setDrawing(null)
    if (!box) return
    if (box.width >= MIN_SIDE && box.height >= MIN_SIDE) setBoxes((all) => [...all, box])
    else if (box.width < MIN_SIDE && box.height < MIN_SIDE) setBoxes((all) => all.filter((b) => !covers(b, point)))
  }

  const done = async () => {
    setSaving(true)
    try {
      const output = document.createElement('canvas')
      output.width = source.width
      output.height = source.height
      paint(output, boxes)
      const keep = allowReveal && reveal && boxes.length > 0
      onDone(
        keep
          ? { image: await encodeCanvas(output, PAIR_BYTES), original: await encodeCanvas(source, PAIR_BYTES) }
          : { image: await encodeCanvas(output), original: null },
      )
    } catch (error) {
      message.error(errorMessage(error))
      setSaving(false)
    }
  }

  return (
    <Modal
      open
      centered
      width={720}
      title="Xem lại hình trước khi gửi"
      mask={{ closable: false }}
      onCancel={onCancel}
      cancelText="Bỏ hình này"
      okText="Đã kiểm tra, dùng hình này"
      confirmLoading={saving}
      okButtonProps={{ disabled: search === null }}
      onOk={() => void done()}
    >
      <Typography.Paragraph>
        Kéo trên hình để che kín <strong>tên, ngày sinh, mã, số giấy tờ, mã vạch, khuôn mặt</strong> của người bệnh.
      </Typography.Paragraph>
      <Alert
        style={{ marginBottom: 12 }}
        showIcon
        type={search ? 'warning' : 'info'}
        role="status"
        title={
          search === null
            ? 'Máy đang tìm chỗ cần che, có thể mất tới 25 giây. Trong lúc chờ, bạn vẫn che bằng tay được.'
            : `${
                !search.complete
                  ? 'Máy chưa tìm xong.'
                  : search.count > 0
                    ? `Máy đã che sẵn ${search.count} chỗ.`
                    : 'Máy không nhận ra chỗ nào.'
              } Máy có thể bỏ sót, nhất là chữ viết tay, khuôn mặt, mã vạch: xem kỹ cả hình và che thêm.`
        }
      />
      <div className="chat-mask">
        <canvas
          ref={setCanvas}
          width={source.width}
          height={source.height}
          aria-label="Hình sắp gửi, kéo để che"
          onPointerDown={(e) => {
            if (e.button !== 0 || !e.isPrimary) return
            e.currentTarget.setPointerCapture?.(e.pointerId)
            start.current = at(e)
          }}
          onPointerMove={(e) => {
            if (start.current && e.isPrimary) setDrawing(boxTo(at(e)))
          }}
          onPointerUp={finish}
          onPointerCancel={() => {
            start.current = null
            setDrawing(null)
          }}
        />
      </div>
      <Flex gap={8} align="center" wrap style={{ marginTop: 12 }}>
        <Button icon={<UndoOutlined />} disabled={boxes.length === 0} onClick={() => setBoxes((all) => all.slice(0, -1))}>
          Bỏ chỗ che vừa vẽ
        </Button>
        <Button disabled={boxes.length === 0} onClick={() => setBoxes([])}>
          Bỏ che hết
        </Button>
        <Typography.Text type="secondary">Đã che {boxes.length} chỗ. Chạm vào chỗ đã che để bỏ che chỗ đó.</Typography.Text>
      </Flex>
      {allowReveal && boxes.length > 0 && (
        <Radio.Group
          vertical
          aria-label="Phần đã che"
          style={{ marginTop: 12 }}
          value={reveal}
          onChange={(e) => setReveal(e.target.value as boolean)}
          options={[
            { value: false, label: 'Che hẳn: không ai mở lại được' },
            { value: true, label: 'Che, cho mở xem: người trong cuộc trò chuyện nhập mật khẩu của họ thì xem được, trong 7 ngày. Hình gốc được lưu mã hóa trên máy chủ.' },
          ]}
        />
      )}
    </Modal>
  )
}
