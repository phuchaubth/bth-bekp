import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode, type Ref } from 'react'
import { fingerLabels, type FingerPosition } from '../../api/consentForms'
import type { KioskFingerprintConfig } from '../../api/kiosk'
import { KioskFooter } from './KioskLayout'

/*
 * Các bước điểm chỉ thay chữ ký trên kiosk Windows có máy đọc vân tay (quyết định 130): đồng ý lấy dấu vân tay, rồi lấy dấu.
 * Bước nào cũng có nút "Ký tay thay" để quay về khung ký tay. Trạng thái (ảnh vừa lấy, ngón tay, lời xác nhận) do màn hình ký giữ.
 */

const HANDS: { label: string; fingers: { finger: FingerPosition; label: string }[] }[] = [
  {
    label: 'Tay phải',
    fingers: [
      { finger: 'RightThumb', label: 'Ngón cái' },
      { finger: 'RightIndex', label: 'Ngón trỏ' },
      { finger: 'RightMiddle', label: 'Ngón giữa' },
      { finger: 'RightRing', label: 'Ngón áp út' },
      { finger: 'RightLittle', label: 'Ngón út' },
    ],
  },
  {
    label: 'Tay trái',
    fingers: [
      { finger: 'LeftThumb', label: 'Ngón cái' },
      { finger: 'LeftIndex', label: 'Ngón trỏ' },
      { finger: 'LeftMiddle', label: 'Ngón giữa' },
      { finger: 'LeftRing', label: 'Ngón áp út' },
      { finger: 'LeftLittle', label: 'Ngón út' },
    ],
  },
]

/** Bước đồng ý hiện ra được chừng này (ms) mới đưa chữ vào vùng thông báo: trình đọc màn hình cần thấy vùng còn trống trước. */
const ANNOUNCE_DELAY_MS = 100

/** 10 ngón theo thứ tự trên màn hình (cũng là thứ tự phím mũi tên đi qua). */
const FINGERS = HANDS.flatMap((hand) => hand.fingers.map(({ finger }) => finger))

const capitalize = (text: string) => text.charAt(0).toUpperCase() + text.slice(1)

/**
 * Đồng ý riêng cho việc lấy dấu vân tay: đọc câu đồng ý rồi chọn "Tôi đồng ý" hoặc "Ký tay thay"; không có gì chọn sẵn. Các đoạn
 * của câu đồng ý đánh số 1, 2, 3… như Phụ lục A của kế hoạch (máy chủ gửi từng đoạn, không kèm số).
 */
export function FingerprintConsentStep({
  consent,
  headingRef,
  error,
  errorRef,
  reloading,
  onAgree,
  onHandwrite,
}: {
  consent: KioskFingerprintConfig
  headingRef: Ref<HTMLHeadingElement>
  error: string | null
  errorRef: Ref<HTMLDivElement>
  /** Đang tải lại câu đồng ý mới từ máy chủ: chưa cho đồng ý với câu cũ. */
  reloading: boolean
  onAgree: () => void
  onHandwrite: () => void
}) {
  // Trình đọc màn hình chỉ đọc chữ đưa vào vùng thông báo đã có sẵn trong trang. Câu đồng ý đổi phiên bản thì bước này mở ra đúng
  // lúc bắt đầu tải lại, nên vùng thông báo hiện trống trước, chữ vào sau một nhịp.
  const [announcing, setAnnouncing] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setAnnouncing(true), ANNOUNCE_DELAY_MS)
    return () => clearTimeout(timer)
  }, [])
  return (
    <>
      <main className="kiosk-main">
        <h1 ref={headingRef} tabIndex={-1}>
          {consent.consentTitle}
        </h1>
        <ol className="kiosk-consent-text">
          {consent.consentParagraphs.map((paragraph, index) => (
            <li key={index}>{paragraph}</li>
          ))}
        </ol>
        <div role="status" aria-live="polite">
          {reloading && announcing && <p className="kiosk-status">Đang tải lại nội dung đồng ý…</p>}
        </div>
        {error && (
          <div ref={errorRef} className="kiosk-error" role="alert">
            {error}
          </div>
        )}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onHandwrite}>
          Ký tay thay
        </button>
        <button type="button" className="kiosk-btn primary" disabled={reloading} onClick={onAgree}>
          Tôi đồng ý
        </button>
      </KioskFooter>
    </>
  )
}

