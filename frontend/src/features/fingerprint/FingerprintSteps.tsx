import { Alert, Button, Flex, Typography } from 'antd'
import {
  useEffect,
  useRef,
  useState,
  type ComponentType,
  type CSSProperties,
  type KeyboardEvent,
  type ReactNode,
  type Ref,
} from 'react'
import { fingerLabels, type FingerPosition } from '../../api/consentForms'
import type { KioskFingerprintConfig } from '../../api/kiosk'

/*
 * Các bước điểm chỉ thay chữ ký trên máy Windows có máy đọc vân tay: đồng ý lấy dấu vân tay, rồi lấy dấu. Dùng chung cho trang
 * kiosk (quyết định 130) và màn hình ký trên máy tính của nhân viên (quyết định 132): cùng câu chữ, cùng cách chọn ngón, chỉ khác
 * cách trình bày (`look`). Bước nào cũng có nút "Ký tay thay" để quay về khung ký tay. Trạng thái (ảnh vừa lấy, ngón tay, lời xác
 * nhận) do màn hình ký giữ.
 */

/**
 * Trình bày kiểu kiosk: đúng bố cục và lớp CSS của trang kiosk (kiosk.css). Chân trang (`footer`) do trang kiosk truyền vào, để
 * phần dùng chung không phụ thuộc bố cục của kiosk.
 */
type KioskLook = { look: 'kiosk'; footer: ComponentType<{ children: ReactNode }> }

/** Trình bày kiểu màn hình ký trên máy tính của nhân viên: Ant Design như phần còn lại của màn hình ký, không dùng CSS của kiosk. */
type SigningLook = { look: 'signing' }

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

// Câu chữ dùng chung cho cả hai cách trình bày (kiosk và màn hình ký của nhân viên phải nói cùng một câu).
const HANDWRITE = 'Ký tay thay'
const AGREE = 'Tôi đồng ý'
const CAPTURE = 'Lấy dấu'
const RECAPTURE = 'Lấy lại'
const OTHER_FINGER = 'Dùng ngón khác'
const CHOOSE_FINGER = 'Chọn ngón tay'
const CAPTURE_TITLE = 'Điểm chỉ cho các phiếu'
const PREVIEW_ALT = 'Dấu vân tay vừa lấy'
const PREVIEW_EMPTY = 'Dấu vân tay sẽ hiện ở đây sau khi lấy dấu.'
const WAITING_FOR_FINGER = 'Đang chờ ngón tay… (tối đa 15 giây)'

const submitLabel = (count: number) => (count > 1 ? `Xác nhận bằng điểm chỉ cho cả ${count} phiếu` : 'Xác nhận bằng điểm chỉ')

function PlaceFinger({ fingerName }: { fingerName: string }) {
  return (
    <>
      Đặt <strong>{fingerName}</strong> lên mặt kính của máy đọc vân tay rồi bấm “Lấy dấu”.
    </>
  )
}

function CapturedCaption({ fingerName }: { fingerName: string }) {
  return <>Dấu vân tay đã lấy ({fingerName})</>
}

/** Một phiếu thì PDF không in dòng "Điểm chỉ chung một lần cho …" (ConsentFormService.SignedTogetherAsync), nên chỉ nhắc khi nhiều phiếu. */
function SharedMarkHint({ count }: { count: number }) {
  return (
    <>
      Dấu vân tay này dùng chung cho cả {count} phiếu. Mỗi phiếu in ra đều ghi “Điểm chỉ chung một lần cho {count} phiếu”.
    </>
  )
}

type ConsentStepProps = {
  consent: KioskFingerprintConfig
  headingRef: Ref<HTMLHeadingElement>
  error: string | null
  errorRef: Ref<HTMLDivElement>
  onAgree: () => void
  onHandwrite: () => void
} & (
  | (KioskLook & {
      /** Đang tải lại câu đồng ý mới từ máy chủ: chưa cho đồng ý với câu cũ. */
      reloading: boolean
    })
  | SigningLook
)

/**
 * Đồng ý riêng cho việc lấy dấu vân tay: đọc câu đồng ý rồi chọn "Tôi đồng ý" hoặc "Ký tay thay"; không có gì chọn sẵn. Các đoạn
 * của câu đồng ý đánh số 1, 2, 3… như Phụ lục A của kế hoạch (máy chủ gửi từng đoạn, không kèm số).
 */
