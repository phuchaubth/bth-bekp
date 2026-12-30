import { lazy, Suspense, useContext, useEffect, useRef, useState } from 'react'
import type { Gender } from '../../api/patients'
import { ApiError } from '../../api/http'
import { kioskApi, type KioskConfig, type KioskIdentity, type KioskIdentityRequest } from '../../api/kiosk'
import { useCameraChoice } from '../patients/cameraChoice'
import { cameraBlocked, cameraErrorName, canUseCamera, hasCamera } from '../patients/cameraSupport'
import { citizenIdMismatch, genderOf, isValidCitizenId } from '../patients/cccd'
import { isUnreliableName, parseCccdQr } from '../patients/cccdQrParser'
import {
  birthDateError,
  dateDigitsToIso,
  DATE_DIGITS,
  displayDate,
  formatDateDigits,
  formatTypedDate,
  TYPED_DATE_PLACEHOLDER,
} from './kioskDates'
import { closeDeviceKeyboard, isEnterKey, PRIVATE_INPUT, useDeviceKeyboard, useTypedDate } from './kioskKeyboard'
import { NumberPad, TextKeyboard } from './KioskKeyboards'
import { KioskFooter } from './KioskLayout'
import { useKioskPhoto } from './kioskPhoto'
import { abortWith, kioskErrorMessage, KioskVisitContext } from './kioskSession'
import { tidyText } from './vietnameseInput'

export type IdentifyMethod = 'scan' | 'lookup' | 'manual'

const PHONE_PATTERN = /^(0|\+84)[0-9]{9,10}$/
/** Số điện thoại dài nhất PHONE_PATTERN nhận: +84 và 10 chữ số (bàn phím điện thoại của máy gõ được dấu +). */
const PHONE_MAX_LENGTH = 13
const NAME_MAX_LENGTH = 200
const ADDRESS_MAX_LENGTH = 500
const genderLabels: Record<Gender, string> = { Male: 'Nam', Female: 'Nữ' }

/** Nhóm 4 chữ số cho dễ đọc: 0790 7000 0123. */
const groupDigits = (value: string) => value.replace(/(\d{4})(?=\d)/g, '$1 ')

/** Mã y tế ở bệnh viện chỉ gồm chữ số: trên kiosk chỉ nhập được số, tối đa bằng độ dài mã của hồ sơ người bệnh. */
const PATIENT_CODE_MAX_LENGTH = 50

/** Máy quét chưa đọc được chữ có dấu và bệnh viện chưa có hồ sơ: không lập hồ sơ mới bằng họ tên hỏng. */
const UNREADABLE_NAME =
  'Máy chưa đọc đúng họ tên có dấu trên thẻ. Mời ông/bà quay lại, chọn "Nhập thông tin", hoặc đến quầy tiếp đón.'

/** Thư viện đọc mã QR bằng camera khá nặng: chỉ tải khi kiosk có camera. */
const QrCameraView = lazy(() => import('../patients/QrCameraView'))

/** Camera của kiosk: đang dò, đang mở, đang chạy, không có (chỉ dùng máy quét) hoặc không mở được (kèm lý do). */
const PHOTO_NOT_FOUND =
  'Chưa đọc được mã QR trong ảnh. Ông/bà đưa mã QR vào giữa khung vuông, gần camera hơn một chút, giữ yên rồi chụp lại.'

type KioskCamera = { state: 'checking' | 'starting' | 'on' | 'none' } | { state: 'failed'; reason: string }

/** Lý do ngắn khi camera kiosk không mở được, để bộ phận CNTT biết cần chỉnh gì; người bệnh dùng máy quét. */
function kioskCameraReason(error: unknown): string {
  switch (cameraErrorName(error)) {
    case 'NotAllowedError':
    case 'SecurityError':
      return 'trình duyệt chưa cho phép dùng camera'
    case 'NotFoundError':
    case 'OverconstrainedError':
      return 'không tìm thấy camera'
    case 'NotReadableError':
      return 'camera đang bị ứng dụng khác dùng'
    default:
      return 'không mở được camera'
  }
}

/** Gọi nhận diện, quản lý trạng thái đang gửi và lỗi cho từng màn hình. */
function useIdentify(onIdentified: (request: KioskIdentityRequest, identity: KioskIdentity) => void) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // Quyết định 129: kiosk về trang đầu cho người sau (hay nhân viên đăng xuất máy) thì hủy ngay yêu cầu đang chạy (theo tín hiệu của
  // lượt người bệnh) và bỏ kết quả của nó; màn hình đóng lại cũng hủy. Kết quả tới muộn không được hiện thông tin của người trước.
  const pending = useRef<AbortController | null>(null)
  useEffect(() => () => pending.current?.abort(), [])
  const visitSignal = useContext(KioskVisitContext)
  /** `refuse`: lý do không dùng được kết quả nhận diện (hiện cho người bệnh), hoặc null nếu dùng được. */
  const identify = async (request: KioskIdentityRequest, refuse?: (identity: KioskIdentity) => string | null) => {
    if (busy) {
      return
    }
    const controller = new AbortController()
    pending.current = controller
    const unlink = abortWith(controller, visitSignal())
    setBusy(true)
    setError(null)
    try {
      const identity = await kioskApi.identify(request, controller.signal)
      if (controller.signal.aborted) {
        return
      }
      const reason = refuse?.(identity) ?? null
      if (reason) {
        setError(reason)
        setBusy(false)
        return
      }
      onIdentified(request, identity)
    } catch (failure) {
      if (controller.signal.aborted) {
        return
      }
      setError(kioskErrorMessage(failure))
      setBusy(false)
    } finally {
      unlink()
    }
  }
  return { busy, error, setError, identify }
}

