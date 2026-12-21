import './kiosk.css'
import { Button, Modal, Typography } from 'antd'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { FormLanguage } from '../../api/consentTemplates'
import type { ConsentDecision } from '../../api/consentForms'
import { useKioskConfig, type KioskIdentity, type KioskIdentityRequest, type KioskSubmitResult } from '../../api/kiosk'
import { useAuth } from '../../auth/authContext'
import { helperPermissionGranted, isWindowsDesktop } from '../fingerprint/fingerprintHelper'
import { DoneScreen, PreviousAnswersScreen, QuestionScreen, SignScreen } from './AnswerScreens'
import { ConfirmScreen, LookupScreen, ManualScreen, ScanScreen, StartScreen, type IdentifyMethod } from './IdentifyScreens'
import { KioskCameraSetting } from './KioskCameraSetting'
import { KioskFingerprintStatus } from './KioskFingerprintStatus'
import {
  closeDeviceKeyboard,
  DeviceKeyboardProvider,
  isPhoneOrTablet,
  saveKeyboard,
  savedKeyboard,
  usesDeviceKeyboard,
  type KioskKeyboardChoice,
} from './kioskKeyboard'
import { KioskKeyboardSetting } from './KioskKeyboardSetting'
import { KioskHeader, KioskSteps } from './KioskLayout'
import { kioskQuestions, questionKey, type KioskAnswers, type KioskDecisions } from './kioskQuestions'
import { kioskErrorMessage, KioskVisitContext, useIdleReset } from './kioskSession'

type Step = 'start' | IdentifyMethod | 'confirm' | 'previous' | 'questions' | 'sign' | 'done'

/** Quyết định 24: 60 giây không chạm thì tự xóa thông tin, về trang đầu. */
const IDLE_MS = 60_000

/** Một lượt người bệnh dùng kiosk; về trang đầu là xóa hết. */
interface Visit {
  request: KioskIdentityRequest | null
  identity: KioskIdentity | null
  phone: string
  answers: KioskAnswers
  decisions: KioskDecisions
  questionIndex: number
  /** Quyết định 27: người bệnh chọn giữ câu trả lời của phiếu lần trước (null: chưa hỏi hoặc không có phiếu lần trước). */
  keepPrevious: boolean | null
  result: KioskSubmitResult | null
  /** Quyết định 130: máy đọc vân tay lỗi hoặc máy chủ chưa bật điểm chỉ trong lượt này: không mời điểm chỉ nữa, chỉ ký tay. */
  fingerprintOff: boolean
}

const EMPTY_VISIT: Visit = {
  request: null,
  identity: null,
  phone: '',
  answers: {},
  decisions: {},
  questionIndex: 0,
  keepPrevious: null,
  result: null,
  fingerprintOff: false,
}

const hasPrevious = (identity: KioskIdentity | null) => (identity?.inherited?.length ?? 0) > 0

const STEP_NUMBER: Record<Step, number> = {
  start: -1,
  scan: 0,
  lookup: 0,
  manual: 0,
  confirm: 0,
  previous: 1,
  questions: 1,
  sign: 2,
  done: 3,
}