/** Ngón kế tiếp theo phím (như nhóm nút radio: mũi tên đi vòng, Home về ngón đầu, End tới ngón cuối); phím khác: null. */
function fingerForKey(key: string, from: FingerPosition): FingerPosition | null {
  const index = FINGERS.indexOf(from)
  switch (key) {
    case 'ArrowRight':
    case 'ArrowDown':
      return FINGERS[(index + 1) % FINGERS.length]
    case 'ArrowLeft':
    case 'ArrowUp':
      return FINGERS[(index - 1 + FINGERS.length) % FINGERS.length]
    case 'Home':
      return FINGERS[0]
    case 'End':
      return FINGERS[FINGERS.length - 1]
    default:
      return null
  }
}

/**
 * Chọn một trong 10 ngón tay (mặc định ngón trỏ phải). Chạm (hoặc Space, Enter) vào một ngón là chọn xong (`onChange`). Bàn phím
 * như nhóm nút radio: chỉ ngón đang chọn nằm trong thứ tự Tab; mũi tên, Home, End chuyển sang ngón khác và chọn luôn ngón đó,
 * bảng chọn vẫn mở (`onMove`).
 */
export function FingerPicker({
  id,
  value,
  disabled,
  onChange,
  onMove,
}: {
  id: string
  value: FingerPosition
  disabled: boolean
  onChange: (finger: FingerPosition) => void
  onMove: (finger: FingerPosition) => void
}) {
  const group = useRef<HTMLDivElement>(null)
  const move = (event: KeyboardEvent<HTMLButtonElement>, from: FingerPosition) => {
    // Phím tắt của trình duyệt (Alt + mũi tên…) giữ nguyên.
    const next = event.altKey || event.ctrlKey || event.metaKey ? null : fingerForKey(event.key, from)
    if (!next) {
      return
    }
    event.preventDefault()
    group.current?.querySelectorAll<HTMLButtonElement>('[role="radio"]')[FINGERS.indexOf(next)]?.focus()
    if (next !== value) {
      onMove(next)
    }
  }
  return (
    <div ref={group} id={id} className="kiosk-finger-picker" role="radiogroup" aria-label="Chọn ngón tay">
      {HANDS.map((hand) => (
        <div key={hand.label} className="kiosk-finger-row">
          <span className="kiosk-finger-hand" aria-hidden="true">
            {hand.label}
          </span>
          {hand.fingers.map(({ finger, label }) => (
            <button
              key={finger}
              type="button"
              role="radio"
              aria-checked={value === finger}
              aria-label={capitalize(fingerLabels[finger])}
              className="kiosk-choice short"
              disabled={disabled}
              tabIndex={value === finger ? 0 : -1}
              onKeyDown={(event) => move(event, finger)}
              onClick={() => onChange(finger)}
            >
              {value === finger ? '✓ ' : ''}
              {label}
            </button>
          ))}
        </div>
      ))}
    </div>
  )
}

const PICKER_ID = 'kiosk-finger-picker'

/**
 * Lấy dấu: đặt ngón tay lên máy đọc rồi bấm "Lấy dấu", xem lại ảnh (chưa rõ thì "Lấy lại"), chọn lời xác nhận như khi ký tay,
 * rồi xác nhận cho cả bộ phiếu.
 */
