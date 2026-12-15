import { ConfigProvider, Form, Modal } from 'antd'
import { useContext, useEffect, useEffectEvent, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import type { ConsentDecision } from '../../api/consentForms'
import { inLanguage, languageFromAnswer, type FormLanguage, type TemplateBlock } from '../../api/consentTemplates'
import {
  kioskApi,
  type KioskConfig,
  type KioskIdentityRequest,
  type KioskSubmitResult,
  type KioskTemplate,
} from '../../api/kiosk'
import { Bilingual } from '../consents/Bilingual'
import { DynamicForm, FormLanguagePicker } from '../consents/DynamicForm'
import { fieldInputMode, fieldKeyboard } from '../consents/fieldKeyboard'
import { SignaturePad, type SignaturePadHandle } from '../signing/SignaturePad'
import {
  dateDigitsToIso,
  DATE_DIGITS,
  formatDateDigits,
  formatTypedDate,
  TYPED_DATE_PLACEHOLDER,
} from './kioskDates'
import { closeDeviceKeyboard, isEnterKey, PRIVATE_INPUT, useDeviceKeyboard, useTypedDate } from './kioskKeyboard'
import { NumberPad, TextKeyboard } from './KioskKeyboards'
import { KioskFooter } from './KioskLayout'
import { abortWith, isSubmitResult, KioskVisitContext, saveErrorMessage, saveOutcomeUnknown } from './kioskSession'
import { tidyText } from './vietnameseInput'
import {
  asksDecision,
  questionKey,
  validateAnswer,
  type KioskAnswers,
  type KioskDecisions,
  type KioskQuestion,
} from './kioskQuestions'

const CUSTOM_STATEMENT = '__custom__'
/** Chọn đáp án xong thì chờ khoảng này (ms) rồi tự sang câu sau: đủ để thấy dấu ✓ đã chọn. */
export const AUTO_NEXT_MS = 400

/** Nội dung phiếu (chỉ xem) với câu trả lời hiện có; trường lấy từ hồ sơ ghi "Đã có trong hồ sơ". */
export function FormPreview({
  template,
  values,
  prefilled,
  onClose,
  language,
}: {
  template: KioskTemplate
  values: Record<string, unknown>
  prefilled: ReadonlySet<string>
  onClose: () => void
  language?: FormLanguage
}) {
  const [form] = Form.useForm()
  const fromRecord = Object.fromEntries(
    template.definition.sections
      .flatMap((section) => section.blocks)
      .filter((block) => block.key && block.prefill && prefilled.has(block.prefill))
      .map((block) => [block.key!, '(Đã có trong hồ sơ)']),
  )
  return (
    <Modal
      open
      title={template.name}
      width="92vw"
      onCancel={onClose}
      footer={
        <button type="button" className="kiosk-btn primary block" onClick={onClose}>
          Đóng
        </button>
      }
    >
      <ConfigProvider theme={{ token: { fontSize: 20 } }}>
        <DynamicForm
          definition={template.definition}
          form={form}
          initialValues={{ ...fromRecord, ...values } as never}
          disabled
          language={language}
        />
      </ConfigProvider>
    </Modal>
  )
}

/** Các phiếu và tình trạng trả lời (đã trả lời / đang làm / chưa làm). */
function FormsPanel({ templates, currentIndex }: { templates: KioskTemplate[]; currentIndex: number }) {
  return (
    <section className="kiosk-card" aria-labelledby="kiosk-forms-title" style={{ padding: 'calc(var(--k) * 24) calc(var(--k) * 28)' }}>
      <h2 id="kiosk-forms-title" style={{ marginBottom: 'calc(var(--k) * 14)', fontSize: 'calc(var(--k) * 26)' }}>
        Phiếu của ông/bà hôm nay ({templates.length})
      </h2>
      <ol className="kiosk-forms">
        {templates.map((template, index) => (
          <li
            key={template.id}
            className={index < currentIndex ? 'answered' : index === currentIndex ? 'current' : undefined}
            aria-current={index === currentIndex ? 'true' : undefined}
          >
            <span className="mark" aria-hidden="true">
              {index < currentIndex ? '✓' : ''}
            </span>
            <strong>{template.name}</strong>
            <span className="state">{index < currentIndex ? 'Đã trả lời' : index === currentIndex ? 'Đang làm' : 'Chưa làm'}</span>
          </li>
        ))}
      </ol>
      <p className="kiosk-hint" style={{ marginTop: 'calc(var(--k) * 12)', color: '#8a5400', fontSize: 'calc(var(--k) * 21)' }}>
        Các phiếu chuyên môn khác (nếu có) sẽ do điều dưỡng làm cùng ông/bà tại phòng khám.
      </p>
    </section>
  )
}

const capitalizes = (block: TemplateBlock) => /name|address|ten|diachi/i.test(block.key ?? '')

/**
 * Bàn phím của máy (quyết định 128): câu trả lời gõ chữ được chuẩn hóa khi xong câu, không sửa theo từng phím (bộ gõ tiếng Việt
 * của máy đang ghép chữ thì sửa giữa chừng làm lặp, mất chữ). Ô mã viết hoa, bỏ dấu cách (số thẻ BHYT hay được gõ theo nhóm;
 * bàn phím mã của kiosk không có phím cách); ô họ tên, địa chỉ viết hoa chữ đầu mỗi từ như bàn phím của kiosk. Ô số đã lọc khi gõ.
 */
function finishedText(block: TemplateBlock, text: string): string {
  const kind = fieldKeyboard(block).kind
  if (kind === 'code') {
    return tidyText(text).replace(/\s/g, '').toLocaleUpperCase('vi')
  }
  return kind === 'text' ? tidyText(text, capitalizes(block)) : text
}

/**
 * Ô số gõ bằng bàn phím của máy: chỉ giữ chữ số và ký hiệu ô nhận ("/", ","). Bàn phím số của máy chỉ có một dấu thập phân, "."
 * hay "," tùy vùng của máy: đổi theo dấu ô nhận. Ô số không có bộ gõ ghép chữ nên lọc ngay khi gõ được.
 */
function typedNumber(text: string, symbols: string[], maxLength: number): string {
  const decimal = symbols.find((symbol) => symbol === ',' || symbol === '.')
  const unified = decimal ? text.replace(/[.,]/g, decimal) : text
  return Array.from(unified)
    .filter((char) => /[0-9]/.test(char) || symbols.includes(char))
    .join('')
    .slice(0, maxLength)
}

/**
 * Một câu hỏi mỗi màn hình: chọn bằng nút lớn, chữ nhập bằng bàn phím màn hình; điện thoại, máy tính bảng thì gõ bằng bàn phím
 * của máy, phím Tiếp của máy sang câu sau (quyết định 128).
 */
export function QuestionScreen({
  templates,
  questions,
  index,
  answers,
  decisions,
  prefilled,
  onAnswer,
  onDecision,
  onNext,
  onBack,
  language = 'vi',
  onLanguageChange,
}: {
  templates: KioskTemplate[]
  questions: KioskQuestion[]
  index: number
  answers: KioskAnswers
  decisions: KioskDecisions
  prefilled: ReadonlySet<string>
  /** Ngôn ngữ hiển thị câu hỏi của mẫu có bản tiếng Anh (quyết định 104). */
  language?: FormLanguage
  onLanguageChange?: (language: FormLanguage) => void
  onAnswer: (templateId: string, key: string, value: unknown) => void
  onDecision: (templateId: string, decision: ConsentDecision) => void
  onNext: () => void
  onBack: () => void
}) {
  const device = useDeviceKeyboard()
  const question = questions[index]
  const [error, setError] = useState<string | null>(null)
  const [preview, setPreview] = useState(false)
  const key = questionKey(question)
  // Màn hình được dựng lại cho mỗi câu (key theo câu hỏi), nên nháp ngày lấy từ câu trả lời đã có ngay khi mở câu.
  const [dateDraft, setDateDraft] = useState(() => {
    const saved = question.kind === 'field' ? answers[question.template.id]?.[question.block.key!] : null
    return typeof saved === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(saved) ? saved.split('-').reverse().join('') : ''
  })

  const templateQuestions = questions.filter((q) => q.template.id === question.template.id)
  const position = templateQuestions.findIndex((q) => questionKey(q) === key) + 1
  const values = answers[question.template.id] ?? {}
  const value = question.kind === 'field' ? values[question.block.key!] : decisions[question.template.id]

  const next = () => {
    // Bàn phím của máy: câu gõ chữ chuẩn hóa khi xong câu (viết hoa mã, chữ đầu mỗi từ) rồi mới kiểm tra.
    let answer = value
    if (device && question.kind === 'field' && question.block.type === 'text' && typeof value === 'string') {
      answer = finishedText(question.block, value)
      if (answer !== value) {
        set(answer)
      }
    }
    // Ngày gõ chưa đủ (thiếu năm, năm 2 chữ số "01/03/85"): báo rõ, không coi như bỏ trống (câu không bắt buộc sẽ mất ngày đã gõ).
    const partialDate =
      question.kind === 'field' && question.block.type === 'date' && dateDraft.length > 0 && dateDraft.length < DATE_DIGITS
    const problem = partialDate
      ? 'Vui lòng nhập đủ ngày, tháng, năm (năm có 4 chữ số).'
      : question.kind === 'field'
        ? validateAnswer(question.block, answer)
        : answer
          ? null
          : 'Vui lòng chọn một câu trả lời.'
    if (problem) {
      // Đóng bàn phím của máy để người bệnh thấy lỗi (trước khi báo lỗi: rời ô thì ô xóa lỗi cũ).
      if (device) {
        closeDeviceKeyboard()
      }
      setError(problem)
      return
    }
    if (answer !== value) {
      // Câu vừa chuẩn hóa có thể làm hiện câu sau (điều kiện theo câu này): sang câu sau khi danh sách câu hỏi đã tính lại.
      setNormalized((n) => n + 1)
      return
    }
    onNext()
  }
  // Phím Tiếp của bàn phím máy: như nút Tiếp tục.
  const enterNext = (event: KeyboardEvent<HTMLInputElement>) => {
    if (device && isEnterKey(event)) {
      event.preventDefault()
      next()
    }
  }

  // Chọn xong một đáp án (một lựa chọn, ý kiến đồng ý, xác nhận) thì tự sang câu sau, không cần bấm Tiếp. Chờ một chút để người
  // bệnh thấy dấu ✓ đã chọn; gọi bản onNext mới nhất (câu hỏi có thể thay đổi theo câu trả lời vừa chọn).
  const [autoNext, setAutoNext] = useState(0)
  const advance = useEffectEvent(() => onNext())
  useEffect(() => {
    if (autoNext === 0) {
      return undefined
    }
    const timer = setTimeout(advance, AUTO_NEXT_MS)
    return () => clearTimeout(timer)
  }, [autoNext])
  const advanceSoon = () => setAutoNext((n) => n + 1)
  const [normalized, setNormalized] = useState(0)
  useEffect(() => {
    if (normalized > 0) {
      advance()
    }
  }, [normalized])

  const set = (next: unknown) => {
    setError(null)
    if (question.kind === 'field') {
      onAnswer(question.template.id, question.block.key!, next)
      // Quyết định 107: trả lời câu chọn ngôn ngữ (quốc tịch) thì các câu sau hiện theo ngôn ngữ đó.
      const answered = languageFromAnswer(question.template.definition, { [question.block.key!]: next })
      if (answered && answered !== language) {
        onLanguageChange?.(answered)
      }
    }
  }

  const updateDate = (digits: string) => {
    setDateDraft(digits)
    set(digits.length === DATE_DIGITS ? (dateDigitsToIso(digits) ?? digits) : '')
  }
  const dateInput = useRef<HTMLInputElement>(null)
  const typedDate = useTypedDate(dateInput, dateDraft, updateDate)

  // Mẫu có bản tiếng Anh: chữ của câu hỏi theo ngôn ngữ đã chọn; kiểm tra câu trả lời theo bản tiếng Việt (cùng cấu trúc).
  const shownDefinition = inLanguage(question.template.definition, language)
  const shownBlock =
    question.kind === 'field'
      ? (shownDefinition.sections.flatMap((section) => section.blocks).find((b) => b.key === question.block.key) ?? question.block)
      : undefined
  const signatures = shownDefinition.signatures
  const label =
    shownBlock
      ? (shownBlock.label ?? shownBlock.key!)
      : (signatures?.decisionLabel ?? 'Ông/bà có đồng ý với nội dung phiếu này không?')

  let body: ReactNode = null
  let keyboard: ReactNode = null
  if (question.kind === 'decision') {
    body = (
      <>
        <button type="button" className="kiosk-btn small" style={{ alignSelf: 'flex-start' }} onClick={() => setPreview(true)}>
          Xem nội dung phiếu
        </button>
        <div className="kiosk-choices single kiosk-bottom" role="radiogroup" aria-label={label}>
          {(['Agreed', 'Refused'] as const).map((decision) => (
            <button
              key={decision}
              type="button"
              role="radio"
              aria-checked={value === decision}
              className={`kiosk-choice${decision === 'Refused' ? ' refuse' : ''}`}
              onClick={() => {
                setError(null)
                onDecision(question.template.id, decision)
                advanceSoon()
              }}
            >
              {value === decision ? '✓ ' : ''}
              <Bilingual text={decision === 'Agreed' ? (signatures?.agreeLabel ?? 'Đồng ý') : (signatures?.refuseLabel ?? 'Không đồng ý')} />
            </button>
          ))}
        </div>
      </>
    )
  } else {
    const block = shownBlock ?? question.block
    if (block.type === 'choice' || block.type === 'multiChoice') {
      const multiple = block.type === 'multiChoice'
      const selected = multiple ? (Array.isArray(value) ? (value as string[]) : []) : value
      const long = (block.options ?? []).some((option) => option.label.length > 28)
      body = (
        <div
          className={`kiosk-choices kiosk-bottom${long ? ' single' : ''}`}
          role={multiple ? 'group' : 'radiogroup'}
          aria-label={block.label ?? block.key}
        >
          {(block.options ?? []).map((option) => {
            const isOn = multiple ? (selected as string[]).includes(option.value) : selected === option.value
            return (
              <button
                key={option.value}
                type="button"
                role={multiple ? undefined : 'radio'}
                aria-checked={multiple ? undefined : isOn}
                aria-pressed={multiple ? isOn : undefined}
                className="kiosk-choice"
                onClick={() => {
                  set(
                    multiple
                      ? isOn
                        ? (selected as string[]).filter((v) => v !== option.value)
                        : [...(selected as string[]), option.value]
                      : option.value,
                  )
                  if (!multiple) {
                    advanceSoon()
                  }
                }}
              >
                {isOn ? '✓ ' : ''}
                <Bilingual text={option.label} />
              </button>
            )
          })}
        </div>
      )
    } else if (block.type === 'confirm') {
      body = (
        <div className="kiosk-choices single kiosk-bottom">
          <button type="button" aria-pressed={value === true} className="kiosk-choice" onClick={() => {
              set(value !== true)
              if (value !== true) {
                advanceSoon()
              }
            }}>
            {value === true ? '✓ Tôi xác nhận' : 'Chạm để xác nhận'}
          </button>
        </div>
      )
    } else if (block.type === 'date') {
      // Bàn phím số của máy: ô hiện đúng phần đã gõ ("12/03/19"); bàn phím của kiosk: khung "12/03/____" chỉ đọc.
      body = (
        <input
          ref={dateInput}
          aria-label={block.label ?? block.key}
          className="kiosk-input large active"
          inputMode={device ? 'numeric' : 'none'}
          {...PRIVATE_INPUT}
          readOnly={!device}
          autoFocus={device}
          enterKeyHint={device ? 'next' : undefined}
          placeholder={device ? TYPED_DATE_PLACEHOLDER : undefined}
          value={device ? formatTypedDate(dateDraft) : formatDateDigits(dateDraft)}
          onChange={device ? typedDate : undefined}
          onKeyDown={enterNext}
        />
      )
      keyboard = device ? null : (
        <NumberPad
          onDigit={(digit) => updateDate((dateDraft + digit).slice(0, DATE_DIGITS))}
          onBackspace={() => updateDate(dateDraft.slice(0, -1))}
          extraKey={{ label: 'Tiếp tục', onPress: next }}
        />
      )
    } else {
      const text = typeof value === 'string' ? value : ''
      const keys = fieldKeyboard(block)
      const kind = keys.kind
      const field = question.block
      // Bàn phím của máy: bàn phím số khi ô chỉ nhận số (có dấu thập phân thì bàn phím số thập phân; ô có "/" như huyết áp dùng
      // bàn phím chữ như màn hình nhân viên, quyết định 71), bàn phím chữ cho ô mã, ô chữ. Chuẩn hóa chữ khi rời ô.
      body = (
        <input
          aria-label={block.label ?? block.key}
          className={`kiosk-input large active${device && kind === 'code' ? ' code' : ''}`}
          inputMode={!device ? 'none' : kind === 'number' ? fieldInputMode(block) : 'text'}
          {...PRIVATE_INPUT}
          autoCapitalize={
            !device ? undefined : kind === 'code' ? 'characters' : kind === 'text' ? (capitalizes(block) ? 'words' : 'sentences') : undefined
          }
          autoFocus={device}
          enterKeyHint={device ? 'next' : undefined}
          value={text}
          // Ô mã gõ bằng bàn phím của máy: không chặn độ dài lúc gõ (dấu cách theo nhóm số sẽ bỏ khi xong câu, chặn thì mất mấy
          // số cuối); xong câu mới kiểm tra độ dài.
          maxLength={device && kind === 'code' ? undefined : block.maxLength}
          onBlur={
            device
              ? () => {
                  const finished = finishedText(field, text)
                  if (finished !== text) {
                    set(finished)
                  }
                }
              : undefined
          }
          onChange={(e) =>
            set(device && kind === 'number' ? typedNumber(e.target.value, keys.symbols, block.maxLength ?? 20) : e.target.value)
          }
          onKeyDown={enterNext}
        />
      )
      keyboard = device ? null : kind === 'number' ? (
          <NumberPad
            symbols={keys.symbols}
            onDigit={(digit) => set((text + digit).slice(0, block.maxLength ?? 20))}
            onBackspace={() => set(text.slice(0, -1))}
            extraKey={{ label: 'Tiếp tục', onPress: next }}
          />
        ) : (
          <TextKeyboard
            value={text}
            onChange={set}
            variant={kind === 'code' ? 'code' : 'text'}
            capitalizeWords={capitalizes(block)}
            maxLength={block.maxLength}
            doneLabel="Tiếp tục ›"
            onDone={next}
          />
        )
    }
  }

  return (
    <>
      <main className="kiosk-main">
        <FormsPanel templates={templates} currentIndex={question.templateIndex} />
        <div>
          <p className="kiosk-hint">
            <strong style={{ color: 'var(--brand-dark)' }}>
              Câu {position}/{templateQuestions.length}
            </strong>{' '}
            · {question.template.name}
          </p>
          <div className="kiosk-progress" aria-hidden="true">
            <div style={{ width: `${(position / templateQuestions.length) * 100}%` }} />
          </div>
        </div>
        {question.template.definition.english && onLanguageChange && (
          <FormLanguagePicker value={language} onChange={onLanguageChange} />
        )}
        <h1 className="kiosk-question" id="kiosk-question">
          <Bilingual text={label} />
        </h1>
        {body}
        {error && (
          <div className="kiosk-error" role="alert">
            {error}
          </div>
        )}
        {keyboard && <div className="kiosk-bottom">{keyboard}</div>}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onBack}>
          Quay lại
        </button>
        <button type="button" className="kiosk-btn primary" onClick={next}>
          Tiếp tục
        </button>
      </KioskFooter>
      {preview && (
        <FormPreview
          template={question.template}
          values={values}
          prefilled={prefilled}
          onClose={() => setPreview(false)}
          language={language}
        />
      )}
    </>
  )
}