/** Màn hình đầu: chọn cách lấy thông tin. */
export function StartScreen({ config, onChoose }: { config: KioskConfig; onChoose: (method: IdentifyMethod) => void }) {
  return (
    <main className="kiosk-main">
      <div className="kiosk-welcome">
        <h1>
          Xin chào!
          <br />
          Ông/bà tự làm phiếu tại đây
        </h1>
        <p className="kiosk-lead">Chỉ 3 bước đơn giản.</p>
      </div>
      <ol className="kiosk-steps-intro" aria-label="Các bước sẽ làm">
        <li>
          <b aria-hidden="true">1</b>
          <strong>Nhận diện</strong>Quét CCCD hoặc nhập mã
        </li>
        <li>
          <b aria-hidden="true">2</b>
          <strong>Trả lời</strong>Chạm để chọn câu trả lời
        </li>
        <li>
          <b aria-hidden="true">3</b>
          <strong>Ký tên</strong>Ký một lần cho tất cả phiếu
        </li>
      </ol>

      {config.ready ? (
        <div className="kiosk-methods kiosk-bottom">
          <h2>Chọn cách lấy thông tin</h2>
          <button type="button" className="kiosk-method featured" onClick={() => onChoose('scan')}>
            <span className="badge">Nhanh nhất</span>
            <svg viewBox="0 0 24 24" fill="none" stroke="#ffffff" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <rect x="3" y="3" width="7" height="7" rx="1" />
              <rect x="14" y="3" width="7" height="7" rx="1" />
              <rect x="3" y="14" width="7" height="7" rx="1" />
              <path d="M14 14h3v3h-3zM20 14v.01M14 20h.01M17 20h3v-3" />
            </svg>
            <span>
              <strong>Quét CCCD</strong>
              <span>Đưa mã QR trên thẻ căn cước vào máy quét. Thông tin được điền sẵn.</span>
            </span>
          </button>
          <button type="button" className="kiosk-method" onClick={() => onChoose('lookup')}>
            <svg viewBox="0 0 24 24" fill="none" stroke="#0d7c74" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <rect x="3" y="4" width="18" height="16" rx="2" />
              <path d="M7 9h.01M11 9h.01M15 9h.01M7 13h.01M11 13h.01M15 13h.01M7 17h10" />
            </svg>
            <span>
              <strong>Nhập mã y tế hoặc số CCCD</strong>
              <span>Lấy thông tin ông/bà đã có ở bệnh viện. Cần nhập thêm ngày sinh để xác nhận.</span>
            </span>
          </button>
          <button type="button" className="kiosk-method" onClick={() => onChoose('manual')}>
            <svg viewBox="0 0 24 24" fill="none" stroke="#0d7c74" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <path d="M4 20h4L19 9l-4-4L4 16v4z" />
              <path d="M13 7l4 4" />
            </svg>
            <span>
              <strong>Nhập thông tin</strong>
              <span>Khi ông/bà không mang CCCD hoặc chưa có mã y tế.</span>
            </span>
          </button>
        </div>
      ) : (
        <div className="kiosk-error kiosk-bottom">Kiosk chưa có phiếu nào để làm. Mời ông/bà đến quầy tiếp đón.</div>
      )}

      <div className="kiosk-help">
        <strong>Cần hỗ trợ? Mời ông/bà đến quầy tiếp đón.</strong>
        <span>Thông tin của ông/bà được bảo mật và tự xóa khỏi màn hình khi xong.</span>
      </div>
    </main>
  )
}

/**
 * Quét mã QR trên CCCD. Máy quét gắn dưới màn hình gõ nội dung như bàn phím rồi nhấn Enter vào một ô ẩn luôn giữ con trỏ.
 * Kiosk có camera thì hiện thêm khung hình camera và đọc mã từ camera; máy quét vẫn dùng được cùng lúc. Không có camera,
 * trình duyệt chặn camera, hoặc camera không mở được thì chỉ dùng máy quét. Chỉ đọc chữ trong mã QR, không lưu ảnh thẻ.
 * Kiosk là máy tính bảng (có camera trước và sau) thì dùng camera nhân viên đã chọn trong hộp dành cho nhân viên (quyết định
 * 123); người bệnh không đổi camera.
 */