const today = () => new Intl.DateTimeFormat('vi-VN', { weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' }).format(new Date())

/**
 * Kiosk cho người bệnh tự làm phiếu (quyết định 24), màn hình 32 inch dọc: nhận diện (quét CCCD, nhập mã y tế/CCCD kèm
 * ngày sinh, hoặc tự khai) → trả lời từng câu → ký một lần cho cả bộ → mời đến quầy. Máy dùng tài khoản vai trò Kiosk;
 * nhân viên giữ logo 3 giây để chọn camera quét thẻ (quyết định 123), chọn bàn phím (quyết định 128), kiểm tra máy đọc vân tay
 * (quyết định 130) hoặc đăng xuất máy. Kiosk là điện thoại, máy tính bảng thì người bệnh gõ bằng bàn phím của máy (quyết định 128).
 */
export function KioskPage() {
  const config = useKioskConfig()
  const { logout } = useAuth()
  const [step, setStep] = useState<Step>('start')
  const [visit, setVisit] = useState<Visit>(EMPTY_VISIT)
  const [staffOpen, setStaffOpen] = useState(false)
  // Nhân viên đổi camera lúc đang ở màn hình quét thẻ: mở lại màn hình quét để dùng ngay camera vừa chọn.
  const [scanKey, setScanKey] = useState(0)
  // Ngôn ngữ hiển thị câu hỏi của mẫu có bản tiếng Anh (quyết định 104); lượt mới quay về tiếng Việt.
  const [language, setLanguage] = useState<FormLanguage>('vi')
  // Bàn phím người bệnh dùng (quyết định 128): theo loại máy, hoặc theo lựa chọn của nhân viên đã nhớ trên máy này.
  const [keyboardChoice, setKeyboardChoice] = useState<KioskKeyboardChoice>(savedKeyboard)
  const [phoneOrTablet] = useState(() => isPhoneOrTablet())
  const deviceKeyboard = usesDeviceKeyboard(keyboardChoice, phoneOrTablet)
  // Đang lưu phiếu (quyết định 129): không cho "Làm lại từ đầu" giữa chừng (như nút Quay lại), để người bệnh biết phiếu đã lưu hay chưa.
  const [saving, setSaving] = useState(false)
  // Lượt người bệnh hiện tại (quyết định 129): về trang đầu, đăng xuất máy thì hủy ngay các yêu cầu đang chạy của lượt (lấy thông
  // tin, lưu phiếu), không đợi màn hình cũ đóng; lượt sau dùng tín hiệu mới.
  const visitAbort = useRef<AbortController | null>(null)
  const visitSignal = useCallback(() => (visitAbort.current ??= new AbortController()).signal, [])
  const endVisit = useCallback(() => {
    visitAbort.current?.abort()
    visitAbort.current = null
  }, [])
  useEffect(() => endVisit, [endVisit])
  // Trình duyệt đã cho phép trang kết nối chính máy kiosk (127.0.0.1) chưa (quyết định 130): hỏi khi bắt đầu mỗi lượt người bệnh,
  // chỉ khi máy chủ bật điểm chỉ và máy là kiosk Windows; chỉ hỏi trạng thái quyền, không bao giờ hiện hộp hỏi quyền. Giữ câu trả
  // lời mới nhất (null: chưa biết) để màn hình ký quyết định cỡ khung ký ngay khi mở, không chờ chương trình điểm chỉ.
  const [loopbackGranted, setLoopbackGranted] = useState<boolean | null>(null)
  const startVisit = (method: IdentifyMethod) => {
    if (config.data?.fingerprint && isWindowsDesktop()) {
      void helperPermissionGranted().then(setLoopbackGranted)
    }
    setStep(method)
  }

  const restart = useCallback(() => {
    endVisit()
    setVisit(EMPTY_VISIT)
    setLanguage('vi')
    setStep('start')
    setStaffOpen(false)
  }, [endVisit])
  // Hộp dành cho nhân viên bị bỏ quên cũng tự đóng sau thời gian không chạm, kể cả ở trang đầu: người bệnh sau không
  // đổi được camera quét thẻ hay đăng xuất máy (quyết định 123).
  const secondsLeft = useIdleReset(staffOpen || (step !== 'start' && step !== 'done'), IDLE_MS, restart)
  // Bàn phím của máy che nửa dưới màn hình, che cả dòng báo sắp về trang đầu: bắt đầu đếm ngược thì đóng bàn phím.
  const countingDown = secondsLeft !== null
  useEffect(() => {
    if (deviceKeyboard && countingDown) {
      closeDeviceKeyboard()
    }
  }, [deviceKeyboard, countingDown])

  const templates = useMemo(() => config.data?.templates ?? [], [config.data])
  const prefilled = useMemo(() => {
    const sources = new Set(visit.identity?.prefilledSources ?? [])
    if (visit.phone) {
      sources.add('patient.phoneNumber')
    }
    return sources
  }, [visit.identity, visit.phone])
  // Câu đã trả lời ở phiếu lần trước, theo mẫu: chỉ bỏ qua khi người bệnh chọn giữ như lần trước.
  const kept = useMemo(
    () =>
      new Map(
        visit.keepPrevious ? (visit.identity?.inherited ?? []).map((t) => [t.templateId, new Set(t.keys)] as const) : [],
      ),
    [visit.identity, visit.keepPrevious],
  )
  const questions = useMemo(
    () => kioskQuestions(templates, prefilled, visit.answers, kept),
    [templates, prefilled, visit.answers, kept],
  )
  const questionIndex = Math.min(visit.questionIndex, Math.max(questions.length - 1, 0))
  // Không còn câu nào phải hỏi (mọi thông tin đã có trong hồ sơ): sang thẳng bước ký.
  const shown: Step = step === 'questions' && questions.length === 0 ? 'sign' : step

  const identified = (request: KioskIdentityRequest, identity: KioskIdentity) => {
    setVisit({ ...EMPTY_VISIT, request, identity })
    setStep(request.method !== 'SelfReported' ? 'confirm' : hasPrevious(identity) ? 'previous' : 'questions')
  }

  /** Bước trước câu hỏi đầu tiên: hỏi giữ như lần trước (nếu có phiếu lần trước), rồi xác nhận thông tin hay tự khai. */
  const beforeQuestions = (): Step =>
    hasPrevious(visit.identity) ? 'previous' : visit.request?.method === 'SelfReported' ? 'manual' : 'confirm'

  const backFromQuestions = () => {
    if (questionIndex > 0) {
      setVisit((v) => ({ ...v, questionIndex: questionIndex - 1 }))
    } else {
      setStep(beforeQuestions())
    }
  }

  const backFromSign = () => {
    if (questions.length > 0) {
      setVisit((v) => ({ ...v, questionIndex: questions.length - 1 }))
      setStep('questions')
    } else {
      setStep(beforeQuestions())
    }
  }

  const startQuestions = (keepPrevious: boolean | null) => {
    setVisit((v) => ({ ...v, keepPrevious, questionIndex: 0 }))
    setStep('questions')
  }

  let content
  if (config.isPending) {
    content = (
      <main className="kiosk-main kiosk-message">
        <h1>Đang chuẩn bị máy…</h1>
      </main>
    )
  } else if (!config.data || (config.isError && step === 'start')) {
    // Tải lại cấu hình bị lỗi giữa lượt (mạng chập chờn, vừa hết bảo trì): người đang làm phiếu dùng tiếp cấu hình đã có, màn hình
    // đang làm không bị thay (quyết định 129: màn hình ký đóng lại là thôi chờ lượt lưu đang chạy). Ở trang đầu thì báo như trước.
    content = (
      <main className="kiosk-main kiosk-message">
        <h1>Kiosk tạm chưa dùng được</h1>
        <p className="kiosk-error">{kioskErrorMessage(config.error)}</p>
        <button type="button" className="kiosk-btn" onClick={() => void config.refetch()}>
          Thử lại
        </button>
      </main>
    )
  } else if (shown === 'start') {
    content = <StartScreen config={config.data} onChoose={startVisit} />
  } else if (shown === 'scan') {
    content = (
      <ScanScreen
        key={scanKey}
        paused={staffOpen}
        onIdentified={identified}
        onBack={restart}
        photoAfterSeconds={config.data?.photoAfterSeconds}
      />
    )
  } else if (shown === 'lookup') {
    content = <LookupScreen onIdentified={identified} onBack={restart} />
  } else if (shown === 'manual') {
    content = <ManualScreen initial={visit.request} onIdentified={identified} onBack={restart} />
  } else if (shown === 'confirm' && visit.identity) {
    content = (
      <ConfirmScreen
        identity={visit.identity}
        phone={visit.phone}
        onPhoneChange={(phone) => setVisit((v) => ({ ...v, phone }))}
        onConfirm={() => (hasPrevious(visit.identity) ? setStep('previous') : startQuestions(null))}
        onReject={restart}
      />
    )
  } else if (shown === 'previous') {
    content = (
      <PreviousAnswersScreen
        onKeep={() => startQuestions(true)}
        onChange={() => startQuestions(false)}
        onBack={() => setStep(visit.request?.method === 'SelfReported' ? 'manual' : 'confirm')}
      />
    )
  } else if (shown === 'questions') {
    content = (
      <QuestionScreen
        key={questionKey(questions[questionIndex])}
        templates={templates}
        questions={questions}
        index={questionIndex}
        answers={visit.answers}
        decisions={visit.decisions}
        prefilled={prefilled}
        language={language}
        onLanguageChange={setLanguage}
        onAnswer={(templateId, key, value) =>
          setVisit((v) => ({ ...v, answers: { ...v.answers, [templateId]: { ...v.answers[templateId], [key]: value } } }))
        }
        onDecision={(templateId, decision: ConsentDecision) =>
          setVisit((v) => ({ ...v, decisions: { ...v.decisions, [templateId]: decision } }))
        }
        onNext={() => {
          if (questionIndex + 1 < questions.length) {
            setVisit((v) => ({ ...v, questionIndex: questionIndex + 1 }))
          } else {
            setStep('sign')
          }
        }}
        onBack={backFromQuestions}
      />
    )
  } else if (shown === 'sign' && visit.request && visit.identity) {
    content = (
      <SignScreen
        config={config.data}
        signerName={visit.identity.fullName}
        request={visit.request}
        phone={visit.phone}
        answers={visit.answers}
        decisions={visit.decisions}
        prefilled={prefilled}
        kept={visit.keepPrevious ? kept : undefined}
        onBack={backFromSign}
        onDone={(result) => {
          setVisit((v) => ({ ...v, result }))
          setStep('done')
        }}
        onBusyChange={setSaving}
        fingerprintOff={visit.fingerprintOff}
        loopbackGranted={loopbackGranted}
        onFingerprintOff={() => setVisit((v) => ({ ...v, fingerprintOff: true }))}
      />
    )
  } else if (shown === 'done' && visit.result) {
    content = <DoneScreen result={visit.result} onRestart={restart} />
  } else {
    content = <StartScreen config={config.data} onChoose={startVisit} />
  }

  // Kiosk không dùng menu chuột phải của trình duyệt. Windows cảm ứng mở menu đó khi nhấc ngón sau lúc giữ lâu, đúng chỗ ngón nhấc:
  // nhân viên giữ logo 3 giây thì chỗ đó đã là lớp phủ của hộp dành cho nhân viên (Quay lại, In, Kiểm tra phần tử… hiện đè kiosk).
  return (
    <DeviceKeyboardProvider value={deviceKeyboard}>
      <KioskVisitContext value={visitSignal}>
        <div className={`kiosk${deviceKeyboard ? ' device-keyboard' : ''}`} lang="vi" onContextMenu={(e) => e.preventDefault()}>
          <KioskHeader
            departmentName={config.data?.departmentName}
            onStaffHold={() => setStaffOpen(true)}
            right={
              shown === 'start' || shown === 'done' ? (
                <span className="kiosk-header-note">{today()}</span>
              ) : (
                <button type="button" className="kiosk-btn small" style={{ marginLeft: 'auto' }} onClick={restart} disabled={saving}>
                  Làm lại từ đầu
                </button>
              )
            }
          />
          {STEP_NUMBER[shown] >= 0 && <KioskSteps current={STEP_NUMBER[shown]} />}
          {content}
          {secondsLeft !== null && (
            <div className="kiosk-idle" role="status">
              Màn hình sẽ tự về trang đầu sau {secondsLeft} giây. Chạm vào màn hình để tiếp tục.
            </div>
          )}
          {staffOpen && (
            // Chạm ra ngoài hộp không đóng hộp: iPad bấm thay khi nhấc ngón sau lúc giữ logo, cú bấm đó rơi vào lớp phủ vừa hiện ra
            // và đóng hộp ngay. Đóng bằng nút Đóng, dấu X, phím Esc, hoặc tự đóng sau 60 giây không chạm.
            <Modal
              open
              mask={{ closable: false }}
              title="Dành cho nhân viên"
              onCancel={() => setStaffOpen(false)}
              footer={[
                <Button key="close" onClick={() => setStaffOpen(false)}>
                  Đóng
                </Button>,
                <Button
                  key="logout"
                  danger
                  onClick={() => {
                    // Kết thúc lượt người bệnh ngay (hủy yêu cầu đang chạy, về trang đầu), không đợi máy chủ trả lời đăng xuất.
                    restart()
                    void logout()
                  }}
                >
                  Đăng xuất máy kiosk
                </Button>,
              ]}
            >
              <KioskCameraSetting onChange={() => setScanKey((key) => key + 1)} />
              <KioskKeyboardSetting
                choice={keyboardChoice}
                phoneOrTablet={phoneOrTablet}
                onChange={(choice) => {
                  saveKeyboard(choice)
                  setKeyboardChoice(choice)
                }}
              />
              {/* Chỉ hiện khi máy chủ đã bật điểm chỉ: chưa bật thì hộp nhân viên giữ nguyên như trước quyết định 130. */}
              {config.data?.fingerprint ? <KioskFingerprintStatus enabled /> : null}
              <Typography.Paragraph>
                Đăng xuất máy kiosk: sau khi đăng xuất, cần đăng nhập lại tài khoản kiosk thì người bệnh mới dùng tiếp được.
              </Typography.Paragraph>
            </Modal>
          )}
        </div>
      </KioskVisitContext>
    </DeviceKeyboardProvider>
  )
}