export function FingerprintCaptureStep({
  count,
  signerName,
  finger,
  image,
  statement,
  statementBlock,
  missingStatement,
  capturing,
  saving,
  ready,
  picking,
  error,
  headingRef,
  errorRef,
  onCapture,
  onTogglePicker,
  onFinger,
  onHandwrite,
  onSubmit,
}: {
  count: number
  signerName: string
  finger: FingerPosition
  /** Ảnh vừa lấy (PNG Base64); chỉ giữ trong bộ nhớ của màn hình. */
  image: string | null
  statement: string
  /** Ô chọn lời xác nhận, giống màn hình ký tay. */
  statementBlock: ReactNode
  /** Đã có ảnh nhưng mẫu bắt buộc lời xác nhận mà chưa chọn hay nhập. */
  missingStatement: boolean
  capturing: boolean
  saving: boolean
  ready: boolean
  picking: boolean
  error: string | null
  headingRef: Ref<HTMLHeadingElement>
  errorRef: Ref<HTMLDivElement>
  onCapture: () => void
  onTogglePicker: () => void
  /** Chọn ngón khác; `close`: chọn xong, đóng bảng chọn (phím mũi tên chọn mà bảng chọn còn mở). */
  onFinger: (finger: FingerPosition, close: boolean) => void
  onHandwrite: () => void
  onSubmit: () => void
}) {
  const fingerName = fingerLabels[finger]
  const locked = capturing || saving
  const pickerToggle = useRef<HTMLButtonElement>(null)
  return (
    <>
      <main className="kiosk-main">
        <div>
          <h1 ref={headingRef} tabIndex={-1}>
            Điểm chỉ cho các phiếu
          </h1>
          <p className="kiosk-lead">
            Đặt <strong>{fingerName}</strong> lên mặt kính của máy đọc vân tay rồi bấm “Lấy dấu”.
          </p>
        </div>

        {statementBlock}

        <div className="kiosk-signature kiosk-fingerprint kiosk-bottom">
          {statement && <div className="kiosk-statement">{statement}</div>}
          {image ? (
            <figure className="kiosk-fingerprint-preview">
              <img alt="Dấu vân tay vừa lấy" src={`data:image/png;base64,${image}`} />
              <figcaption>Dấu vân tay đã lấy ({fingerName})</figcaption>
            </figure>
          ) : (
            <div className="kiosk-fingerprint-empty">Dấu vân tay sẽ hiện ở đây sau khi lấy dấu.</div>
          )}
          <div className="kiosk-signer">{signerName}</div>
        </div>
        <div className="kiosk-fingerprint-actions">
          <button type="button" className="kiosk-btn" disabled={locked} onClick={onCapture}>
            {image ? 'Lấy lại' : 'Lấy dấu'}
          </button>
          <button
            ref={pickerToggle}
            type="button"
            className="kiosk-btn"
            aria-expanded={picking}
            aria-controls={picking ? PICKER_ID : undefined}
            disabled={locked}
            onClick={onTogglePicker}
          >
            Dùng ngón khác
          </button>
        </div>
        {picking && (
          <FingerPicker
            id={PICKER_ID}
            value={finger}
            disabled={locked}
            onMove={(next) => onFinger(next, false)}
            onChange={(next) => {
              onFinger(next, true)
              // Bảng chọn đóng lại: con trỏ về nút "Dùng ngón khác", không rơi ra khỏi trang.
              pickerToggle.current?.focus()
            }}
          />
        )}
        <div role="status" aria-live="polite">
          {capturing && <p className="kiosk-status">Đang chờ ngón tay… (tối đa 15 giây)</p>}
        </div>
        {missingStatement && (
          <p className="kiosk-hint">Còn thiếu lời xác nhận của ông/bà ở trên. Cần giúp nhập chữ, mời ông/bà nhờ nhân viên.</p>
        )}
        {/* Một phiếu thì PDF không in dòng "Điểm chỉ chung một lần cho …" (ConsentFormService.SignedTogetherAsync), nên không nhắc. */}
        {count > 1 && (
          <p className="kiosk-hint">
            Dấu vân tay này dùng chung cho cả {count} phiếu. Mỗi phiếu in ra đều ghi “Điểm chỉ chung một lần cho {count} phiếu”.
          </p>
        )}
        {error && (
          <div ref={errorRef} className="kiosk-error" role="alert">
            {error}
          </div>
        )}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" disabled={saving} onClick={onHandwrite}>
          Ký tay thay
        </button>
        <button type="button" className="kiosk-btn primary" disabled={!ready || locked} onClick={onSubmit}>
          {saving ? 'Đang lưu…' : count > 1 ? `Xác nhận bằng điểm chỉ cho cả ${count} phiếu` : 'Xác nhận bằng điểm chỉ'}
        </button>
      </KioskFooter>
    </>
  )
}