export function ScanScreen({
  onIdentified,
  onBack,
  photoAfterSeconds,
  paused = false,
}: {
  /** Quét chưa được sau số giây này thì hiện nút chụp ảnh mã QR (cấu hình kiosk, quyết định 108). */
  photoAfterSeconds?: number
  onIdentified: (request: KioskIdentityRequest, identity: KioskIdentity) => void
  onBack: () => void
  /**
   * Hộp dành cho nhân viên đang mở (quyết định 123): ô nhận mã của máy quét không giành con trỏ khỏi hộp (hộp cũng giữ
   * con trỏ bàn phím, hai bên giành nhau liên tục), đóng hộp thì ô lấy lại con trỏ để máy quét dùng ngay.
   */
  paused?: boolean
}) {
  const input = useRef<HTMLInputElement>(null)
  const [raw, setRaw] = useState('')
  const [camera, setCamera] = useState<KioskCamera>(() => ({ state: canUseCamera() ? 'checking' : 'none' }))
  const { busy, error, setError, identify } = useIdentify(onIdentified)
  const cameraChoice = useCameraChoice('kiosk')
  const pausedRef = useRef(paused)
  const refocus = () =>
    window.setTimeout(() => {
      if (!pausedRef.current) {
        input.current?.focus()
      }
    }, 0)
  const cameraShown = camera.state === 'checking' || camera.state === 'starting' || camera.state === 'on'

  useEffect(() => {
    pausedRef.current = paused
    if (!paused) {
      input.current?.focus()
    }
  }, [paused])

  useEffect(() => {
    if (!canUseCamera()) {
      return undefined
    }
    // Dò camera không hỏi quyền; chỉ bật camera (có thể hỏi quyền lần đầu) khi máy có camera. Trình duyệt của kiosk
    // chặn camera (bệnh viện chủ ý chỉ dùng máy quét dù máy có webcam) thì dùng máy quét như không có camera.
    let active = true
    void Promise.all([hasCamera(), cameraBlocked()]).then(([found, blocked]) => {
      if (active) {
        setCamera({ state: found && !blocked ? 'starting' : 'none' })
      }
    })
    return () => {
      active = false
    }
  }, [])

  const photo = useKioskPhoto({
    cameraOn: camera.state === 'on',
    afterSeconds: photoAfterSeconds,
    onText: (text) => submit(text, 'camera'),
    onNotFound: () => setError(PHOTO_NOT_FOUND),
  })

  const submit = (text: string, source: 'scanner' | 'camera') => {
    // Camera đọc liên tục: bỏ qua mã đọc được trong lúc đang lấy thông tin.
    if (busy) {
      return
    }
    const parsed = parseCccdQr(text)
    if (!parsed.ok) {
      setError(
        source === 'camera'
          ? 'Chưa đọc được mã QR trên thẻ căn cước. Ông/bà lật thẻ, đưa mã QR vào khung vuông và giữ yên 1–2 giây.'
          : 'Chưa đọc được mã QR trên thẻ. Ông/bà lật thẻ, đưa mã QR lại gần đèn đỏ và giữ yên 1–2 giây.',
      )
      return
    }
    const { card } = parsed
    // Máy quét chưa đọc được tiếng Việt thì họ tên trên thẻ bị hỏng: chỉ dùng tiếp khi bệnh viện đã có hồ sơ (họ tên lấy từ hồ
    // sơ), không lập hồ sơ mới bằng họ tên hỏng.
    const refuse = isUnreliableName(card.fullName)
      ? (identity: KioskIdentity) => (identity.foundRecord ? null : UNREADABLE_NAME)
      : undefined
    void identify({
      method: 'CitizenIdCard',
      dateOfBirth: card.dateOfBirth,
      citizenId: card.citizenId,
      card: {
        fullName: card.fullName,
        gender: card.gender,
        permanentAddress: card.permanentAddress || null,
        issueDate: card.issueDate,
        oldIdNumber: card.oldIdNumber,
      },
    }, refuse)
  }

  return (
    <>
      <main className="kiosk-main" onPointerDown={refocus}>
        <h1>{cameraShown ? 'Đưa mã QR trên thẻ căn cước vào trước camera' : 'Đưa mã QR trên thẻ căn cước vào máy quét'}</h1>
        {cameraShown ? (
          <div className="kiosk-camera">
            {camera.state !== 'checking' && (
              <Suspense fallback={null}>
                <QrCameraView
                  facingMode="user"
                  deviceId={cameraChoice.deviceId}
                  onStarted={(track, video) => {
                    photo.attach(track, video)
                    setCamera({ state: 'on' })
                    cameraChoice.started(track)
                  }}
                  onError={(failure) => {
                    // Camera nhân viên đã chọn không mở được: mở camera mặc định của kiosk, không báo lỗi.
                    if (!cameraChoice.fallBack(failure)) {
                      setCamera({ state: 'failed', reason: kioskCameraReason(failure) })
                    }
                  }}
                  onDetected={(text) => submit(text, 'camera')}
                />
              </Suspense>
            )}
            <span className="kiosk-camera-target" aria-hidden="true" />
            {typeof photo.phase === 'number' && (
              <div className="kiosk-photo-countdown" role="status" aria-live="assertive">
                <span>{photo.phase}</span>
                Giữ yên thẻ trước camera
              </div>
            )}
          </div>
        ) : (
          <div className="kiosk-illustration">
            <svg viewBox="0 0 640 560" role="img" aria-label="Hình minh họa: đưa mã QR trên thẻ vào máy quét bên dưới màn hình">
              <rect x="80" y="24" width="420" height="260" rx="22" fill="#e2f3f1" stroke="#0d7c74" strokeWidth="4" />
              <rect x="112" y="60" width="100" height="130" rx="8" fill="#ffffff" stroke="#9fc3c0" strokeWidth="3" />
              <rect x="236" y="70" width="190" height="14" rx="7" fill="#9fc3c0" />
              <rect x="236" y="102" width="150" height="14" rx="7" fill="#9fc3c0" />
              <rect x="236" y="134" width="170" height="14" rx="7" fill="#9fc3c0" />
              <rect x="396" y="180" width="84" height="84" rx="8" fill="#ffffff" stroke="#0d7c74" strokeWidth="4" />
              <path d="M408 192h22v22h-22zM446 192h22v22h-22zM408 230h22v22h-22zM446 230h9v9h-9zM459 243h9v9h-9z" fill="#0d7c74" />
              <path d="M438 282 V 388" fill="none" stroke="#0d7c74" strokeWidth="6" strokeLinecap="round" strokeDasharray="4 16" />
              <path d="M414 372 l24 26 24 -26" fill="none" stroke="#0d7c74" strokeWidth="6" strokeLinecap="round" strokeLinejoin="round" />
              <rect x="308" y="416" width="260" height="120" rx="18" fill="#16302e" />
              <rect x="338" y="436" width="200" height="14" rx="7" fill="#d9534f" />
              <text x="438" y="504" textAnchor="middle" fontSize="24" fill="#ffffff">
                Máy quét
              </text>
              <text x="284" y="484" textAnchor="end" fontSize="22" fill="#5b7472">
                Bên dưới màn hình
              </text>
            </svg>
          </div>
        )}
        {cameraShown ? (
          <ol className="kiosk-list">
            <li>Lật thẻ sang mặt có mã QR.</li>
            <li>Đưa mã QR vào khung vuông trên màn hình, cách camera khoảng một gang tay, giữ yên 1–2 giây.</li>
            <li>Đọc xong, máy tự chuyển sang bước sau.</li>
          </ol>
        ) : (
          <ol className="kiosk-list">
            <li>Lật thẻ sang mặt có mã QR.</li>
            <li>Đưa mã QR lại gần đèn đỏ của máy quét, giữ yên 1–2 giây.</li>
            <li>Nghe tiếng “bíp” là đã đọc xong, máy tự chuyển sang bước sau.</li>
          </ol>
        )}
        {error ? (
          <div className="kiosk-error" role="alert">
            {error}
          </div>
        ) : (
          <div className="kiosk-status" role="status">
            {busy ? 'Đang lấy thông tin…' : camera.state === 'on' || !cameraShown ? 'Đang chờ quét thẻ…' : 'Đang mở camera…'}
          </div>
        )}
        {photo.offered && (
          <button
            type="button"
            className="kiosk-photo-link"
            disabled={busy || photo.phase !== 'idle'}
            onClick={() => {
              setError(null)
              photo.start()
            }}
          >
            {photo.phase === 'reading' ? 'Đang đọc ảnh…' : 'Quét mãi chưa được? Chạm để chụp ảnh mã QR'}
          </button>
        )}
        {camera.state === 'failed' && (
          <p className="kiosk-hint">Camera của kiosk chưa dùng được ({camera.reason}). Mời ông/bà dùng máy quét bên dưới màn hình.</p>
        )}
        <p className="kiosk-hint">
          {cameraShown
            ? 'Hình từ camera chỉ dùng để đọc mã QR ngay trên máy, không lưu và không gửi đi.'
            : 'Máy chỉ đọc chữ trong mã QR để điền phiếu, không chụp hay lưu ảnh thẻ.'}
        </p>
        <input
          ref={input}
          className="kiosk-hidden-input"
          aria-label="Mã QR trên CCCD (máy quét tự nhập)"
          inputMode="none"
          autoComplete="off"
          spellCheck={false}
          value={raw}
          disabled={busy}
          onChange={(e) => setRaw(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter') {
              e.preventDefault()
              const text = raw
              setRaw('')
              submit(text, 'scanner')
            }
          }}
          onBlur={refocus}
        />
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onBack}>
          Quay lại
        </button>
      </KioskFooter>
    </>
  )
}

