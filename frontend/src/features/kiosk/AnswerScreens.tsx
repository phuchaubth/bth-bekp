import { useQueryClient } from '@tanstack/react-query'
import { ConfigProvider, Form, Modal } from 'antd'
import { useContext, useEffect, useEffectEvent, useId, useRef, useState, useSyncExternalStore, type KeyboardEvent, type ReactNode } from 'react'
import type { ConsentDecision, FingerPosition } from '../../api/consentForms'
import { inLanguage, languageFromAnswer, type FormLanguage, type TemplateBlock } from '../../api/consentTemplates'
import { ApiError } from '../../api/http'
import {
  kioskApi,
  kioskKeys,
  type KioskConfig,
  type KioskIdentityRequest,
  type KioskSubmitResult,
  type KioskTemplate,
} from '../../api/kiosk'
import { Bilingual } from '../consents/Bilingual'
import { DynamicForm, FormLanguagePicker } from '../consents/DynamicForm'
import { OptionNote } from '../consents/OptionNote'
import { choiceTexts, matchesChoice, textWarning, withCurrentChoice } from '../consents/templateLogic'
import { fieldInputMode, fieldKeyboard } from '../consents/fieldKeyboard'
import { fingerprintFieldError } from '../fingerprint/fingerprintErrors'
import {
  captureFailure,
  captureFingerprint,
  checkFingerprintGate,
  HelperError,
  isWindowsDesktop,
} from '../fingerprint/fingerprintHelper'
import { FingerprintCaptureStep, FingerprintConsentStep } from '../fingerprint/FingerprintSteps'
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

/** Dòng trên các lựa chọn có lời giải thích (quyết định 203), theo ngôn ngữ đang xem. */
const optionCount: Record<FormLanguage, (count: number) => string> = {
  vi: (count) => `Có ${count} lựa chọn, ông/bà xem hết rồi hãy chọn.`,
  en: (count) => `There are ${count} options. Please read them all before choosing.`,
}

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
      {/* Khóa nhưng phải dễ đọc, như màn hình ký. */}
      <ConfigProvider theme={{ token: { fontSize: 20, colorTextDisabled: 'rgba(0, 0, 0, 0.82)' } }}>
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
 * Thông báo nằm dưới nội dung: kiosk cầm ngang, hay câu có lựa chọn kèm lời giải thích dài, phải cuộn mới thấy, nên cuộn tới khi có thông
 * báo mới.
 */
