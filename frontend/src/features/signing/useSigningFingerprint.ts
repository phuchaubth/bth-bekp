import { useCallback, useEffect, useRef, useState } from 'react'
import type { ConsentFormDetail, FingerPosition } from '../../api/consentForms'
import { ApiError } from '../../api/http'
import type { KioskFingerprintSubmit } from '../../api/kiosk'
import { errorMessage } from '../../utils/formErrors'
import { fingerprintFieldError } from '../fingerprint/fingerprintErrors'
import {
  captureFailure,
  captureFingerprint,
  checkFingerprintGate,
  HelperError,
  helperPermissionGranted,
  isWindowsDesktop,
} from '../fingerprint/fingerprintHelper'
import { signingSession, type SigningSession } from './signingSession'

/** Đang ở bước nào của khối ký: ký tay (mặc định), đồng ý lấy dấu vân tay, lấy dấu (quyết định 132). */
export type SigningFingerprintStep = 'sign' | 'consent' | 'capture'

/**
 * Chỗ của nút "Điểm chỉ thay chữ ký" dưới khung ký tay. `none`: không có gì, màn hình ký như khi chưa có điểm chỉ. `hidden`: giữ
 * chỗ, nút ẩn (đang chờ máy đọc trả lời, máy đọc chưa sẵn sàng, hoặc phiên này đã thôi điểm chỉ). `offered`: nút bấm được.
 */
export type SigningFingerprintSlot = 'none' | 'hidden' | 'offered'

/**
 * Máy chủ từ chối điểm chỉ cho phiên ký này: chưa bật (hoặc phiên ký qua mã QR), người ký không phải chính người bệnh, câu đồng ý
 * đã đổi phiên bản. Màn hình ký thôi điểm chỉ tới hết phiên ký, người bệnh ký tay. Câu đồng ý lấy từ lúc mở phiên ký, không tải lại
 * được như ở kiosk, nên câu đã đổi phiên bản cũng về ký tay.
 */
const REFUSED_CODES: readonly string[] = [
  'consent_forms.fingerprint_disabled',
  'consent_forms.fingerprint_patient_only',
  'consent_forms.fingerprint_consent_outdated',
]

/**
 * Điểm chỉ thay chữ ký ở chế độ ký trên máy tính Windows của bệnh viện (quyết định 132), dùng chung cho màn hình ký một phiếu và
 * ký cả bộ. Chỉ mời điểm chỉ khi đủ mọi điều: máy chủ gửi câu đồng ý cùng phiên ký, phiên ký trên máy của bệnh viện (không phải
 * mã QR trên điện thoại của người bệnh), mọi phiếu do chính người bệnh ký, máy là máy tính Windows, trình duyệt đã được phép kết
 * nối chính máy này và chương trình điểm chỉ báo máy đọc sẵn sàng trong 2 giây. Thiếu một trong bốn điều đầu, hoặc trình duyệt
 * chưa được phép, thì không gọi tới 127.0.0.1 và màn hình ký giữ nguyên như cũ.
 *
 * Ảnh vân tay chỉ nằm trong bộ nhớ của màn hình ký (không lưu vào máy, không ghi nhật ký): lấy lại, đổi ngón, "Ký tay thay", gửi
 * không thành công, ký xong hay rời màn hình là xóa.
 */