/** Nhập mã y tế hoặc số CCCD (cả hai chỉ gồm chữ số, bàn phím số), kèm ngày sinh để đối chiếu (bắt buộc khớp hồ sơ). */
export function LookupScreen({
  onIdentified,
  onBack,
}: {
  onIdentified: (request: KioskIdentityRequest, identity: KioskIdentity) => void
  onBack: () => void
}) {
  const device = useDeviceKeyboard()
  const [kind, setKind] = useState<'patientCode' | 'citizenId'>('citizenId')
  const [code, setCode] = useState('')
  const [dob, setDob] = useState('')
  const [active, setActive] = useState<'code' | 'dob'>('code')
  const { busy, error, setError, identify } = useIdentify(onIdentified)
  const maxCodeLength = kind === 'citizenId' ? 12 : PATIENT_CODE_MAX_LENGTH
  const codeInput = useRef<HTMLInputElement>(null)
  const dobInput = useRef<HTMLInputElement>(null)
  const typedDob = useTypedDate(dobInput, dob, setDob)

  const switchKind = (next: 'patientCode' | 'citizenId') => {
    setKind(next)
    setCode('')
    setActive('code')
    setError(null)
    // Bàn phím của máy: chạm chọn loại mã thì mở bàn phím ở ô mã luôn.
    if (device) {
      codeInput.current?.focus()
    }
  }

  const submit = () => {
    // Bàn phím của máy che nửa dưới màn hình: đóng lại để người bệnh thấy lỗi, nút đang lấy thông tin.
    if (device) {
      closeDeviceKeyboard()
    }
    const value = code.trim()
    if (!value) {
      setError(kind === 'citizenId' ? 'Vui lòng nhập số CCCD.' : 'Vui lòng nhập mã y tế.')
      setActive('code')
      return
    }
    if (kind === 'citizenId' && !isValidCitizenId(value)) {
      setError('Số CCCD phải gồm 12 chữ số.')
      setActive('code')
      return
    }
    const dobError = birthDateError(dob)
    if (dobError) {
      setError(dobError)
      setActive('dob')
      return
    }
    void identify({
      method: 'LookupCode',
      dateOfBirth: dateDigitsToIso(dob)!,
      patientCode: kind === 'patientCode' ? value : null,
      citizenId: kind === 'citizenId' ? value : null,
    })
  }

  const codeLabel = kind === 'citizenId' ? 'Số CCCD (12 chữ số)' : 'Mã y tế'
  return (
    <>
      <main className="kiosk-main">
        <h1>Nhập mã y tế hoặc số CCCD</h1>
        <div className="kiosk-segmented" role="radiogroup" aria-label="Loại mã">
          <button type="button" role="radio" aria-checked={kind === 'patientCode'} onClick={() => switchKind('patientCode')}>
            {kind === 'patientCode' ? '✓ ' : ''}Mã y tế
          </button>
          <button type="button" role="radio" aria-checked={kind === 'citizenId'} onClick={() => switchKind('citizenId')}>
            {kind === 'citizenId' ? '✓ ' : ''}Số CCCD
          </button>
        </div>
        <div className="kiosk-field">
          <label htmlFor="kiosk-code">{codeLabel}</label>
          {/* Bàn phím của máy: ô giữ đúng các chữ số đã gõ (không chèn dấu cách nhóm số), để con trỏ không nhảy khi sửa. */}
          <input
            id="kiosk-code"
            ref={codeInput}
            className={`kiosk-input large${active === 'code' ? ' active' : ''}`}
            inputMode={device ? 'numeric' : 'none'}
            {...PRIVATE_INPUT}
            autoFocus={device}
            enterKeyHint={device ? 'next' : undefined}
            value={kind === 'citizenId' && !device ? groupDigits(code) : code}
            onFocus={() => setActive('code')}
            onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, maxCodeLength))}
            onKeyDown={(e) => {
              if (device && isEnterKey(e)) {
                e.preventDefault()
                dobInput.current?.focus()
              }
            }}
          />
        </div>
        <div className="kiosk-field">
          <label htmlFor="kiosk-dob">Ngày sinh (ngày/tháng/năm)</label>
          <input
            id="kiosk-dob"
            ref={dobInput}
            className={`kiosk-input large${active === 'dob' ? ' active' : ''}`}
            inputMode={device ? 'numeric' : 'none'}
            {...PRIVATE_INPUT}
            enterKeyHint={device ? 'go' : undefined}
            placeholder={device ? TYPED_DATE_PLACEHOLDER : undefined}
            value={device ? formatTypedDate(dob) : formatDateDigits(dob)}
            onFocus={() => setActive('dob')}
            onChange={device ? typedDob : (e) => setDob(e.target.value.replace(/\D/g, '').slice(0, DATE_DIGITS))}
            onKeyDown={(e) => {
              if (device && isEnterKey(e)) {
                e.preventDefault()
                submit()
              }
            }}
          />
          <span className="kiosk-hint">Để bảo vệ thông tin của ông/bà, máy chỉ hiện thông tin khi ngày sinh khớp với hồ sơ.</span>
        </div>
        {error && (
          <div className="kiosk-error" role="alert">
            {error}
          </div>
        )}
        {!device && (
          <div className="kiosk-bottom">
            {active === 'code' ? (
              <NumberPad
                onDigit={(digit) => setCode((value) => (value + digit).slice(0, maxCodeLength))}
                onBackspace={() => setCode((value) => value.slice(0, -1))}
                extraKey={{ label: 'Ô tiếp', onPress: () => setActive('dob') }}
              />
            ) : (
              <NumberPad
                onDigit={(digit) => setDob((value) => (value + digit).slice(0, DATE_DIGITS))}
                onBackspace={() => setDob((value) => value.slice(0, -1))}
                extraKey={{ label: 'Xóa hết', onPress: () => setDob('') }}
              />
            )}
          </div>
        )}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onBack}>
          Quay lại
        </button>
        <button type="button" className="kiosk-btn primary" disabled={busy} onClick={submit}>
          {busy ? 'Đang lấy thông tin…' : 'Lấy thông tin'}
        </button>
      </KioskFooter>
    </>
  )
}