/**
 * Kế thừa phiếu lần trước (quyết định 27): một câu hỏi thay cho các câu đã trả lời lần trước. Không hiện lại câu trả lời cũ
 * (giữ kín thông tin); câu Đồng ý/Không đồng ý và chữ ký vẫn làm lại.
 */
export function PreviousAnswersScreen({ onKeep, onChange, onBack }: { onKeep: () => void; onChange: () => void; onBack: () => void }) {
  return (
    <>
      <main className="kiosk-main">
        <h1>Thông tin của ông/bà có thay đổi so với lần trước không?</h1>
        <p className="kiosk-hint">
          Ông/bà đã làm các phiếu này gần đây. Nếu không có gì thay đổi, máy dùng lại câu trả lời lần trước; ông/bà chỉ cần trả lời
          các câu còn lại và ký.
        </p>
        <div className="kiosk-choices single kiosk-bottom" role="group" aria-label="Thông tin so với lần trước">
          <button type="button" className="kiosk-choice" onClick={onKeep}>
            Không thay đổi, giữ như lần trước
          </button>
          <button type="button" className="kiosk-choice" onClick={onChange}>
            Có thay đổi, trả lời lại
          </button>
        </div>
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onBack}>
          Quay lại
        </button>
      </KioskFooter>
    </>
  )
}

