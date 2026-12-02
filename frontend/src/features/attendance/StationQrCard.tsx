import { useMemo } from 'react'
import { BRAND, SIDEBAR_BG } from '../../app/theme'
import { STATION_CARD, STATION_MARK, stationQrDrawing, stationQrModel } from './stationQr'

const FONT = "'Be Vietnam Pro', system-ui, 'Segoe UI', Arial, sans-serif"

/**
 * Mã QR điểm danh theo mẫu 9 "Khung thẻ" (quyết định 84): khung trắng viền xanh ngọc, dải "ĐIỂM DANH", mã ô bo góc màu xanh đậm,
 * mắt định vị hình lá, logo ở giữa (logo bệnh viện tải lên ở Cấu hình hệ thống; chưa có thì dấu chữ thập đặc của phần mềm,
 * xem `STATION_MARK`) và lời nhắc. Điểm danh họp (quyết định 85b) dùng lại khung này cho mã của cuộc họp và mã cá nhân (đổi lời nhắc).
 */
export function StationQrCard({
  value,
  width,
  logoUrl,
  label,
  heading = 'ĐIỂM DANH',
  footer = 'Quét bằng điện thoại đã đăng ký',
}: {
  value: string
  width: number
  logoUrl: string | null
  label: string
  heading?: string
  footer?: string
}) {
  const drawing = useMemo(() => stationQrDrawing(stationQrModel(value)), [value])
  const { width: w, height: h, qrX, qrY, logo } = drawing
  const radius = 4
  return (
    <svg
      role="img"
      aria-label={label}
      viewBox={`0 0 ${w} ${h}`}
      width={width}
      height={Math.round((width * h) / w)}
      style={{ display: 'block' }}
    >
      <rect x={0.4} y={0.4} width={w - 0.8} height={h - 0.8} rx={radius} fill="#ffffff" stroke={BRAND} strokeWidth={0.8} />
      <path
        d={`M${0.4 + radius} 0.4h${w - 0.8 - 2 * radius}a${radius} ${radius} 0 0 1 ${radius} ${radius}V${STATION_CARD.head - 1}H0.4V${0.4 + radius}a${radius} ${radius} 0 0 1 ${radius} ${-radius}z`}
        fill={BRAND}
      />
      <text
        x={w / 2}
        y={STATION_CARD.head * 0.62}
        textAnchor="middle"
        fontFamily={FONT}
        fontWeight={700}
        fontSize={4.2}
        letterSpacing={0.4}
        fill="#ffffff"
      >
        {heading}
      </text>
      <g transform={`translate(${qrX} ${qrY})`}>
        <path d={drawing.modules} fill={SIDEBAR_BG} />
        <path d={drawing.eyeOuter} fill={SIDEBAR_BG} fillRule="evenodd" />
        <path d={drawing.eyeInner} fill={BRAND} />
        <path d={drawing.plate} fill="#ffffff" />
        {logoUrl ? (
          <image href={logoUrl} x={logo.x} y={logo.y} width={logo.size} height={logo.size} preserveAspectRatio="xMidYMid meet" />
        ) : (
          <svg
            x={logo.x}
            y={logo.y}
            width={logo.size}
            height={logo.size}
            viewBox={`0 0 ${STATION_MARK.size} ${STATION_MARK.size}`}
            aria-hidden="true"
            data-mark="default"
          >
            <rect width={STATION_MARK.size} height={STATION_MARK.size} rx={STATION_MARK.radius} fill={BRAND} />
            {STATION_MARK.arms.map((arm) => (
              <rect key={arm.width} {...arm} rx={STATION_MARK.armRadius} fill="#ffffff" />
            ))}
          </svg>
        )}
      </g>
      <text x={w / 2} y={qrY + drawing.qrSize + STATION_CARD.foot * 0.55} textAnchor="middle" fontFamily={FONT} fontWeight={600} fontSize={3} fill={BRAND}>
        {footer}
      </text>
    </svg>
  )
}