type ManualField = 'citizenId' | 'dob' | 'fullName' | 'phone' | 'address'

const RECORD_NOT_FOUND =
  'Chưa tìm thấy hồ sơ khớp số CCCD và ngày sinh này. Ông/bà kiểm tra lại hai ô trên; đúng rồi thì nhập tiếp các ô bên dưới.'
const RECORD_UNAVAILABLE = 'Máy chưa tra được hồ sơ ở bệnh viện. Mời ông/bà nhập tiếp các ô bên dưới.'

/** Chưa lấy được hồ sơ không chặn người bệnh tự khai: nói cách làm tiếp, trừ khi máy chủ mời đến quầy (tạm khóa, cần nhân viên). */
function recordLookupMessage(error: unknown): string {
  if (error instanceof ApiError && error.code === 'kiosk.lookup_failed') {
    return RECORD_NOT_FOUND
  }
  if (error instanceof ApiError && error.code === 'kiosk.lookup_locked') {
    return `${error.message} Muốn tự khai ngay thì để trống ô Số CCCD.`
  }
  return error instanceof ApiError && error.status > 0 && error.status < 500 && error.code !== 'kiosk.source_unavailable'
    ? error.message
    : RECORD_UNAVAILABLE
}

/**
 * Tự tìm hồ sơ khi đã có đủ số CCCD và ngày sinh (quyết định 192), như màn hình nhập mã: phần mềm này rồi HIS, ngày sinh phải khớp thì
 * mới hiện thông tin. Mỗi cặp số CCCD, ngày sinh chỉ tra một lần; sửa một trong hai ô thì hủy lần tra cũ và tra lại. `known`: cặp đã
 * gửi trước đó (quay lại từ câu hỏi đầu tiên), không tra lại.
 */