/** Ký một lần cho cả bộ: xem lại phiếu, chọn lời xác nhận (chữ đỏ đậm), ký vào khung. */
export function SignScreen({
  config,
  signerName,
  request,
  phone,
  answers,
  decisions,
  prefilled,
  kept,
  onBack,
  onDone,
  onBusyChange,
}: {
  config: KioskConfig
  signerName: string
  request: KioskIdentityRequest
  phone: string
  answers: KioskAnswers
  decisions: KioskDecisions
  prefilled: ReadonlySet<string>
  /** Người bệnh chọn giữ như lần trước (quyết định 27): các câu đã trả lời lần trước, theo mẫu. */
  kept?: ReadonlyMap<string, ReadonlySet<string>>
  onBack: () => void
  onDone: (result: KioskSubmitResult) => void
  /** Báo đang lưu hay không (quyết định 129): kiosk tắt nút "Làm lại từ đầu" trong lúc lưu. */
  onBusyChange?: (busy: boolean) => void
}) {
  const device = useDeviceKeyboard()
  const statementConfig = config.statement
  const suggestions = statementConfig?.suggestions ?? []
  const [choice, setChoice] = useState<string>(suggestions[0] ?? (statementConfig ? CUSTOM_STATEMENT : ''))
  const [custom, setCustom] = useState('')
  const [hasInk, setHasInk] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [preview, setPreview] = useState<KioskTemplate | null>(null)
  const pad = useRef<SignaturePadHandle>(null)
  // Lượt lưu đang chạy (quyết định 129). Kiosk về trang đầu cho người sau, nhân viên đăng xuất máy: hủy ngay yêu cầu (theo tín hiệu
  // của lượt người bệnh) và bỏ kết quả của nó; màn hình ký đóng lại cũng hủy. Kết quả tới muộn không được đưa người sau sang màn
  // hình "đã ký xong" của người trước.
  const saving = useRef<AbortController | null>(null)
  const visitSignal = useContext(KioskVisitContext)
  const reportBusy = useEffectEvent((value: boolean) => onBusyChange?.(value))
  useEffect(
    () => () => {
      saving.current?.abort()
      reportBusy(false)
    },
    [],
  )
  // Thông báo nằm cuối trang: kiosk cầm ngang (máy tính bảng) có thể phải cuộn mới thấy, nên cuộn tới khi có thông báo mới.
  const errorBox = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const box = errorBox.current
    if (error && box && typeof box.scrollIntoView === 'function') {
      box.scrollIntoView({ block: 'nearest' })
    }
  }, [error])
  // Bàn phím của máy: lời tự nhập chuẩn hóa (dựng sẵn dấu, bỏ dấu cách thừa) như bàn phím của kiosk.
  const statement = choice === CUSTOM_STATEMENT ? (device ? tidyText(custom) : custom.trim()) : choice
  const count = config.templates.length
  const ready = hasInk && (!statementConfig?.required || statement.length > 0)

  const summary = (template: KioskTemplate) => {
    if (asksDecision(template)) {
      const decision = decisions[template.id]
      const signatures = template.definition.signatures
      return decision === 'Refused' ? `✗ ${signatures?.refuseLabel ?? 'Không đồng ý'}` : `✓ ${signatures?.agreeLabel ?? 'Đồng ý'}`
    }
    const answered = Object.values(answers[template.id] ?? {}).filter((v) => v !== '' && v != null).length
    if (kept?.has(template.id)) {
      return answered > 0 ? `✓ Đã trả lời ${answered} câu, còn lại giữ như lần trước` : '✓ Giữ như lần trước'
    }
    return answered > 0 ? `✓ Đã trả lời ${answered} câu` : '✓ Thông tin lấy từ hồ sơ'
  }

  const submit = async () => {
    if (!ready || !pad.current || busy) {
      return
    }
    const controller = new AbortController()
    saving.current = controller
    const unlink = abortWith(controller, visitSignal())
    setBusy(true)
    onBusyChange?.(true)
    setError(null)
    try {
      const result = await kioskApi.submit(
        {
          identity: request,
          phoneNumber: phone || null,
          forms: config.templates.map((template) => ({
            templateId: template.id,
            data: answers[template.id] ?? {},
            decision: asksDecision(template) ? (decisions[template.id] ?? null) : null,
          })),
          statement,
          image: pad.current.toPngBase64(),
          ...(kept ? { keepPrevious: true } : {}),
        },
        controller.signal,
      )
      if (controller.signal.aborted) {
        return
      }
      if (!isSubmitResult(result)) {
        // Trả lời không đúng dạng (trang HTML của thiết bị mạng, JSON rỗng): máy chủ có thể đã lưu mà kiosk không biết số phiếu.
        throw new Error('Trả lời lưu phiếu không đúng dạng.')
      }
      onDone(result)
    } catch (failure) {
      if (!controller.signal.aborted) {
        // Chưa rõ đã lưu hay chưa: xóa chữ ký để lần chạm tiếp theo vào nút không gửi lại ngay (có thể thành hai bộ phiếu);
        // muốn gửi lại thì phải ký lại, sau khi đã hỏi nhân viên.
        if (saveOutcomeUnknown(failure)) {
          pad.current?.clear()
        }
        setError(saveErrorMessage(failure))
        setBusy(false)
        onBusyChange?.(false)
      }
    } finally {
      unlink()
    }
  }

  return (
    <>
      <main className="kiosk-main">
        <div>
          <h1>Ký tên cho các phiếu</h1>
          <p className="kiosk-lead">
            Ông/bà chỉ cần ký <strong>một lần</strong> cho cả {count} phiếu dưới đây.
          </p>
        </div>
        <ul className="kiosk-forms kiosk-sign-list">
          {config.templates.map((template) => (
            <li key={template.id}>
              <span>
                <strong>{template.name}</strong>
                <span>{summary(template)}</span>
              </span>
              <button type="button" className="kiosk-btn small" onClick={() => setPreview(template)}>
                Xem nội dung
              </button>
            </li>
          ))}
        </ul>

        {statementConfig && (
          <div className="kiosk-field">
            <span className="label" id="kiosk-statement-label">
              Lời xác nhận của ông/bà {statementConfig.required && <span className="kiosk-required">*</span>}
            </span>
            <div className="kiosk-statement-chips" role="group" aria-labelledby="kiosk-statement-label">
              {[...suggestions, CUSTOM_STATEMENT].map((item) => (
                <button key={item} type="button" aria-pressed={choice === item} onClick={() => setChoice(item)}>
                  {choice === item ? '✓ ' : ''}
                  {item === CUSTOM_STATEMENT ? 'Tự nhập nội dung khác' : item}
                </button>
              ))}
            </div>
            {choice === CUSTOM_STATEMENT && (
              <>
                {/* Bàn phím của máy: mở ngay khi người bệnh chạm "Tự nhập nội dung khác" (không tự mở khi ô hiện sẵn vì mẫu
                    không có lời gợi ý); phím Xong của máy đóng bàn phím để thấy khung ký. */}
                <input
                  aria-label="Lời xác nhận tự nhập"
                  className="kiosk-input active"
                  inputMode={device ? 'text' : 'none'}
                  {...PRIVATE_INPUT}
                  autoCapitalize={device ? 'sentences' : undefined}
                  autoFocus={device && suggestions.length > 0}
                  enterKeyHint={device ? 'done' : undefined}
                  maxLength={300}
                  value={custom}
                  onBlur={device ? () => setCustom((text) => tidyText(text)) : undefined}
                  onChange={(e) => setCustom(e.target.value)}
                  onKeyDown={(e) => {
                    if (device && isEnterKey(e)) {
                      e.preventDefault()
                      closeDeviceKeyboard()
                    }
                  }}
                />
                {!device && <TextKeyboard value={custom} onChange={setCustom} maxLength={300} />}
              </>
            )}
          </div>
        )}

        <div className="kiosk-signature kiosk-bottom">
          {statement && <div className="kiosk-statement">{statement}</div>}
          <SignaturePad ref={pad} onInkChange={setHasInk} aspectRatio="5 / 2" disabled={busy} />
          <div className="kiosk-signer">{signerName}</div>
        </div>
        <p className="kiosk-hint">
          Chữ ký này dùng chung cho cả {count} phiếu. Mỗi phiếu in ra đều ghi “Ký chung một lần cho {count} phiếu”.
        </p>
        {error && (
          <div ref={errorBox} className="kiosk-error" role="alert">
            {error}
          </div>
        )}
      </main>
      <KioskFooter>
        <button type="button" className="kiosk-btn" onClick={onBack} disabled={busy}>
          Quay lại
        </button>
        <button type="button" className="kiosk-btn primary" disabled={!ready || busy} onClick={() => void submit()}>
          {busy ? 'Đang lưu…' : count > 1 ? `Ký xác nhận cho cả ${count} phiếu` : 'Ký xác nhận'}
        </button>
      </KioskFooter>
      {preview && (
        <FormPreview template={preview} values={answers[preview.id] ?? {}} prefilled={prefilled} onClose={() => setPreview(null)} />
      )}
    </>
  )
}

