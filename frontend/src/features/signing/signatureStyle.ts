import type { CSSProperties } from 'react'
import { signatureFrameImageUrl, type SignatureFrame } from '../../api/branding'

/** Mực xanh dương như bút bi, trùng màu in trên PDF (SignatureImage.InkColor ở máy chủ). */
export const SIGNATURE_INK = '#1d4ed8'

/** Tỉ lệ (rộng : cao) của khung ký mà độ dày nét lấy làm chuẩn. */
const STROKE_BOX_RATIO = 5 / 2

/**
 * Độ dày nét (điểm ảnh CSS): tối thiểu 5 (gấp đôi nét cũ 2,5), to dần theo bề rộng khung (1/120) để chữ ký cân đối với khung
 * trên mọi màn hình, từ điện thoại tới kiosk 32 inch; khi in, nét có độ đậm như nhau dù ký trên máy nào. Khung ký không có ảnh
 * khung của bệnh viện thì truyền cả `frameHeight`: bề rộng tính là bề rộng của khung 5:2 lớn nhất nằm trong khung ký, nên khung
 * ngang hơn 5:2 (khung 3:1 trên máy tính; khung bị giới hạn chiều cao ở kiosk màn hình ngang có điểm chỉ và trong hộp ký của nhân
 * viên) có nét như khung 5:2 cùng chiều cao, không đậm hơn chỉ vì khung rộng. Khung có ảnh luôn giữ tỉ lệ ảnh nên tính theo bề
 * rộng.
 */
export function strokeWidth(frameWidth: number, frameHeight?: number): number {
  const width = frameHeight === undefined ? frameWidth : Math.min(frameWidth, frameHeight * STROKE_BOX_RATIO)
  return Math.max(5, width / 120)
}

/** Khung không cao quá nửa màn hình, để còn chỗ cho nút bấm và nội dung khác trong hộp ký. */
const MAX_FRAME_HEIGHT = '50vh'

/**
 * Kiểu dáng chung của ảnh khung chữ ký: giữ đúng tỉ lệ ảnh, ảnh phủ kín khung. Dùng cho khung vẽ chữ ký và khung hiện chữ ký
 * mẫu, để chữ ký luôn nằm trong thiết kế của bệnh viện. `maxHeight`: chiều cao tối đa của khung (mặc định nửa màn hình).
 */
export function frameStyle(frame: SignatureFrame, maxHeight: string = MAX_FRAME_HEIGHT): CSSProperties {
  return {
    width: '100%',
    maxWidth: `calc(${maxHeight} * ${frame.width / frame.height})`,
    marginInline: 'auto',
    aspectRatio: `${frame.width} / ${frame.height}`,
    backgroundColor: '#ffffff',
    backgroundImage: `url("${signatureFrameImageUrl(frame)}")`,
    backgroundSize: '100% 100%',
    backgroundRepeat: 'no-repeat',
    border: '1px solid #e2e8f0',
    borderRadius: 8,
  }
}