function useRecordLookup(
  citizenId: string,
  dateOfBirth: string | null,
  known: string | null,
  onIdentified: (request: KioskIdentityRequest, identity: KioskIdentity) => void,
) {
  const pair = isValidCitizenId(citizenId) && dateOfBirth ? `${citizenId}|${dateOfBirth}` : null
  const wrongYear =
    pair && dateOfBirth ? citizenIdMismatch(citizenId, Number(dateOfBirth.slice(0, 4)), genderOf(citizenId)) : null
  const wanted = wrongYear ? null : pair
  const [result, setResult] = useState<{ pair: string | null; message: string | null }>({ pair: known, message: null })
  const visitSignal = useContext(KioskVisitContext)
  const found = useRef(onIdentified)
  useEffect(() => {
    found.current = onIdentified
  }, [onIdentified])
  const looking = wanted !== null && result.pair !== wanted
  useEffect(() => {
    if (!looking || !wanted) {
      return
    }
    const controller = new AbortController()
    const unlink = abortWith(controller, visitSignal())
    const [code, birth] = wanted.split('|')
    const request: KioskIdentityRequest = { method: 'LookupCode', dateOfBirth: birth, patientCode: null, citizenId: code }
    kioskApi
      .identify(request, controller.signal)
      .then(
        (identity) => {
          if (!controller.signal.aborted) {
            found.current(request, identity)
          }
        },
        (failure: unknown) => {
          if (!controller.signal.aborted) {
            setResult({ pair: wanted, message: recordLookupMessage(failure) })
          }
        },
      )
      .finally(unlink)
    return () => controller.abort()
  }, [looking, wanted, visitSignal])
  return { looking, message: wrongYear ?? (wanted && result.pair === wanted ? result.message : null) }
}

/**
 * Người bệnh nhập thông tin (không có thẻ hay mã y tế). Số CCCD và ngày sinh ở đầu: đủ hai ô thì tự tìm hồ sơ, có thì sang màn hình
 * xác nhận, chưa có thì tự khai các ô còn lại; nhân viên đối chiếu giấy tờ khi xác nhận.
 */