function useErrorInView(error: string | null) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (error && box.current && typeof box.current.scrollIntoView === 'function') {
      box.current.scrollIntoView({ block: 'nearest' })
    }
  }, [error])
  return box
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
  const id = useId()
  const question = questions[index]
  const [error, setError] = useState<string | null>(null)
  const errorBox = useErrorInView(error)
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
  const saved = question.kind === 'field' ? values[question.block.key!] : decisions[question.template.id]
  // Quyết định 174: chưa trả lời thì hiện sẵn giá trị mặc định của mẫu (ví dụ trình độ văn hóa 12/12); xóa hết thì để trống.
  const value = saved === undefined && question.kind === 'field' ? (question.block.defaultValue ?? undefined) : saved

  // Trường chọn trong danh sách (quyết định 172): giá trị đầu chọn sẵn, "Khác" mở danh sách các giá trị còn lại.
  const picks = question.kind === 'field' && question.block.type === 'text' && question.block.choices?.length ? question.block.choices : null
  // Danh mục dài (quyết định 190, ví dụ nghề nghiệp): không chọn sẵn, có ô tìm trên danh sách.
  const searching = picks !== null && question.kind === 'field' && question.block.searchList === true
  const [search, setSearch] = useState('')
  const [picking, setPicking] = useState(() => picks !== null && typeof value === 'string' && value !== '' && value !== picks[0])
  const picked = picks ? (typeof value === 'string' && value !== '' ? value : picking || searching ? '' : picks[0]) : undefined

  const next = () => {
    // Bàn phím của máy: câu gõ chữ chuẩn hóa khi xong câu (viết hoa mã, chữ đầu mỗi từ) rồi mới kiểm tra.
    let answer = value
    if (picks) {
      // Quyết định 172: chưa đụng tới câu này thì lấy giá trị mặc định đang được chọn sẵn (ví dụ dân tộc Kinh).
      answer = picked
      if (answer !== saved) {
        set(answer)
      }
    } else if (device && question.kind === 'field' && question.block.type === 'text' && typeof value === 'string') {
      answer = finishedText(question.block, value)
      if (answer !== saved) {
        set(answer)
      }
    } else if (value !== saved) {
      set(value)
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
      // Dòng báo còn đó mà đã cuộn đi chỗ khác thì bấm lần nữa cũng cuộn về (useErrorInView chỉ cuộn khi câu báo đổi).
      errorBox.current?.scrollIntoView?.({ block: 'nearest' })
      return
    }
    if (answer !== saved) {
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
  // Quyết định 171: chỉ nhắc (ví dụ mã thẻ BHYT gõ thiếu ký tự), người bệnh vẫn sang câu sau được.
  const warning = shownBlock ? textWarning(shownBlock, value) : null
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
        <div className="kiosk-choices single" role="radiogroup" aria-label={label}>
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
      // Lựa chọn có lời giải thích (quyết định 203, ví dụ người bệnh trả những khoản nào): mỗi lựa chọn một hàng, lời giải thích trong nút.
      const noted = (block.options ?? []).some((option) => option.note)
      const long = noted || (block.options ?? []).some((option) => option.label.length > 28)
      const choices = (
        <div
          className={`kiosk-choices${long ? ' single' : ''}${noted ? ' noted' : ''}`}
          role={multiple ? 'group' : 'radiogroup'}
          aria-label={block.label ?? block.key}
        >
          {(block.options ?? []).map((option, i) => {
            const isOn = multiple ? (selected as string[]).includes(option.value) : selected === option.value
            const noteId = option.note ? `${id}-${i}` : undefined
            return (
              <button
                key={option.value}
                type="button"
                role={multiple ? undefined : 'radio'}
                aria-checked={multiple ? undefined : isOn}
                aria-pressed={multiple ? isOn : undefined}
                aria-describedby={noteId}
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
                {noteId && <OptionNote id={noteId} text={option.note!} />}
              </button>
            )
          })}
        </div>
      )
      // Kiosk trên điện thoại không đủ chỗ cho mọi lựa chọn kèm lời giải thích: nói trước có mấy lựa chọn để người bệnh cuộn xem hết.
      body = noted ? (
        <>
          <p className="kiosk-hint kiosk-option-count">{optionCount[language](block.options!.length)}</p>
          {choices}
        </>
      ) : (
        choices
      )
    } else if (block.type === 'confirm') {
      body = (
        <div className="kiosk-choices single">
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
    } else if (picks) {
      const texts = choiceTexts[language ?? 'vi']
      const option = (item: string) => (
        <button
          key={item}
          type="button"
          role="radio"
          aria-checked={picked === item}
          className={`kiosk-choice${item === picks[0] && !searching ? '' : ' short'}`}
          onClick={() => {
            if (item === picks[0]) setPicking(false)
            set(item)
            advanceSoon()
          }}
        >
          {picked === item ? '✓ ' : ''}
          {item}
        </button>
      )
      const found = searching ? withCurrentChoice(picks, picked).filter((item) => matchesChoice(item, search)) : []
      body = searching ? (
        <>
          <input
            aria-label={texts.search}
            placeholder={texts.search}
            className="kiosk-input large search"
            inputMode={device ? 'text' : 'none'}
            {...PRIVATE_INPUT}
            enterKeyHint={device ? 'search' : undefined}
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            onKeyDown={(event) => {
              // Phím Tìm của bàn phím máy: đóng bàn phím để thấy danh sách.
              if (device && isEnterKey(event)) {
                event.preventDefault()
                closeDeviceKeyboard()
              }
            }}
          />
          {error && (
            <div className="kiosk-error" role="alert">
              {texts.placeholder}
            </div>
          )}
          <div className={`kiosk-search-list${device ? '' : ' boxed'}`}>
            {found.length > 0 ? (
              <div className="kiosk-choices kiosk-choice-list" role="radiogroup" aria-label={block.label ?? block.key}>
                {found.map(option)}
              </div>
            ) : (
              <p className="kiosk-hint" role="status">
                {texts.notFound}
              </p>
            )}
          </div>
        </>
      ) : (
        <div role="radiogroup" aria-label={block.label ?? block.key}>
          <div className="kiosk-choices">
            {option(picks[0])}
            <button
              type="button"
              role="radio"
              aria-checked={picking}
              className="kiosk-choice"
              onClick={() => {
                if (!picking) {
                  setPicking(true)
                  set('')
                }
              }}
            >
              {picking ? '✓ ' : ''}
              {texts.other}
            </button>
          </div>
          {picking && (
            <>
              {/* Danh sách dài: báo lỗi ngay trên danh sách, không để ở cuối trang. */}
              {error ? (
                <div className="kiosk-error" role="alert">
                  {texts.placeholder}
                </div>
              ) : (
                <p className="kiosk-hint">{texts.placeholder}</p>
              )}
              <div className="kiosk-choices kiosk-choice-list">{picks.slice(1).map(option)}</div>
            </>
          )}
        </div>
      )
      keyboard =
        searching && !device ? (
          <TextKeyboard value={search} onChange={setSearch} variant="text" maxLength={50} doneLabel="Tiếp tục ›" onDone={next} />
        ) : null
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
        {warning && !error && (
          <p className="kiosk-hint" role="status" style={{ color: '#8a5400' }}>
            {warning}
          </p>
        )}
        {error && !picks && (
          <div ref={errorBox} className="kiosk-error" role="alert">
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
        <div className="kiosk-choices single" role="group" aria-label="Thông tin so với lần trước">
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

/** Đang ở bước nào của màn hình ký: ký tay (mặc định), đồng ý lấy dấu vân tay, lấy dấu (quyết định 130). */
type SignMode = 'sign' | 'consent' | 'capture'

/** Như câu máy chủ báo khi chưa bật điểm chỉ (`kiosk.fingerprint_disabled`). */
const FINGERPRINT_OFF_MESSAGE = 'Kiosk chưa bật điểm chỉ. Vui lòng ký tay.'

/** Câu đồng ý đã đổi phiên bản mà kiosk chưa tải được câu mới: không cho đồng ý lại với câu cũ, mời ký tay. */
export const CONSENT_RELOAD_FAILED_MESSAGE = 'Chưa tải được nội dung đồng ý mới. Vui lòng ký tay.'

/** Màn hình ngang: rộng hơn cao. */
const LANDSCAPE = '(orientation: landscape)'

function subscribeLandscape(onChange: () => void) {
  if (typeof window.matchMedia !== 'function') {
    return () => {}
  }
  const query = window.matchMedia(LANDSCAPE)
  query.addEventListener('change', onChange)
  return () => query.removeEventListener('change', onChange)
}

const isLandscape = () => typeof window.matchMedia === 'function' && window.matchMedia(LANDSCAPE).matches

/** Màn hình đang ngang; đổi theo khi xoay màn hình hay đổi cỡ cửa sổ. */
function useLandscape() {
  return useSyncExternalStore(subscribeLandscape, isLandscape, () => false)
}

/**
 * Chiều cao tối đa của khung ký trên kiosk màn hình ngang có thể có nút "Điểm chỉ thay chữ ký" (quyết định 130). Khung ký 5:2 cao
 * theo bề ngang (519px ở 1366×768) nên đẩy "Ký lại" và nút điểm chỉ xuống dưới chân trang; ở đây khung ký chỉ cao bằng phần màn
 * hình còn lại, để thấy hết mà không cuộn, và không thấp hơn 160px để còn chỗ ký. Màn hình ngang thì --k tỉ lệ với chiều cao màn
 * hình, nên phần còn lại tính theo điểm thiết kế: đầu trang, các bước, chân trang, lề và khoảng cách của thân trang, tiêu đề, lời
 * xác nhận có lời gợi ý, phần còn lại của khối ký, nút điểm chỉ và dòng nhắc chiếm 1192 điểm cộng 10px (viền, khoảng cách khung ký
 * với "Ký lại"); mỗi phiếu trong danh sách thêm 118 điểm và 2px viền. Nhiều phiếu thì khung ký thấp dần; tới 160px mà vẫn chưa đủ
 * chỗ thì phải cuộn mới thấy nút. Bàn phím của kiosk đang mở trên màn hình ký (người bệnh tự nhập lời xác nhận) thì màn hình cuộn
 * như trước quyết định 130; đóng bàn phím (chọn một lời gợi ý) thì lại vừa màn hình. Có ảnh khung chữ ký của bệnh viện thì khung
 * giữ tỉ lệ ảnh, hẹp lại theo chiều cao này. Ảnh chữ ký gửi đi theo cỡ khung; máy chủ cắt theo nét ký nên nhận như trước.
 */
function landscapePadHeight(forms: number) {
  return `max(160px, calc(100dvh - var(--k) * ${1192 + 118 * forms} - ${10 + 2 * forms}px))`
}

/**
 * Ký một lần cho cả bộ: xem lại phiếu, chọn lời xác nhận (chữ đỏ đậm), ký vào khung. Kiosk Windows có máy đọc vân tay sẵn sàng thì
 * có thêm nút "Điểm chỉ thay chữ ký" (quyết định 130): đồng ý lấy dấu vân tay, lấy dấu, rồi xác nhận như ký tay.
 */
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
  fingerprintOff = false,
  loopbackGranted = null,
  onFingerprintOff,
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
  /** Lượt này đã thôi điểm chỉ (máy đọc lỗi, máy chủ chưa bật): không mời điểm chỉ nữa (quyết định 130). */
  fingerprintOff?: boolean
  /** Trình duyệt đã cho phép trang kết nối máy kiosk chưa, kiosk hỏi trước khi mở màn hình ký (quyết định 130); null: chưa biết. */
  loopbackGranted?: boolean | null
  /** Báo kiosk thôi điểm chỉ cho tới hết lượt người bệnh này. */
  onFingerprintOff?: () => void
}) {
  const device = useDeviceKeyboard()
  const landscape = useLandscape()
  const queryClient = useQueryClient()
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

  // Điểm chỉ (quyết định 130). Ảnh vân tay chỉ nằm trong bộ nhớ của màn hình này (không lưu vào máy, không ghi nhật ký); lấy lại,
  // đổi ngón, ký tay thay, lưu không thành công hay rời màn hình là xóa.
  const [mode, setMode] = useState<SignMode>('sign')
  const [stepped, setStepped] = useState(false)
  const [helperReady, setHelperReady] = useState(false)
  const [offHere, setOffHere] = useState(false)
  const [consentVersion, setConsentVersion] = useState<string | null>(null)
  const [reloading, setReloading] = useState(false)
  const [finger, setFinger] = useState<FingerPosition>('RightIndex')
  const [picking, setPicking] = useState(false)
  const [mark, setMark] = useState<string | null>(null)
  const [capturing, setCapturing] = useState(false)
  const capture = useRef<AbortController | null>(null)
  /** Lần tải lại câu đồng ý đang chờ (câu đồng ý đã đổi phiên bản); null: không chờ, hoặc người bệnh đã rời bước đồng ý. */
  const consentReload = useRef<object | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const fingerprint = config.fingerprint ?? null
  const fingerprintUsable = fingerprint !== null && !fingerprintOff && !offHere
  const step: SignMode = fingerprint ? mode : 'sign'
  // Chiều cao tối đa của khung ký ở màn hình ngang (quyết định 130), quyết định một lần khi mở màn hình ký, trước khi người bệnh
  // ký được: máy chủ bật điểm chỉ, kiosk Windows, lượt này chưa thôi điểm chỉ và trình duyệt đã cho phép kết nối máy kiosk (biết từ
  // trước; chưa biết thì khung như cũ). Không chờ chương trình điểm chỉ: nút hiện hay ẩn sau đó (máy đọc trả lời hay quá 2 giây,
  // "Ký tay thay", máy đọc lỗi, cấu hình tải lại) thì khung vẫn giữ cỡ, vì nét ký lưu theo tỉ lệ khung, khung đổi cỡ thì nét đã ký
  // bị méo; chỗ của nút cũng giữ từ đầu (kể cả màn hình dọc) để khung không dịch chỗ. Mở lại màn hình ký (quay lại câu hỏi, lượt
  // sau) thì quyết định lại.
  const [padCap] = useState(() =>
    fingerprint !== null && !fingerprintOff && loopbackGranted === true && isWindowsDesktop()
      ? landscapePadHeight(config.templates.length)
      : undefined,
  )
  // Máy chủ tắt điểm chỉ khi đang ở bước điểm chỉ (cấu hình vừa tải lại không còn điểm chỉ): bỏ ảnh, về ký tay; việc lấy dấu đang
  // chạy dừng ở hiệu ứng bên dưới.
  if (!fingerprint && mode !== 'sign') {
    setMode('sign')
    setMark(null)
    setPicking(false)
    setConsentVersion(null)
    setReloading(false)
    setError(FINGERPRINT_OFF_MESSAGE)
  }
  // Thôi điểm chỉ (máy chủ tắt, máy đọc lỗi): bỏ kết quả kiểm tra cũ; bật lại thì phải kiểm tra lại mới có nút.
  if (!fingerprintUsable && helperReady) {
    setHelperReady(false)
  }

  useEffect(
    () => () => {
      saving.current?.abort()
      capture.current?.abort()
      capture.current = null
      reportBusy(false)
    },
    [],
  )
  // Kiểm tra một lần khi mở màn hình ký, không chặn khung ký tay. Chưa đạt điều nào (máy chủ chưa bật, không phải kiosk Windows,
  // trình duyệt chưa được phép, chương trình điểm chỉ không trả lời trong 2 giây, máy đọc chưa sẵn sàng) thì màn hình giữ như cũ.
  useEffect(() => {
    if (!fingerprintUsable) {
      return
    }
    const controller = new AbortController()
    const unlink = abortWith(controller, visitSignal())
    checkFingerprintGate(true, controller.signal).then(
      (gate) => {
        if (!controller.signal.aborted && gate.ok) {
          setHelperReady(true)
        }
      },
      () => {},
    )
    return () => {
      controller.abort()
      unlink()
    }
  }, [fingerprintUsable, visitSignal])
  // Cấu hình mới không còn điểm chỉ: dừng lấy dấu đang chạy.
  useEffect(() => {
    if (!fingerprint) {
      capture.current?.abort()
    }
  }, [fingerprint])
  // Sang bước khác thì đưa con trỏ (trình đọc màn hình) về tiêu đề của bước.
  useEffect(() => {
    if (stepped) {
      heading.current?.focus()
    }
  }, [step, stepped])
  const errorBox = useErrorInView(error)
  // Bàn phím của máy: lời tự nhập chuẩn hóa (dựng sẵn dấu, bỏ dấu cách thừa) như bàn phím của kiosk.
  const statement = choice === CUSTOM_STATEMENT ? (device ? tidyText(custom) : custom.trim()) : choice
  const count = config.templates.length
  const statementReady = !statementConfig?.required || statement.length > 0
  const ready = (step === 'capture' ? mark !== null : hasInk) && statementReady
  /** Có nút "Điểm chỉ thay chữ ký": máy đọc sẵn sàng, lượt này chưa thôi điểm chỉ. */
  const fingerprintOffered = helperReady && fingerprintUsable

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

  const goTo = (next: SignMode) => {
    setStepped(true)
    setMode(next)
  }

  const stopCapture = () => {
    capture.current?.abort()
    capture.current = null
    setCapturing(false)
  }

  /** Thôi điểm chỉ cho tới hết lượt người bệnh này. */
  const turnFingerprintOff = () => {
    setOffHere(true)
    onFingerprintOff?.()
  }

  /** Về khung ký tay: dừng lấy dấu, xóa ảnh vân tay, bỏ kết quả tải lại câu đồng ý đang chờ. */
  const handwrite = (message: string | null = null) => {
    consentReload.current = null
    stopCapture()
    setMark(null)
    setPicking(false)
    setConsentVersion(null)
    setReloading(false)
    setHasInk(false)
    setError(message)
    goTo('sign')
  }

  const startFingerprint = () => {
    // Khung ký tay đóng lại (nét đã ký bị bỏ).
    setHasInk(false)
    setError(null)
    goTo('consent')
  }

  const agree = () => {
    if (!fingerprint || reloading) {
      return
    }
    setConsentVersion(fingerprint.consentVersion)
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

  const takeFingerprint = async () => {
    if (capture.current || busy) {
      return
    }
    const controller = new AbortController()
    capture.current = controller
    const unlink = abortWith(controller, visitSignal())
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
          // Máy đọc hay chương trình điểm chỉ không dùng được: quay về ký tay, không mời điểm chỉ nữa trong lượt này.
          turnFingerprintOff()
          handwrite(message)
        } else {
          setError(message)
        }
      }
    } finally {
      unlink()
      if (capture.current === controller) {
        capture.current = null
        setCapturing(false)
      }
    }
  }

  /** Máy chủ từ chối dấu điểm chỉ: lấy lại dấu, đọc lại câu đồng ý mới, hoặc quay về ký tay. */
  const fingerprintRejected = (failure: unknown): boolean => {
    if (!(failure instanceof ApiError)) {
      return false
    }
    if (failure.code === 'kiosk.fingerprint_consent_outdated') {
      // Câu đồng ý đã đổi phiên bản: tải lại cấu hình rồi mời đọc lại và đồng ý. Tải lại xong mà cấu hình vẫn là phiên bản vừa bị
      // từ chối (tải lại lỗi) thì không cho đồng ý lại với câu cũ: thôi điểm chỉ trong lượt này, về ký tay. Người bệnh đã bấm
      // "Ký tay thay" hay lượt người bệnh đã kết thúc trong lúc tải lại thì bỏ kết quả tải lại.
      const rejected = consentVersion
      const visit = visitSignal()
      const waiting = {}
      consentReload.current = waiting
      setConsentVersion(null)
      setReloading(true)
      const reloaded = () => {
        if (consentReload.current !== waiting || visit?.aborted) {
          return
        }
        consentReload.current = null
        setReloading(false)
        const latest = queryClient.getQueryData<KioskConfig>(kioskKeys.config)?.fingerprint
        if (latest && latest.consentVersion === rejected) {
          turnFingerprintOff()
          handwrite(CONSENT_RELOAD_FAILED_MESSAGE)
        }
      }
      void queryClient.invalidateQueries({ queryKey: kioskKeys.config }).then(reloaded, reloaded)
      setError(failure.message)
      goTo('consent')
      return true
    }
    if (failure.code === 'kiosk.fingerprint_disabled') {
      turnFingerprintOff()
      void queryClient.invalidateQueries({ queryKey: kioskKeys.config })
      handwrite(failure.message)
      return true
    }
    return false
  }

  const submit = async () => {
    const fingerprintMark = step === 'capture' && mark && consentVersion ? { image: mark, finger, consentVersion } : null
    if (!ready || busy || (step === 'capture' ? !fingerprintMark : !pad.current)) {
      return
    }
    const controller = new AbortController()
    saving.current = controller
    const unlink = abortWith(controller, visitSignal())
    setBusy(true)
    onBusyChange?.(true)
    setError(null)
    try {
      const forms = config.templates.map((template) => ({
        templateId: template.id,
        data: answers[template.id] ?? {},
        decision: asksDecision(template) ? (decisions[template.id] ?? null) : null,
      }))
      // Gửi đúng một trong hai: dấu điểm chỉ, hoặc ảnh chữ ký tay.
      const signature = fingerprintMark ? { fingerprint: fingerprintMark } : { image: pad.current?.toPngBase64() ?? '' }
      const result = await kioskApi.submit(
        {
          identity: request,
          phoneNumber: phone || null,
          forms,
          statement,
          ...signature,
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
        if (fingerprintMark) {
          // Lưu không thành công: bỏ ảnh vân tay; muốn gửi lại phải lấy dấu lại (chưa rõ đã lưu hay chưa thì hỏi nhân viên trước).
          setMark(null)
          if (!fingerprintRejected(failure)) {
            // Lỗi 400 về ảnh, ngón tay: báo đúng câu của trường thay cho tiêu đề chung “Dữ liệu không hợp lệ.”.
            setError(fingerprintFieldError(failure) ?? saveErrorMessage(failure))
          }
        } else {
          // Chưa rõ đã lưu hay chưa: xóa chữ ký để lần chạm tiếp theo vào nút không gửi lại ngay (có thể thành hai bộ phiếu);
          // muốn gửi lại thì phải ký lại, sau khi đã hỏi nhân viên.
          if (saveOutcomeUnknown(failure)) {
            pad.current?.clear()
          }
          setError(saveErrorMessage(failure))
        }
        setBusy(false)
        onBusyChange?.(false)
      }
    } finally {
      unlink()
    }
  }

  /** Ô chọn lời xác nhận. `locked` (bước lấy dấu, đang chờ ngón tay hay đang lưu): tạm khóa lời gợi ý, ô tự nhập và bàn phím. */
  const statementBlock = (locked: boolean) =>
    statementConfig && (
      <div className="kiosk-field">
        <span className="label" id="kiosk-statement-label">
          Lời xác nhận của ông/bà {statementConfig.required && <span className="kiosk-required">*</span>}
        </span>
        <div className="kiosk-statement-chips" role="group" aria-labelledby="kiosk-statement-label">
          {[...suggestions, CUSTOM_STATEMENT].map((item) => (
            <button key={item} type="button" aria-pressed={choice === item} disabled={locked} onClick={() => setChoice(item)}>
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
              disabled={locked}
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
            {!device && <TextKeyboard value={custom} onChange={setCustom} maxLength={300} disabled={locked} />}
          </>
        )}
      </div>
    )

  if (step === 'consent' && fingerprint) {
    return (
      <FingerprintConsentStep
        look="kiosk"
        footer={KioskFooter}
        consent={fingerprint}
        headingRef={heading}
        error={error}
        errorRef={errorBox}
        reloading={reloading}
        onAgree={agree}
        onHandwrite={() => handwrite()}
      />
    )
  }

  if (step === 'capture') {
    return (
      <FingerprintCaptureStep
        look="kiosk"
        footer={KioskFooter}
        count={count}
        signerName={signerName}
        finger={finger}
        image={mark}
        statement={statement}
        // Đang chờ ngón tay hay đang lưu: khóa cả lời xác nhận (lúc chờ ngón tay chỉ còn “Ký tay thay” bấm được).
        statementBlock={statementBlock(capturing || busy)}
        missingStatement={mark !== null && !statementReady}
        capturing={capturing}
        saving={busy}
        ready={ready}
        picking={picking}
        error={error}
        headingRef={heading}
        errorRef={errorBox}
        onCapture={() => void takeFingerprint()}
        onTogglePicker={() => setPicking((open) => !open)}
        onFinger={chooseFinger}
        onHandwrite={() => handwrite()}
        onSubmit={() => void submit()}
      />
    )
  }

  return (
    <>
      <main className="kiosk-main">
        <div>
          <h1 ref={heading} tabIndex={stepped ? -1 : undefined}>
            Ký tên cho các phiếu
          </h1>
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

        {statementBlock(false)}

        <div className="kiosk-signature kiosk-bottom">
          {statement && <div className="kiosk-statement">{statement}</div>}
          <SignaturePad
            ref={pad}
            onInkChange={setHasInk}
            aspectRatio="5 / 2"
            // Màn hình ngang có thể có nút điểm chỉ: khung ký thấp lại để thấy cả "Ký lại" và nút điểm chỉ mà không cuộn. Xoay màn
            // hình thì theo màn hình.
            maxFrameHeight={landscape ? padCap : undefined}
            disabled={busy}
          />
          <div className="kiosk-signer">{signerName}</div>
        </div>
        {/* Màn hình ký đã chọn khung thấp cho nút điểm chỉ (padCap): giữ chỗ của nút từ lúc mở, nút chưa có thì ẩn mà vẫn chiếm
            chỗ. Khối ký nằm sát dưới (kiosk-bottom), nên nút hiện ra sau (máy đọc trả lời) hay ẩn đi (máy đọc lỗi, máy chủ tắt) mà
            không giữ chỗ thì khối ký dịch lên xuống, nét đang ký lúc đó bị gãy. */}
        {(fingerprintOffered || padCap !== undefined) && (
          <button
            type="button"
            className="kiosk-btn block"
            disabled={busy || !fingerprintOffered}
            onClick={startFingerprint}
            aria-hidden={fingerprintOffered ? undefined : true}
            tabIndex={fingerprintOffered ? undefined : -1}
            style={fingerprintOffered ? undefined : { visibility: 'hidden' }}
          >
            Điểm chỉ thay chữ ký
          </button>
        )}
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