export function FingerprintConsentStep(props: ConsentStepProps) {
  return props.look === 'kiosk' ? <KioskConsent {...props} /> : <SigningConsent {...props} />
}

function KioskConsent({
  consent,
  headingRef,
  error,
  errorRef,
  reloading,
  footer: Footer,
  onAgree,
  onHandwrite,
}: Extract<ConsentStepProps, KioskLook>) {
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
      <Footer>
        <button type="button" className="kiosk-btn" onClick={onHandwrite}>
          {HANDWRITE}
        </button>
        <button type="button" className="kiosk-btn primary" disabled={reloading} onClick={onAgree}>
          {AGREE}
        </button>
      </Footer>
    </>
  )
}

const SIGNING_CONSENT_TEXT: CSSProperties = {
  display: 'flex',
  flexDirection: 'column',
  gap: 12,
  margin: 0,
  paddingInlineStart: 28,
  fontSize: 17,
  lineHeight: 1.6,
}

/** Màn hình ký của nhân viên: câu đồng ý lấy từ lúc mở phiên ký (không tải lại được), nên không có vùng báo "đang tải lại". */
function SigningConsent({ consent, headingRef, error, errorRef, onAgree, onHandwrite }: Extract<ConsentStepProps, SigningLook>) {
  return (
    <Flex vertical gap={16}>
      <Typography.Title ref={headingRef} level={4} tabIndex={-1} style={{ margin: 0 }}>
        {consent.consentTitle}
      </Typography.Title>
      <ol style={SIGNING_CONSENT_TEXT}>
        {consent.consentParagraphs.map((paragraph, index) => (
          <li key={index}>{paragraph}</li>
        ))}
      </ol>
      {error && (
        <div ref={errorRef}>
          <Alert type="error" showIcon title={error} />
        </div>
      )}
      <Flex gap={12} wrap justify="flex-end">
        <Button size="large" onClick={onHandwrite}>
          {HANDWRITE}
        </Button>
        <Button type="primary" size="large" onClick={onAgree}>
          {AGREE}
        </Button>
      </Flex>
    </Flex>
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

const SIGNING_PICKER: CSSProperties = { display: 'flex', flexDirection: 'column', gap: 8 }
const SIGNING_PICKER_ROW: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: '72px repeat(5, minmax(0, 1fr))',
  alignItems: 'center',
  gap: 8,
}
const SIGNING_PICKER_OPTION: CSSProperties = { height: 'auto', minHeight: 40, paddingInline: 4, whiteSpace: 'normal' }

/**
 * Chọn một trong 10 ngón tay (mặc định ngón trỏ phải). Chạm (hoặc Space, Enter) vào một ngón là chọn xong (`onChange`). Bàn phím
 * như nhóm nút radio: chỉ ngón đang chọn nằm trong thứ tự Tab; mũi tên, Home, End chuyển sang ngón khác và chọn luôn ngón đó,
 * bảng chọn vẫn mở (`onMove`).
 */
export function FingerPicker({
  look,
  id,
  value,
  disabled,
  onChange,
  onMove,
}: {
  look: 'kiosk' | 'signing'
  id: string
  value: FingerPosition
  disabled: boolean
  onChange: (finger: FingerPosition) => void
  onMove: (finger: FingerPosition) => void
}) {
  const group = useRef<HTMLDivElement>(null)
  const move = (event: KeyboardEvent<HTMLElement>, from: FingerPosition) => {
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
  if (look === 'signing') {
    return (
      <div ref={group} id={id} style={SIGNING_PICKER} role="radiogroup" aria-label={CHOOSE_FINGER}>
        {HANDS.map((hand) => (
          <div key={hand.label} style={SIGNING_PICKER_ROW}>
            <Typography.Text strong aria-hidden="true">
              {hand.label}
            </Typography.Text>
            {hand.fingers.map(({ finger, label }) => (
              <Button
                key={finger}
                role="radio"
                aria-checked={value === finger}
                aria-label={capitalize(fingerLabels[finger])}
                type={value === finger ? 'primary' : 'default'}
                disabled={disabled}
                tabIndex={value === finger ? 0 : -1}
                onKeyDown={(event) => move(event, finger)}
                onClick={() => onChange(finger)}
                style={SIGNING_PICKER_OPTION}
              >
                {`${value === finger ? '✓ ' : ''}${label}`}
              </Button>
            ))}
          </div>
        ))}
      </div>
    )
  }
  return (
    <div ref={group} id={id} className="kiosk-finger-picker" role="radiogroup" aria-label={CHOOSE_FINGER}>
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

const KIOSK_PICKER_ID = 'kiosk-finger-picker'
const SIGNING_PICKER_ID = 'signing-finger-picker'

type CaptureStepProps = {
  count: number
  finger: FingerPosition
  /** Ảnh vừa lấy (PNG Base64); chỉ giữ trong bộ nhớ của màn hình. */
  image: string | null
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
} & (
  | (KioskLook & {
      signerName: string
      statement: string
      /** Ô chọn lời xác nhận, giống màn hình ký tay. */
      statementBlock: ReactNode
      /** Đã có ảnh nhưng mẫu bắt buộc lời xác nhận mà chưa chọn hay nhập. */
      missingStatement: boolean
    })
  | SigningLook
)

/**
 * Lấy dấu: đặt ngón tay lên máy đọc rồi bấm "Lấy dấu", xem lại ảnh (chưa rõ thì "Lấy lại"), chọn lời xác nhận như khi ký tay,
 * rồi xác nhận cho cả bộ phiếu. Trên màn hình ký của nhân viên, ý kiến, câu người ký chọn và lời xác nhận vẫn là các ô của màn
 * hình ký tay; bước này chỉ thay khung ký và nút xác nhận.
 */
export function FingerprintCaptureStep(props: CaptureStepProps) {
  return props.look === 'kiosk' ? <KioskCapture {...props} /> : <SigningCapture {...props} />
}

function KioskCapture({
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
  footer: Footer,
  onCapture,
  onTogglePicker,
  onFinger,
  onHandwrite,
  onSubmit,
}: Extract<CaptureStepProps, KioskLook>) {
  const fingerName = fingerLabels[finger]
  const locked = capturing || saving
  const pickerToggle = useRef<HTMLButtonElement>(null)
  return (
    <>
      <main className="kiosk-main">
        <div>
          <h1 ref={headingRef} tabIndex={-1}>
            {CAPTURE_TITLE}
          </h1>
          <p className="kiosk-lead">
            <PlaceFinger fingerName={fingerName} />
          </p>
        </div>

        {statementBlock}

        <div className="kiosk-signature kiosk-fingerprint kiosk-bottom">
          {statement && <div className="kiosk-statement">{statement}</div>}
          {image ? (
            <figure className="kiosk-fingerprint-preview">
              <img alt={PREVIEW_ALT} src={`data:image/png;base64,${image}`} />
              <figcaption>
                <CapturedCaption fingerName={fingerName} />
              </figcaption>
            </figure>
          ) : (
            <div className="kiosk-fingerprint-empty">{PREVIEW_EMPTY}</div>
          )}
          <div className="kiosk-signer">{signerName}</div>
        </div>
        <div className="kiosk-fingerprint-actions">
          <button type="button" className="kiosk-btn" disabled={locked} onClick={onCapture}>
            {image ? RECAPTURE : CAPTURE}
          </button>
          <button
            ref={pickerToggle}
            type="button"
            className="kiosk-btn"
            aria-expanded={picking}
            aria-controls={picking ? KIOSK_PICKER_ID : undefined}
            disabled={locked}
            onClick={onTogglePicker}
          >
            {OTHER_FINGER}
          </button>
        </div>
        {picking && (
          <FingerPicker
            look="kiosk"
            id={KIOSK_PICKER_ID}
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
          {capturing && <p className="kiosk-status">{WAITING_FOR_FINGER}</p>}
        </div>
        {missingStatement && (
          <p className="kiosk-hint">Còn thiếu lời xác nhận của ông/bà ở trên. Cần giúp nhập chữ, mời ông/bà nhờ nhân viên.</p>
        )}
        {count > 1 && (
          <p className="kiosk-hint">
            <SharedMarkHint count={count} />
          </p>
        )}
        {error && (
          <div ref={errorRef} className="kiosk-error" role="alert">
            {error}
          </div>
        )}
      </main>
      <Footer>
        <button type="button" className="kiosk-btn" disabled={saving} onClick={onHandwrite}>
          {HANDWRITE}
        </button>
        <button type="button" className="kiosk-btn primary" disabled={!ready || locked} onClick={onSubmit}>
          {saving ? 'Đang lưu…' : submitLabel(count)}
        </button>
      </Footer>
    </>
  )
}

// Khung xem lại dấu vân tay trên màn hình ký của nhân viên: cùng kiểu viền với khung ký tay (SignaturePad).
const SIGNING_PREVIEW_BOX: CSSProperties = {
  display: 'grid',
  placeItems: 'center',
  minHeight: 244,
  padding: 12,
  border: '2px dashed #94a3b8',
  borderRadius: 8,
  background: '#ffffff',
  textAlign: 'center',
}
const SIGNING_PREVIEW_FIGURE: CSSProperties = { display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 8, margin: 0 }
const SIGNING_PREVIEW_IMAGE: CSSProperties = { height: 188, width: 'auto', border: '1px solid #d9d9d9', background: '#ffffff' }

/**
 * Các phần của bước lấy dấu nằm thẳng trong khối ký của màn hình ký (thay khung ký tay và nút "Xác nhận chữ ký"): cùng khoảng cách
 * với các ô ở trên. Vùng thông báo "đang chờ ngón tay" giữ sẵn một dòng để các nút bên dưới không dịch chỗ khi chữ hiện ra.
 */
function SigningCapture({
  count,
  finger,
  image,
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
}: Extract<CaptureStepProps, SigningLook>) {
  const fingerName = fingerLabels[finger]
  const locked = capturing || saving
  const pickerToggle = useRef<HTMLButtonElement>(null)
  return (
    <>
      <div>
        <Typography.Title ref={headingRef} level={5} tabIndex={-1} style={{ marginTop: 0 }}>
          {count > 1 ? CAPTURE_TITLE : 'Điểm chỉ cho phiếu này'}
        </Typography.Title>
        <Typography.Text>
          <PlaceFinger fingerName={fingerName} />
        </Typography.Text>
      </div>
      <div style={SIGNING_PREVIEW_BOX}>
        {image ? (
          <figure style={SIGNING_PREVIEW_FIGURE}>
            <img alt={PREVIEW_ALT} src={`data:image/png;base64,${image}`} style={SIGNING_PREVIEW_IMAGE} />
            <figcaption>
              <CapturedCaption fingerName={fingerName} />
            </figcaption>
          </figure>
        ) : (
          <Typography.Text type="secondary">{PREVIEW_EMPTY}</Typography.Text>
        )}
      </div>
      <div>
        <Flex gap={8} wrap>
          <Button size="large" type={image ? 'default' : 'primary'} disabled={locked} onClick={onCapture}>
            {image ? RECAPTURE : CAPTURE}
          </Button>
          <Button
            ref={pickerToggle}
            size="large"
            aria-expanded={picking}
            aria-controls={picking ? SIGNING_PICKER_ID : undefined}
            disabled={locked}
            onClick={onTogglePicker}
          >
            {OTHER_FINGER}
          </Button>
        </Flex>
        <div role="status" aria-live="polite" style={{ minHeight: 24, marginTop: 8 }}>
          {capturing && <Typography.Text type="secondary">{WAITING_FOR_FINGER}</Typography.Text>}
        </div>
      </div>
      {picking && (
        <FingerPicker
          look="signing"
          id={SIGNING_PICKER_ID}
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
      {count > 1 && (
        <Typography.Text type="secondary">
          <SharedMarkHint count={count} />
        </Typography.Text>
      )}
      {error && (
        <div ref={errorRef}>
          <Alert type="error" showIcon title={error} />
        </div>
      )}
      <Flex gap={12} wrap>
        <Button size="large" disabled={saving} onClick={onHandwrite}>
          {HANDWRITE}
        </Button>
        <Button
          type="primary"
          size="large"
          loading={saving}
          disabled={!ready || capturing}
          onClick={onSubmit}
          style={{ flex: '1 1 auto' }}
        >
          {submitLabel(count)}
        </Button>
      </Flex>
    </>
  )
}