export function ManualScreen({
  initial,
  onIdentified,
  onBack,
}: {
  /** Thông tin đã khai (khi quay lại từ câu hỏi đầu tiên), để không phải nhập lại. */
  initial?: KioskIdentityRequest | null
  onIdentified: (request: KioskIdentityRequest, identity: KioskIdentity) => void
  onBack: () => void
}) {
  const device = useDeviceKeyboard()
  const self = initial?.method === 'SelfReported' ? initial.selfReport : null
  const [fullName, setFullName] = useState(self?.fullName ?? '')
  const [dob, setDob] = useState(self && initial ? initial.dateOfBirth.split('-').reverse().join('') : '')
  const [gender, setGender] = useState<Gender | null>(self?.gender ?? null)
  const [phone, setPhone] = useState(self?.phoneNumber ?? '')
  const [citizenId, setCitizenId] = useState(self ? (initial?.citizenId ?? '') : '')
  const [address, setAddress] = useState(self?.permanentAddress ?? '')
  const [active, setActive] = useState<ManualField>('citizenId')
  const { busy, error, setError, identify } = useIdentify(onIdentified)
  const dobInput = useRef<HTMLInputElement>(null)
  const typedDob = useTypedDate(dobInput, dob, setDob)
  const lookup = useRecordLookup(
    citizenId,
    birthDateError(dob) ? null : dateDigitsToIso(dob),
    self && initial?.citizenId ? `${initial.citizenId}|${initial.dateOfBirth}` : null,
    onIdentified,
  )
  const order: ManualField[] = ['citizenId', 'dob', 'fullName', 'phone', 'address']
  const after = (field: ManualField) => order[Math.min(order.indexOf(field) + 1, order.length - 1)]
  const next = () => setActive(after(active))
  // Bàn phím của máy: họ tên, địa chỉ chuẩn hóa khi xong ô (viết hoa chữ đầu mỗi từ như bàn phím của kiosk).
  const name = device ? tidyText(fullName, true) : fullName.trim()
  const place = device ? tidyText(address, true) : address.trim()

  const submit = () => {
    // Đang tìm hồ sơ theo số CCCD: có hồ sơ thì không cần gửi thông tin tự khai.
    if (lookup.looking) {
      return
    }
    // Bàn phím của máy che nửa dưới màn hình: đóng lại để người bệnh thấy lỗi, nút đang kiểm tra.
    if (device) {
      closeDeviceKeyboard()
    }
    const fail = (message: string, field?: ManualField) => {
      setError(message)
      if (field) setActive(field)
    }
    if (!name) return fail('Vui lòng nhập họ và tên.', 'fullName')
    const dobError = birthDateError(dob)
    if (dobError) return fail(dobError, 'dob')
    if (!gender) return fail('Vui lòng chọn giới tính.')
    if (!PHONE_PATTERN.test(phone)) return fail('Số điện thoại chưa đúng (ví dụ 0912345678).', 'phone')
    const iso = dateDigitsToIso(dob)!
    if (citizenId) {
      const mismatch = citizenIdMismatch(citizenId, Number(iso.slice(0, 4)), gender)
      if (mismatch) return fail(mismatch, 'citizenId')
    }
    if (!place) return fail('Vui lòng nhập địa chỉ thường trú.', 'address')
    void identify({
      method: 'SelfReported',
      dateOfBirth: iso,
      citizenId: citizenId || null,
      selfReport: { fullName: name, gender, phoneNumber: phone, permanentAddress: place },
    })
  }

  const field = (id: ManualField, label: string, value: string, display = value, required = true, wide = false) => {
    const words = id === 'fullName' || id === 'address'
    return (
      <div className={`kiosk-field${wide ? ' wide' : id === 'citizenId' || id === 'dob' ? ' wide-on-phone' : ''}`}>
        <label htmlFor={`kiosk-${id}`}>
          {label} {required ? <span className="kiosk-required">*</span> : <span className="kiosk-hint">(nếu có)</span>}
        </label>
        {/* Bàn phím của máy: chữ cho họ tên, địa chỉ; bàn phím điện thoại cho số điện thoại; bàn phím số cho ngày sinh, CCCD.
            Phím Tiếp của máy sang ô sau; ở ô cuối (địa chỉ) là Xong, như nút Tiếp tục. */}
        <input
          id={`kiosk-${id}`}
          ref={id === 'dob' ? dobInput : undefined}
          className={`kiosk-input${active === id ? ' active' : ''}`}
          inputMode={!device ? 'none' : words ? 'text' : id === 'phone' ? 'tel' : 'numeric'}
          {...PRIVATE_INPUT}
          autoCapitalize={device && words ? 'words' : undefined}
          autoFocus={device && id === 'citizenId'}
          enterKeyHint={device ? (id === 'address' ? 'done' : 'next') : undefined}
          maxLength={device && words ? (id === 'fullName' ? NAME_MAX_LENGTH : ADDRESS_MAX_LENGTH) : undefined}
          placeholder={device && id === 'dob' ? TYPED_DATE_PLACEHOLDER : undefined}
          value={display}
          onFocus={() => setActive(id)}
          onBlur={() => {
            if (device && id === 'fullName') setFullName((text) => tidyText(text, true))
            else if (device && id === 'address') setAddress((text) => tidyText(text, true))
          }}
          onChange={(e) => {
            const text = e.target.value
            if (id === 'fullName') setFullName(text)
            else if (id === 'address') setAddress(text)
            else if (id === 'dob' && device) typedDob(e)
            else if (id === 'dob') setDob(text.replace(/\D/g, '').slice(0, DATE_DIGITS))
            else if (id === 'phone') setPhone(text.replace(/[^\d+]/g, '').slice(0, PHONE_MAX_LENGTH))
            else setCitizenId(text.replace(/\D/g, '').slice(0, 12))
          }}
          onKeyDown={(e) => {
            if (device && isEnterKey(e)) {
              e.preventDefault()
              if (id === 'address') submit()
              else document.getElementById(`kiosk-${after(id)}`)?.focus()
            }
          }}
        />
      </div>
    )
  }

  const digits = (setter: (update: (value: string) => string) => void, max: number) => (
    <NumberPad
      onDigit={(digit) => setter((value) => (value + digit).slice(0, max))}
      onBackspace={() => setter((value) => value.slice(0, -1))}
      extraKey={{ label: 'Ô tiếp', onPress: next }}
    />
  )

  return (
    <>
      <main className="kiosk-main">
        <div>
          <h1>Nhập thông tin của ông/bà</h1>
          <p className="kiosk-hint">
            Nhập số CCCD và ngày sinh trước: bệnh viện đã có hồ sơ thì máy tự lấy thông tin. Ô có dấu{' '}
            <span className="kiosk-required">*</span> là bắt buộc.
          </p>
        </div>
        <div className="kiosk-grid-2">
          {field('citizenId', 'Số CCCD', citizenId, device ? citizenId : groupDigits(citizenId), false)}
          {field('dob', 'Ngày sinh', dob, device ? formatTypedDate(dob) : formatDateDigits(dob))}
          {(lookup.looking || lookup.message) && (
            <p className="kiosk-notice wide" role="status">
              {lookup.looking ? 'Đang tìm hồ sơ của ông/bà…' : lookup.message}
            </p>
          )}
          {field('fullName', 'Họ và tên', fullName, fullName, true, true)}
          <div className="kiosk-field">
            <span className="label" id="kiosk-gender">
              Giới tính <span className="kiosk-required">*</span>
            </span>
            <div className="kiosk-choices" role="radiogroup" aria-labelledby="kiosk-gender">
              {(['Male', 'Female'] as const).map((value) => (
                <button
                  key={value}
                  type="button"
                  role="radio"
                  aria-checked={gender === value}
                  className="kiosk-choice short"
                  onClick={() => setGender(value)}
                >
                  {gender === value ? '✓ ' : ''}
                  {genderLabels[value]}
                </button>
              ))}
            </div>
          </div>
          {field('phone', 'Số điện thoại', phone)}
          {field('address', 'Địa chỉ thường trú', address, address, true, true)}
        </div>
        <p className="kiosk-hint">Nhân viên tiếp đón sẽ đối chiếu lại thông tin khi ông/bà đến quầy.</p>
        {error && (
          <div className="kiosk-error" role="alert">
            {error}
          </div>
        )}
        {!device && (
          <div className="kiosk-bottom">
            {active === 'fullName' || active === 'address' ? (
              <TextKeyboard
                value={active === 'fullName' ? fullName : address}
                onChange={active === 'fullName' ? setFullName : setAddress}
                capitalizeWords
                maxLength={active === 'fullName' ? NAME_MAX_LENGTH : ADDRESS_MAX_LENGTH}
                doneLabel={active === 'address' ? 'Xong' : 'Ô tiếp ›'}
                onDone={active === 'address' ? submit : next}
              />
            ) : active === 'dob' ? (
              digits(setDob, DATE_DIGITS)
            ) : active === 'phone' ? (
              digits(setPhone, 11)
            ) : (
              digits(setCitizenId, 12)
            )}
          </div>
        )}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onBack}>
          Quay lại
        </button>
        <button type="button" className="kiosk-btn primary" disabled={busy || lookup.looking} onClick={submit}>
          {lookup.looking ? 'Đang tìm hồ sơ…' : busy ? 'Đang kiểm tra…' : 'Tiếp tục'}
        </button>
      </KioskFooter>
    </>
  )
}

