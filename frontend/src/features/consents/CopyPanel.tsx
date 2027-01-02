import { Drawer, Grid } from 'antd'
import { useEffect, useEffectEvent, useMemo, useRef, useState, type MouseEvent, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { formStatusLabels, useConsentFormCopy, type ConsentFormListItem, type ConsentFormStatus } from '../../api/consentForms'
import { useEnvironmentLabel } from '../../api/environment'
import { useMaintenanceState } from '../../api/maintenanceStore'
import { useAuth } from '../../auth/authContext'
import { ScreenWatermark } from '../../components/layout/ScreenWatermark'
import { copyContent, excelRow, type CopyContent } from '../../utils/clipboard'
import { errorMessage } from '../../utils/formErrors'
import { formatDate } from '../../utils/format'
import { buildCopyGroups, copySteps, maskedText, stepIds, type CopyField, type CopyStep } from './copyFields'
import { isTypingKey, keyName, useCopySettings, type CopySettings } from './copySettings'
import { CopyShortcutsModal } from './CopyShortcutsModal'
import { useSmallWindow } from './smallWindow'

/** Bấm "Chép tiếp" hai lần sát nhau (rung phím, bấm đúp) chỉ tính một lần, để không bỏ sót một ô. */
const REPEAT_MS = 400
/** Máy quét thẻ gõ cả chuỗi rồi nhấn Enter, các phím cách nhau vài phần nghìn giây: không phải người dùng nhấn phím. */
const SCAN_MS = 150
/** Bấm hai lần chậm (Windows không còn tính là bấm đúp) vào "Chép thông tin": trong khoảng này mà chuột chưa dời thì lần sau không tính. */
const SECOND_CLICK_MS = 1000
const SAME_PLACE_PX = 10
/** Mã ô → nội dung đã chép: phiếu được sửa rồi mở lại thì ô có nội dung khác không còn là đã chép. */
type Copied = Readonly<Record<string, string>>
const NOTHING: Copied = {}
/** Mở khung thì cột trạng thái của danh sách bị khuất, ở cửa sổ nhỏ thì không thấy danh sách: khung tự ghi khi phiếu không dùng được. */
const UNUSABLE = new Set<ConsentFormStatus>(['Draft', 'Cancelled', 'Revoked'])

interface CopyPanelProps {
  /** `null`: vừa tìm hoặc quét người khác, chưa chọn phiếu. */
  form: ConsentFormListItem | null
  /** Tăng mỗi lần bấm "Chép thông tin": tải phiếu, đưa bàn phím về nút "Chép tiếp". */
  opened: number
  /** Lần bấm chuột đã mở khung ở dòng của phiếu. */
  openedBy?: { at: number; x: number; y: number }
  /** Lần chép gần nhất, trang giữ: đổi phiếu, đóng khung rồi mở phiếu khác thì bộ nhớ tạm vẫn là của người bệnh trước, phải nói ra. */
  clip: Clip | null
  onClip: (clip: Clip) => void
  previous?: ConsentFormListItem
  next?: ConsentFormListItem
  onOpen: (form: ConsentFormListItem) => void
  onClose: () => void
}

/**
 * Khung chép thông tin của một phiếu (quyết định 197): bấm ô nào chép ngay ô đó, "Chép tiếp" lần lượt từng ô theo thứ tự màn hình tiếp
 * nhận, chép cả khối, cả phiếu; chỉ chép nội dung, không chép tên ô. Màn hình rộng: cột bên phải danh sách; màn hình hẹp: ngăn kéo; bấm
 * "Cửa sổ nhỏ" thì khung nổi trên phần mềm khác.
 */
export function CopyPanel(props: CopyPanelProps) {
  const { form, opened, clip, onClip, onClose } = props
  const { user } = useAuth()
  const [settings, saveSettings] = useCopySettings(user?.id ?? '')
  const small = useSmallWindow('Chép thông tin phiếu', 400, 640)
  const { notice: maintenance } = useMaintenanceState()
  const environment = useEnvironmentLabel()
  const beside = Grid.useBreakpoint().xl ?? true
  // Ô đã chép của từng phiếu trong lần mở khung này: quay lại phiếu trước thì đi tiếp chỗ đang dở.
  const [progress, setProgress] = useState<Record<string, Copied>>({})
  const { window: smallWindow, close: closeSmall } = small

  // Màn hình bảo trì che trang nhưng không che được cửa sổ nhỏ.
  useEffect(() => {
    if (maintenance) {
      closeSmall()
    }
  }, [maintenance, closeSmall])

  // Chọn phiếu ở trang khi khung đang ở cửa sổ nhỏ: đưa bàn phím sang đó, để Enter chép chứ không bấm lại nút của dòng. Chỉ làm lúc
  // bấm: tới khi dữ liệu về, người dùng có thể đã sang phần mềm khác.
  useEffect(() => {
    smallWindow?.focus()
  }, [opened, smallWindow])

  const place = (panel: ReactNode) => {
    if (smallWindow) {
      return (
        <>
          <aside className="copy-panel copy-panel-away" aria-label="Chép thông tin phiếu">
            <p>Khung chép đang ở cửa sổ nhỏ.</p>
            <button type="button" className="copy-button" onClick={small.close}>
              Đưa khung về trang
            </button>
          </aside>
          {createPortal(
            <div className="copy-window">
              {/* Cửa sổ nằm trên phần mềm khác, không thấy dải báo của trang. */}
              {environment && <p className="copy-environment">{environment}: môi trường kiểm thử, không dùng cho người bệnh thật.</p>}
              {panel}
              <ScreenWatermark />
            </div>,
            smallWindow.document.body,
          )}
        </>
      )
    }
    return beside ? (
      <aside className="copy-panel-side">{panel}</aside>
    ) : (
      // Không phủ mờ danh sách: bấm chuột vào trang để quay lại từ phần mềm khác thì khung vẫn còn. Không trượt ra dần: mỗi lần đổi phiếu
      // lại trượt thì lần bấm sau rơi vào danh sách phía dưới.
      <Drawer
        open
        mask={false}
        motion={{}}
        autoFocus={false}
        size={Math.min(440, window.innerWidth)}
        closable={false}
        onClose={onClose}
        styles={{ body: { padding: 0 } }}
      >
        {panel}
      </Drawer>
    )
  }

  if (!form) {
    // Màn hình hẹp: ngăn kéo che mất danh sách đang phải chọn dòng.
    if (!smallWindow && !beside) {
      return null
    }
    return place(
      <section className="copy-panel copy-waiting" aria-label="Chép thông tin phiếu">
        <p>Bấm “Chép thông tin” ở dòng của phiếu cần chép.</p>
        {clip && <p className="copy-status copy-stale">{leftover(clip)}</p>}
        <button type="button" className="copy-button" onClick={onClose}>
          Đóng khung
        </button>
      </section>,
    )
  }

  return (
    <CopySession
      key={form.id}
      {...props}
      form={form}
      settings={settings}
      onSettings={saveSettings}
      copied={progress[form.id] ?? NOTHING}
      onCopied={(values, latest) => {
        setProgress((current) => ({ ...current, [form.id]: { ...current[form.id], ...values } }))
        onClip(latest)
      }}
      small={small}
      place={place}
    />
  )
}

export interface Clip {
  formId: string
  patientName: string
  label: string
}

const leftover = (clip: Clip) => `Bộ nhớ tạm vẫn là ${clip.label} của ${clip.patientName}.`

interface CopySessionProps extends Omit<CopyPanelProps, 'onClip'> {
  form: ConsentFormListItem
  settings: CopySettings
  onSettings: (settings: CopySettings) => void
  /** Các ô đã chép của phiếu này. */
  copied: Copied
  /** Các ô vừa chép. */
  onCopied: (values: Copied, clip: Clip) => void
  small: ReturnType<typeof useSmallWindow>
  /** Đặt khung vào cột bên phải, ngăn kéo hoặc cửa sổ nhỏ. */
  place: (panel: ReactNode) => ReactNode
}

/** Khung của một phiếu: đổi sang phiếu khác là bắt đầu lại (chỗ đang chọn, số đang che). */
function CopySession({ form, opened, openedBy, previous, next, onOpen, onClose, settings, onSettings, copied, clip, onCopied, small, place }: CopySessionProps) {
  const { data, isPending, isError, error, refetch } = useConsentFormCopy(form.id, opened)
  const groups = useMemo(() => (data ? buildCopyGroups(data) : []), [data])
  const steps = useMemo(() => copySteps(groups), [groups])
  const done = new Set(steps.filter((step) => copied[step.id] === step.value).map((step) => step.id))
  /** Mã của ô người dùng đang tới (không phải số thứ tự: tải lại phiếu có thể thêm, bớt ô phía trước); `null`: ô đầu tiên chưa chép. */
  const [picked, setPicked] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [revealed, setRevealed] = useState(false)
  const [choosingKeys, setChoosingKeys] = useState(false)
  const root = useRef<HTMLElement>(null)
  // Giữ trong state chứ không phải ref: ngăn kéo gắn nội dung sau một nhịp, nút có mặt rồi mới chọn được.
  const [nextButton, setNextButton] = useState<HTMLButtonElement | null>(null)
  const lastNext = useRef(-REPEAT_MS)
  /** Chữ vừa gõ gần nhất và trang nhận chữ đó: đồng hồ sự kiện của trang và của cửa sổ nhỏ khác nhau, không trừ cho nhau được. */
  const typed = useRef<{ doc: Document | null; at: number }>({ doc: null, at: 0 })
  const firstLeft = steps.findIndex((step) => !done.has(step.id))
  const pickedAt = steps.findIndex((step) => step.id === picked)
  const position = pickedAt >= 0 ? pickedAt : firstLeft < 0 ? steps.length : firstLeft
  const current: CopyStep | undefined = steps[position]
  const shown = (step: CopyStep) => (revealed ? step.value : maskedText(step))

  // Mở khung là nút "Chép tiếp" được chọn sẵn: nhấn Enter chép được ngay. Đổi chỗ đặt khung, đặt phím tắt xong cũng chọn lại; phiếu
  // tải chậm mà người dùng đã sang gõ ở ô tìm thì để yên.
  const ready = data !== undefined
  useEffect(() => {
    if (nextButton && !choosingKeys && !nextButton.ownerDocument.activeElement?.matches('input, textarea')) {
      nextButton.focus({ preventScroll: true })
      // Phía trên trang có băng UAT, băng thông báo thì cuộn vừa đủ để thấy cả khung.
      root.current?.scrollIntoView?.({ block: 'nearest' })
    }
  }, [opened, ready, nextButton, choosingKeys])

  // Ô kế tiếp luôn nằm trong tầm mắt.
  useEffect(() => {
    root.current?.querySelector('[aria-current="true"]')?.scrollIntoView?.({ block: 'nearest' })
  }, [position, small.window])

  const copy = async (doc: Document, content: CopyContent, ids: string[], label: string, walking = false) => {
    if (!(await copyContent(doc, content))) {
      setFailure('Trình duyệt chưa cho chép. Bấm lại một lần nữa.')
      return
    }
    // Lùi về ô đã có dấu ✓ rồi "Chép tiếp" (dán nhầm ô, phần mềm kia bị xóa trắng) là nhập lại từ đó: sang ô liền sau, không nhảy qua các
    // ô đã chép. Bấm riêng một ô đã chép thì chỉ chép lại ô đó rồi về chỗ đang dở; phiếu đã chép hết thì không còn chỗ nào dở.
    const again = ids.every((id) => done.has(id)) && (walking || steps.every((step) => done.has(step.id)))
    const last = steps.findIndex((step) => step.id === ids.at(-1))
    const following = steps.findIndex((step, index) => index > last && (again || !done.has(step.id)))
    setPicked(steps[following]?.id ?? null)
    setFailure(null)
    const values = Object.fromEntries(steps.filter((step) => ids.includes(step.id)).map((step) => [step.id, step.value]))
    onCopied(values, { formId: form.id, patientName: data?.patient.fullName ?? form.patientName, label })
  }

  const copyOne = (doc: Document, field: CopyField, walking = false) =>
    void copy(doc, { text: field.value }, stepIds(field), field.label, walking)

  const copyMany = (doc: Document, fields: CopyField[], label: string) => {
    const content = settings.layout === 'row' ? excelRow(fields.map((field) => field.value)) : { text: fields.flatMap((field) => field.value || []).join('\n') }
    const ids = fields.filter((field) => field.value).flatMap(stepIds)
    if (ids.length > 0) {
      void copy(doc, content, ids, label)
    }
  }

  const copyNext = (doc: Document) => {
    const now = performance.now()
    const repeated = now - lastNext.current < REPEAT_MS
    if (current) {
      lastNext.current = now
      if (!repeated) {
        copyOne(doc, current, true)
      }
    }
  }

  /** Việc của phím tắt đã đặt; phiếu này không có ô đó hoặc ô để trống thì báo, không chép. */
  const run = (doc: Document, action: string) => {
    const [kind, id] = action.split(':')
    if (kind === 'next') {
      copyNext(doc)
    } else if (kind === 'all') {
      copyMany(doc, groups.flatMap((group) => group.fields), 'cả phiếu')
    } else if (kind === 'group') {
      const group = groups.find((item) => item.id === id)
      if (group?.fields.some((field) => field.value)) {
        copyMany(doc, group.fields, `khối ${group.title}`)
      } else {
        setFailure(`Phiếu này không có nội dung khối ${group ? group.title : 'của phím vừa nhấn'}. Chưa chép gì.`)
      }
    } else {
      const field = groups.flatMap((group) => group.fields.flatMap((item) => [item, ...(item.parts ?? [])])).find((item) => item.id === id)
      if (field?.value) {
        copyOne(doc, field)
      } else {
        setFailure(`Phiếu này không có ${field ? field.label : 'ô của phím vừa nhấn'}. Chưa chép gì.`)
      }
    }
  }

  const onKeyDown = useEffectEvent((event: KeyboardEvent) => {
    const target = event.target as Element
    const doc = target.ownerDocument
    // Đang ở trong khung, hoặc vừa bấm vào chỗ trống (trang, ngăn kéo chứa khung nhận phím).
    const here = root.current !== null && (root.current.contains(target) || target.contains(root.current))
    const name = keyName(event)
    const typing = event.key.length === 1 && !event.ctrlKey && !event.altKey && !event.metaKey
    const scanning = typed.current.doc === doc && event.timeStamp - typed.current.at < SCAN_MS
    if (typing) {
      typed.current = { doc, at: event.timeStamp }
    }
    if (!name || event.defaultPrevented || event.isComposing || !ready || (!here && target.closest('[role="dialog"]'))) {
      return
    }
    const editing = target.closest('input, textarea, select, [contenteditable="true"]') !== null
    const onControl = target.closest('a, button, input, textarea, select, [role="button"], [role="combobox"]') !== null
    const action = Object.entries(settings.keys).find(([, key]) => key === name)?.[0]
    let handle: (() => void) | undefined
    if (scanning && !editing && (typing || name === 'Enter')) {
      // Quét thẻ khi chưa bấm "Quét CCCD": không để chuỗi vừa quét chép hộ các ô của người đang mở.
      handle = () => undefined
    } else if (action) {
      handle = editing && isTypingKey(name) ? undefined : () => run(doc, action)
    } else if (name === 'Enter' && (!onControl || target === nextButton)) {
      handle = () => copyNext(doc)
    } else if (name === 'Ctrl+C' && !editing && here && (doc.getSelection()?.isCollapsed ?? true)) {
      // Quen tay Ctrl+C mà không bôi chữ nào: chép ô kế tiếp.
      handle = () => copyNext(doc)
    } else if ((name === 'ArrowDown' || name === 'ArrowUp') && !editing && here) {
      handle = () => setPicked(steps[Math.min(Math.max(position + (name === 'ArrowDown' ? 1 : -1), 0), steps.length - 1)]?.id ?? null)
    } else if (name === 'Escape' && doc === document && !editing && here) {
      handle = onClose
    }
    if (handle) {
      event.preventDefault()
      // Giữ phím: chỉ mũi tên đi tiếp.
      if (!event.repeat || name.startsWith('Arrow')) {
        handle()
      }
    }
  })

  // Phím chạy ở trang và ở cửa sổ nhỏ, cửa sổ nào đang được chọn cũng được.
  useEffect(() => {
    const listen = (event: KeyboardEvent) => onKeyDown(event)
    const documents = [document, small.window?.document].filter((doc) => doc !== undefined)
    documents.forEach((doc) => doc.addEventListener('keydown', listen))
    return () => documents.forEach((doc) => doc.removeEventListener('keydown', listen))
  }, [small.window])

  /** Bấm chuột xong thì bàn phím về nút "Chép tiếp". Bấm đúp chỉ tính một lần, nhưng lần sau cũng đã chọn nút dưới con trỏ. */
  const click = (handle: (doc: Document) => void) => (event: MouseEvent<HTMLElement>) => {
    if (event.detail <= 1) {
      handle(event.currentTarget.ownerDocument)
    }
    if (event.detail > 0) {
      nextButton?.focus({ preventScroll: true })
    }
  }

  const keyOf = (action: string) => settings.keys[action] && <kbd>{settings.keys[action]}</kbd>
  const row = (step: CopyStep, copied: boolean, part = false) => (
    <button
      key={step.id}
      type="button"
      // Các ô này đã tới được bằng ↑ ↓ rồi Enter: bớt hai chục chặng Tab.
      tabIndex={steps.includes(step) ? -1 : undefined}
      className={`copy-row${part ? ' copy-part' : ''}${copied ? ' copy-done' : ''}`}
      aria-current={current?.id === step.id || undefined}
      onClick={click((doc) => copyOne(doc, step))}
    >
      <span className="copy-label">{step.label}</span>
      <span className="copy-value">{shown(step)}</span>
      {keyOf(`field:${step.id}`)}
      <span className="copy-mark">{copied && <span role="img" aria-label="Đã chép">✓</span>}</span>
    </button>
  )

  const patient = data?.patient
  /** Bộ nhớ tạm còn giữ nội dung chép từ phiếu khác, hoặc từ lần mở khung trước. */
  const stale = clip !== null && (clip.formId !== form.id || done.size === 0)
  const status =
    failure ??
    (!clip
      ? 'Nhấn Enter hoặc Ctrl + C để chép ô này, ↑ ↓ để đổi ô, hoặc bấm vào ô cần chép.'
      : stale
        ? leftover(clip)
        : `Vừa chép: ${clip.label} (${done.size}/${steps.length} ô)`)
  const panel = (
    <section
      ref={root}
      className="copy-panel"
      aria-label={`Chép thông tin phiếu ${form.formNo}`}
      // Bấm nút nào trong khung thì bàn phím về "Chép tiếp", không ở lại ô tìm của trang: Enter sau đó sẽ gửi tìm kiếm. Bấm chuột phải, hay
      // nhấn giữ rồi trượt ra ngoài, cũng không được chọn ô dưới con trỏ: Enter sẽ chép ô ấy thay vì chép tiếp.
      onMouseDown={(event) => {
        if ((event.target as Element).closest('button')) {
          event.preventDefault()
          nextButton?.focus({ preventScroll: true })
        }
      }}
      // Khung vừa hiện ra ngay dưới con trỏ: lần bấm thứ hai vào chỗ cũ sẽ trúng một ô, hoặc trúng ‹ › mà sang người khác.
      onClickCapture={(event) => {
        const { at, x, y } = openedBy ?? { at: -Infinity, x: 0, y: 0 }
        if (event.detail > 0 && performance.now() - at < SECOND_CLICK_MS && Math.hypot(event.clientX - x, event.clientY - y) < SAME_PLACE_PX) {
          event.stopPropagation()
        }
      }}
    >
      <header className="copy-head">
        <div className="copy-title">
          <div>
            <h2>{patient?.fullName ?? form.patientName}</h2>
            <p>
              {patient && `Sinh ${formatDate(patient.dateOfBirth)} · `}
              {form.formNo}
              {data && UNUSABLE.has(data.status) && <strong className="copy-flag">{formStatusLabels[data.status]}</strong>}
            </p>
          </div>
          <button type="button" className="copy-button copy-icon" aria-label="Đóng khung chép" title="Đóng" onClick={click(onClose)}>
            ×
          </button>
        </div>
        <button
          ref={setNextButton}
          type="button"
          className="copy-next"
          aria-disabled={!current}
          onClick={(event) => event.detail <= 1 && copyNext(event.currentTarget.ownerDocument)}
        >
          {current ? (
            <>
              <span className="copy-next-text">
                Chép tiếp: {current.label}
                <span className="copy-next-value">{shown(current)}</span>
              </span>
              <kbd>Enter</kbd>
            </>
          ) : (
            <span>{ready ? 'Đã chép hết phiếu này' : isError ? 'Chưa mở được phiếu' : 'Đang tải phiếu…'}</span>
          )}
        </button>
        <p role="status" className={`copy-status${failure ? ' copy-failed' : stale ? ' copy-stale' : ''}`}>
          {status}
        </p>
        {patient && patient.fullName.toLocaleUpperCase('vi') !== form.patientName.toLocaleUpperCase('vi') && (
          <p className="copy-status">Hồ sơ hiện nay ghi tên {form.patientName}; khung này chép theo phiếu.</p>
        )}
      </header>
      <div className="copy-body" aria-busy={isPending}>
        {isError && (
          <div role="alert" className="copy-error">
            <p>{errorMessage(error)}</p>
            <button type="button" className="copy-button" onClick={() => void refetch()}>
              Thử lại
            </button>
          </div>
        )}
        {groups.map((group) => {
          const filled = group.fields.filter((field) => field.value)
          // Khối không hỏi trên phiếu này (người nhà cũng là người liên hệ khẩn cấp): không hiện tiêu đề trống.
          return filled.length + group.empty.length === 0 ? null : (
            <section key={group.id} aria-label={group.title}>
              <div className="copy-group">
                <h3>{group.title}</h3>
                {keyOf(`group:${group.id}`)}
                {filled.length > 0 && (
                  <button type="button" className="copy-button" onClick={click((doc) => copyMany(doc, group.fields, `khối ${group.title}`))}>
                    Chép cả khối
                  </button>
                )}
              </div>
              {filled.map((field) => [
                row(field, stepIds(field).every((id) => done.has(id))),
                ...(field.parts ?? []).map((part) => row(part, done.has(part.id), true)),
              ])}
              {group.empty.length > 0 && <p className="copy-empty">Chưa có: {group.empty.join(', ')}.</p>}
            </section>
          )
        })}
      </div>
      <footer className="copy-foot">
        <button
          type="button"
          className="copy-button"
          disabled={!ready}
          onClick={click((doc) => copyMany(doc, groups.flatMap((group) => group.fields), 'cả phiếu'))}
        >
          Chép cả phiếu
        </button>
        {keyOf('all')}
        <label>
          Kiểu chép khối{' '}
          <select
            value={settings.layout}
            onChange={(event) => {
              onSettings({ ...settings, layout: event.target.value as CopySettings['layout'] })
              nextButton?.focus({ preventScroll: true })
            }}
          >
            <option value="lines">Mỗi ô một dòng</option>
            <option value="row">Một hàng Excel</option>
          </select>
        </label>
        <span className="copy-tools">
          <button type="button" className="copy-button" aria-pressed={revealed} disabled={!ready} onClick={click(() => setRevealed(!revealed))}>
            {revealed ? 'Che số' : 'Hiện đủ số'}
          </button>
          {!small.window && (
            <button type="button" className="copy-button" disabled={!ready} onClick={click(() => setChoosingKeys(true))}>
              Phím tắt
            </button>
          )}
          {small.supported && (
            <button type="button" className="copy-button" onClick={click(() => (small.window ? small.close() : void small.open()))}>
              {small.window ? 'Về trang' : 'Cửa sổ nhỏ'}
            </button>
          )}
          <button type="button" className="copy-button copy-icon" aria-label="Phiếu trước" title={previous?.patientName} disabled={!previous} onClick={click(() => previous && onOpen(previous))}>
            ‹
          </button>
          <button type="button" className="copy-button copy-icon" aria-label="Phiếu sau" title={next?.patientName} disabled={!next} onClick={click(() => next && onOpen(next))}>
            ›
          </button>
        </span>
        {small.refused && <p className="copy-failed">Trình duyệt chưa cho mở cửa sổ nhỏ. Bấm lại một lần nữa.</p>}
      </footer>
    </section>
  )

  return (
    <>
      {place(panel)}
      <CopyShortcutsModal open={choosingKeys} groups={groups} keys={settings.keys} onChange={(keys) => onSettings({ ...settings, keys })} onClose={() => setChoosingKeys(false)} />
    </>
  )
}