const DONE_SECONDS = 15

/** Hoàn tất: mời đến quầy tiếp đón; tự về trang đầu sau 15 giây. */
export function DoneScreen({ result, onRestart }: { result: KioskSubmitResult; onRestart: () => void }) {
  const [left, setLeft] = useState(DONE_SECONDS)
  useEffect(() => {
    const timer = window.setInterval(() => setLeft((value) => value - 1), 1000)
    return () => window.clearInterval(timer)
  }, [])
  useEffect(() => {
    if (left <= 0) {
      onRestart()
    }
  }, [left, onRestart])

  const numbers = result.forms.map((form) => form.formNo)
  const range = numbers.length > 1 ? `${numbers[0]} → ${numbers[numbers.length - 1].split('-').pop()}` : numbers[0]
  return (
    <main className="kiosk-main kiosk-done">
      <div className="kiosk-done-icon" aria-hidden="true">
        <svg viewBox="0 0 24 24" fill="none" stroke="#0d7c74" strokeWidth="2.6" strokeLinecap="round" strokeLinejoin="round">
          <path d="M5 12.5l4.5 4.5L19 7.5" />
        </svg>
      </div>
      <h1>Ông/bà đã ký xong {result.forms.length} phiếu</h1>
      <p className="kiosk-lead">
        Mời ông/bà đến <strong>quầy tiếp đón</strong> để nhân viên kiểm tra và xác nhận.
      </p>
      <section className="kiosk-ticket" aria-label="Thông tin đưa nhân viên">
        <div>
          Người bệnh <strong>{result.patientName}</strong>
        </div>
        {result.patientCode && (
          <div>
            Mã y tế <strong>{result.patientCode}</strong>
          </div>
        )}
        <div>
          Số phiếu <strong>{range}</strong>
        </div>
      </section>
      <p className="kiosk-hint">Muốn thay đổi nội dung, ông/bà báo nhân viên tại quầy.</p>
      <div className="kiosk-bottom" style={{ width: '100%', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 'calc(var(--k) * 18)' }}>
        <button type="button" className="kiosk-btn primary block" onClick={onRestart}>
          Về trang đầu
        </button>
        <div className="kiosk-countdown" aria-hidden="true">
          <div style={{ width: `${(left / DONE_SECONDS) * 100}%` }} />
        </div>
        <span className="kiosk-hint">
          Màn hình tự về trang đầu sau <strong>{Math.max(left, 0)} giây</strong> và xóa thông tin của ông/bà khỏi màn hình.
        </span>
      </div>
    </main>
  )
}