/** "Đây có phải thông tin của ông/bà?" — thêm số điện thoại nếu hồ sơ chưa có. */
export function ConfirmScreen({
  identity,
  phone,
  onPhoneChange,
  onConfirm,
  onReject,
}: {
  identity: KioskIdentity
  phone: string
  onPhoneChange: (phone: string) => void
  onConfirm: () => void
  onReject: () => void
}) {
  const device = useDeviceKeyboard()
  const [error, setError] = useState<string | null>(null)
  const needsPhone = identity.missingFields.includes('phoneNumber')
  const confirm = () => {
    if (device) {
      closeDeviceKeyboard()
    }
    if (needsPhone && !PHONE_PATTERN.test(phone)) {
      setError('Vui lòng nhập số điện thoại (ví dụ 0912345678).')
      return
    }
    onConfirm()
  }
  return (
    <>
      <main className="kiosk-main">
        <span className="kiosk-badge">
          {identity.foundRecord ? '✓ Đã tìm thấy hồ sơ tại bệnh viện' : 'Thông tin đọc từ thẻ CCCD'}
        </span>
        <h1>Đây có phải thông tin của ông/bà?</h1>
        <section className="kiosk-card kiosk-facts" aria-label="Thông tin người bệnh">
          <div className="wide">
            <span>Họ và tên</span>
            <strong className="name">{identity.fullName.toLocaleUpperCase('vi')}</strong>
          </div>
          <div>
            <span>Ngày sinh</span>
            <strong>{displayDate(identity.dateOfBirth)}</strong>
          </div>
          <div>
            <span>Giới tính</span>
            <strong>{genderLabels[identity.gender]}</strong>
          </div>
          {identity.citizenIdMasked && (
            <div>
              <span>Số CCCD</span>
              <strong>{identity.citizenIdMasked}</strong>
            </div>
          )}
          {identity.patientCode && (
            <div>
              <span>Mã y tế</span>
              <strong>{identity.patientCode}</strong>
            </div>
          )}
          <div className="wide">
            <span>Nơi thường trú</span>
            <strong>{identity.permanentAddress ?? (identity.hasAddressOnFile ? 'Đã có trong hồ sơ' : 'Chưa có')}</strong>
          </div>
        </section>
        {needsPhone && (
          <div className="kiosk-field">
            <label htmlFor="kiosk-phone">
              Số điện thoại để bệnh viện liên hệ <span className="kiosk-required">*</span>
            </label>
            <span className="kiosk-hint">Hồ sơ chưa có số điện thoại, ông/bà nhập giúp.</span>
            {/* Bàn phím của máy: không tự mở (người bệnh đọc thông tin trước); phím Xong của máy chỉ đóng bàn phím, người bệnh
                vẫn tự bấm "Đúng, tiếp tục" để xác nhận là thông tin của mình. */}
            <input
              id="kiosk-phone"
              className="kiosk-input large active"
              inputMode={device ? 'tel' : 'none'}
              {...PRIVATE_INPUT}
              enterKeyHint={device ? 'done' : undefined}
              placeholder="Ví dụ 0912 345 678"
              value={phone}
              onChange={(e) => onPhoneChange(e.target.value.replace(/[^\d+]/g, '').slice(0, PHONE_MAX_LENGTH))}
              onKeyDown={(e) => {
                if (device && isEnterKey(e)) {
                  e.preventDefault()
                  closeDeviceKeyboard()
                }
              }}
            />
          </div>
        )}
        {error && (
          <div className="kiosk-error" role="alert">
            {error}
          </div>
        )}
        {needsPhone && !device && (
          <div className="kiosk-bottom">
            <NumberPad
              onDigit={(digit) => onPhoneChange((phone + digit).slice(0, 11))}
              onBackspace={() => onPhoneChange(phone.slice(0, -1))}
              extraKey={{ label: 'Xóa hết', onPress: () => onPhoneChange('') }}
            />
          </div>
        )}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onReject}>
          Không phải tôi
        </button>
        <button type="button" className="kiosk-btn primary" onClick={confirm}>
          Đúng, tiếp tục
        </button>
      </KioskFooter>
    </>
  )
}