export function useSigningFingerprint({
  session,
  forms,
  active,
  busy,
  error,
  setError,
  onPadReset,
}: {
  session: SigningSession
  /** Các phiếu của phiên ký: một phiếu, hoặc mọi phiếu của bộ. */
  forms: ConsentFormDetail[]
  /** Màn hình còn ở bước ký (chưa ký xong, phiên ký chưa kết thúc). */
  active: boolean
  /** Đang gửi chữ ký hoặc dấu điểm chỉ. */
  busy: boolean
  error: string | null
  setError: (message: string | null) => void
  /** Khung ký tay đóng lại rồi mở lại (nét đã ký bị bỏ): màn hình ký coi như chưa có nét ký. */
  onPadReset: () => void
}) {
  const consent = session.fingerprint ?? null
  // Xét một lần khi mở màn hình ký: phiên ký, người ký và loại máy không đổi trong lúc ký.
  const [eligible] = useState(
    () =>
      consent !== null &&
      !session.remote &&
      forms.every((form) => form.signerKind === 'Patient' && !form.representative) &&
      isWindowsDesktop(),
  )
  const [mode, setMode] = useState<SigningFingerprintStep>('sign')
  const [stepped, setStepped] = useState(false)
  const [reserved, setReserved] = useState(false)
  const [helperReady, setHelperReady] = useState(false)
  const [off, setOff] = useState(false)
  const [consentVersion, setConsentVersion] = useState<string | null>(null)
  const [finger, setFinger] = useState<FingerPosition>('RightIndex')
  const [picking, setPicking] = useState(false)
  const [mark, setMark] = useState<string | null>(null)
  const [capturing, setCapturing] = useState(false)
  const capture = useRef<AbortController | null>(null)
  const usable = eligible && active && !off

  // Rời màn hình ký: dừng lấy dấu đang chạy (ảnh đang giữ mất theo màn hình).
  useEffect(
    () => () => {
      capture.current?.abort()
      capture.current = null
    },
    [],
  )
  // Kiểm tra một lần khi mở màn hình ký, không chặn khung ký tay. Trình duyệt chưa được phép kết nối chính máy này (máy chưa cài
  // chương trình điểm chỉ) thì dừng ở đó: không gọi tới 127.0.0.1, màn hình giữ như cũ. Được phép thì giữ chỗ cho nút ngay, trước
  // khi chương trình điểm chỉ trả lời (tối đa 2 giây), để nút hiện ra sau mà các nút bên dưới khung ký không dịch chỗ.
  useEffect(() => {
    if (!usable) {
      return
    }
    const controller = new AbortController()
    const check = async () => {
      if (!(await helperPermissionGranted()) || controller.signal.aborted) {
        return
      }
      setReserved(true)
      const gate = await checkFingerprintGate(true, controller.signal)
      if (!controller.signal.aborted && gate.ok) {
        setHelperReady(true)
      }
    }
    check().catch(() => {})
    return () => controller.abort()
  }, [usable])
  // Sang bước khác thì đưa con trỏ (trình đọc màn hình) về tiêu đề của bước.
  const heading = useRef<HTMLElement | null>(null)
  const headingRef = useCallback((element: HTMLElement | null) => {
    heading.current = element
  }, [])
  useEffect(() => {
    if (stepped) {
      heading.current?.focus()
    }
  }, [mode, stepped])
  // Thông báo nằm dưới khung ký, khung lấy dấu: màn hình thấp có thể phải cuộn mới thấy, nên cuộn tới khi có thông báo mới. Chưa
  // dùng tới điểm chỉ thì màn hình ký tay giữ nguyên như cũ, không tự cuộn.
  const errorBox = useRef<HTMLElement | null>(null)
  const errorRef = useCallback((element: HTMLElement | null) => {
    errorBox.current = element
  }, [])
  /** Như `errorRef`, cho thông báo lỗi của khung ký tay (Alert của Ant Design trả về `nativeElement`). */
  const errorAlertRef = useCallback((alert: { nativeElement: HTMLElement } | null) => {
    errorBox.current = alert?.nativeElement ?? null
  }, [])
  useEffect(() => {
    const box = errorBox.current
    if (stepped && error && box && typeof box.scrollIntoView === 'function') {
      box.scrollIntoView({ block: 'nearest' })
    }
  }, [error, stepped])

  /** Có nút "Điểm chỉ thay chữ ký": máy đọc sẵn sàng, phiên này chưa thôi điểm chỉ. */
  const offered = helperReady && usable
  const slot: SigningFingerprintSlot = offered ? 'offered' : reserved ? 'hidden' : 'none'

  const goTo = (next: SigningFingerprintStep) => {
    setStepped(true)
    setMode(next)
  }

  const stopCapture = () => {
    capture.current?.abort()
    capture.current = null
    setCapturing(false)
  }

  /** Thôi điểm chỉ cho tới hết phiên ký này; màn hình ký mở lại trong cùng phiên cũng không mời nữa. */
  const turnOff = () => {
    setOff(true)
    signingSession.dropFingerprint(session.token)
  }

  /** Về khung ký tay: dừng lấy dấu, xóa ảnh vân tay. */
  const handwrite = (message: string | null = null) => {
    stopCapture()
    setMark(null)
    setPicking(false)
    setConsentVersion(null)
    onPadReset()
    setError(message)
    goTo('sign')
  }

  const start = () => {
    if (!offered || busy) {
      return
    }
    // Khung ký tay đóng lại (nét đã ký bị bỏ).
    onPadReset()
    setError(null)
    goTo('consent')
  }

  const agree = () => {
    if (!consent) {
      return
    }
    setConsentVersion(consent.consentVersion)
    setError(null)
    goTo('capture')
  }

  /** Đổi ngón: bỏ ảnh vừa lấy. `close`: chọn xong thì đóng bảng chọn (phím mũi tên đổi ngón mà bảng chọn còn mở). */
  const chooseFinger = (next: FingerPosition, close: boolean) => {
    setFinger(next)
    setMark(null)
    if (close) {
      setPicking(false)
    }
    setError(null)
  }

  const take = async () => {
    if (capture.current || busy) {
      return
    }
    const controller = new AbortController()
    capture.current = controller
    setMark(null)
    setPicking(false)
    setError(null)
    setCapturing(true)
    try {
      const { image } = await captureFingerprint(controller.signal)
      if (!controller.signal.aborted) {
        setMark(image)
      }
    } catch (failure) {
      if (!controller.signal.aborted) {
        const { message, fatal } = captureFailure(failure instanceof HelperError ? failure.code : 'network')
        if (fatal) {
          // Máy đọc hay chương trình điểm chỉ không dùng được: quay về ký tay, không mời điểm chỉ nữa trong phiên ký này.
          turnOff()
          handwrite(message)
        } else {
          setError(message)
        }
      }
    } finally {
      if (capture.current === controller) {
        capture.current = null
        setCapturing(false)
      }
    }
  }

  /** Dấu điểm chỉ để gửi thay ảnh chữ ký tay; null khi không ở bước lấy dấu hoặc chưa có ảnh. */
  const payload = (): KioskFingerprintSubmit | null =>
    mode === 'capture' && mark && consentVersion ? { image: mark, finger, consentVersion } : null

  /**
   * Gửi dấu điểm chỉ không thành công: bỏ ảnh vân tay, muốn gửi lại phải lấy dấu lại. Máy chủ từ chối điểm chỉ cho phiên ký này
   * thì thôi điểm chỉ, về khung ký tay với câu máy chủ báo; lỗi khác (dấu chưa rõ, ảnh không hợp lệ, mất mạng) thì ở lại bước lấy
   * dấu.
   */
  const submitFailed = (failure: unknown) => {
    setMark(null)
    if (failure instanceof ApiError && failure.code !== undefined && REFUSED_CODES.includes(failure.code)) {
      turnOff()
      handwrite(failure.message)
      return
    }
    // Lỗi 400 về ảnh, ngón tay: báo đúng câu của trường thay cho tiêu đề chung “Dữ liệu không hợp lệ.”.
    setError(fingerprintFieldError(failure) ?? errorMessage(failure))
  }

  /** Ký xong, hoặc phiên ký kết thúc: dừng lấy dấu, xóa ảnh vân tay đang giữ. */
  const clear = () => {
    stopCapture()
    setMark(null)
  }

  return {
    slot,
    step: mode,
    /** Người ký đã qua một bước điểm chỉ: từ đó màn hình đưa con trỏ về tiêu đề của bước khi đổi bước. */
    stepped,
    consent,
    finger,
    picking,
    /** Ảnh vừa lấy (PNG Base64); chỉ giữ trong bộ nhớ của màn hình. */
    image: mark,
    capturing,
    headingRef,
    errorRef,
    errorAlertRef,
    start,
    agree,
    handwrite,
    chooseFinger,
    togglePicker: () => setPicking((open) => !open),
    take,
    payload,
    submitFailed,
    clear,
  }
}
