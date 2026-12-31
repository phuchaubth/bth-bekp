import { DownloadOutlined, EditOutlined, FolderOpenOutlined, ReloadOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  DatePicker,
  Flex,
  Form,
  Input,
  Modal,
  Progress,
  Segmented,
  Select,
  Table,
  Tag,
  Tooltip,
  Typography,
  type TableColumnsType,
} from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useEffect, useEffectEvent, useMemo, useRef, useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import { useConsentTemplates } from '../../api/consentTemplates'
import {
  PATIENT_CODE_FILL_BATCH,
  pdfExportApi,
  pdfExportKeys,
  usePdfExportList,
  usePdfFileNameRule,
  type PdfExportFilter,
  type PdfExportItem,
  type PdfExportKind,
  type PdfFileNameRule,
} from '../../api/pdfExport'
import { useAuth } from '../../auth/authContext'
import { hasAnyPermission, Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { applyServerFieldErrors, errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { ASSESSMENT_PERMISSIONS, assessmentDetailPath } from '../assessments/assessmentAccess'
import { formPath } from '../consents/formPaths'
import { canPickFolder, exportToFolder, isAbort, pickFolder, type FolderExportOutcome, type FolderExportResult } from './folderExport'

/** Đường dẫn trang xuất PDF phiếu đã ký ra thư mục (quyết định 113). */
export const PDF_EXPORT_PATH = '/xuat-pdf'

/** Khác biệt giữa hai loại phiếu trên trang (quyết định 142); mọi thao tác xuất giống nhau. */
const kinds: Record<PdfExportKind, { label: string; detailPath: (item: PdfExportItem) => string; privacy: string }> = {
  consent: {
    label: 'Phiếu đăng ký khám, cam kết nhập viện',
    detailPath: (item) => formPath(item.templateCode, item.formId),
    // Quyết định 130, 132: phiếu người bệnh điểm chỉ có ảnh vân tay trong PDF; file xuất ra không mã hóa.
    privacy:
      'PDF xuất ra có thể có ảnh điểm chỉ của người bệnh (dữ liệu sinh trắc học). Chỉ lưu vào thư mục đã phân quyền, không chép ra USB.',
  },
  assessment: {
    label: 'Phiếu nhận định ngoại trú',
    detailPath: (item) => assessmentDetailPath(item.formId),
    privacy: 'PDF xuất ra có thông tin sức khỏe của người bệnh. Chỉ lưu vào thư mục đã phân quyền, không chép ra USB.',
  },
}

/** Loại phiếu đang xem: tất cả (mặc định, quyết định 187) hoặc một loại. */
type KindView = 'all' | PdfExportKind

const kindViews: { value: KindView; label: string }[] = [
  { value: 'all', label: 'Tất cả phiếu' },
  { value: 'consent', label: kinds.consent.label },
  { value: 'assessment', label: kinds.assessment.label },
]

const allKindsPrivacy =
  'PDF xuất ra có thông tin sức khỏe, có thể có ảnh điểm chỉ của người bệnh (dữ liệu sinh trắc học). Chỉ lưu vào thư mục đã phân quyền, không chép ra USB.'

/** Tham số trên địa chỉ trang để mở thẳng một loại phiếu. */
const KIND_PARAM = 'loai'
const kindParams: Record<PdfExportKind, string> = { consent: 'dang-ky', assessment: 'nhan-dinh' }

/** Phiếu kèm loại, để gọi đúng API của loại đó. */
interface ExportItem extends PdfExportItem {
  kind: PdfExportKind
}

/** Phiếu đã xuất và file đã xuất còn đúng (chưa ký lại sau đó). */
const isExported = (item: PdfExportItem) => !!item.lastExportedAtUtc && !item.exportOutdated

/** Phiếu xuất được: có tên file theo quy tắc và PDF đã ký. */
const isExportable = (item: PdfExportItem) => !!item.fileName && !!item.sha256

/** Lọc theo trạng thái xuất (quyết định 114); mặc định chỉ phiếu chưa xuất. */
type ExportedView = 'false' | 'true' | 'all'

const exportedViews: { value: ExportedView; label: string }[] = [
  { value: 'false', label: 'Chưa xuất' },
  { value: 'true', label: 'Đã xuất' },
  { value: 'all', label: 'Tất cả' },
]

const emptyTexts: Record<ExportedView, string> = {
  false: 'Không có phiếu hoàn tất chưa xuất trong khoảng ngày này.',
  true: 'Không có phiếu đã xuất trong khoảng ngày này.',
  all: 'Không có phiếu hoàn tất trong khoảng ngày này.',
}

/** Lý do hiện trên các phiếu chưa gửi lấy mã y tế khi HIS không phản hồi (giống câu máy chủ trả cho phiếu cùng lần gửi). */
const HisUnavailableProblem = 'Hồ sơ người bệnh chưa có mã y tế; chưa lấy được mã từ HIS (HIS không phản hồi). Bấm Tải lại sau ít phút.'

/** Số phiếu tối đa liệt kê trong hộp xác nhận xuất lại. */
const MaxListedReexports = 10

/** Nơi ghi file của phiếu trong thư mục đã chọn (chữ thường: Windows không phân biệt hoa thường). */
const pathKey = (item: PdfExportItem) => `${item.folder}\\${item.fileName ?? ''}`.toLocaleLowerCase('vi')

/** Xem trước tên file của quy tắc đang sửa: thay mỗi trường bằng giá trị mẫu (máy chủ kiểm tra quy tắc khi lưu). */
function previewName(rule: string, placeholders: PdfFileNameRule['placeholders']): string {
  const examples = new Map(placeholders.map((p) => [p.token.toLowerCase(), p.example]))
  return `${rule.trim().replace(/\{[^{}]*\}/g, (token) => examples.get(token.toLowerCase()) ?? token)}.pdf`
}

interface ExportRun {
  folderName: string
  items: ExportItem[]
  results: Map<string, FolderExportResult>
  running: boolean
  stopping: boolean
  stoppedReason: string | null
}

/**
 * Quyết định 113 (thay gửi PDF lên EMR của quyết định 111): xuất PDF phiếu đã ký ra một thư mục người dùng chọn, tên file theo quy
 * tắc cấu hình. Lọc phiếu hoàn tất theo ngày, mẫu, khoa; chọn thư mục rồi xuất hàng loạt. File đã có của cùng phiếu không ghi lại, tên
 * trùng với file khác thì thêm _2, _3… Quyết định 114: mỗi mẫu một thư mục con đặt tên theo mã mẫu; máy chủ ghi nhận phiếu đã xuất,
 * mặc định chỉ hiện phiếu chưa xuất; chọn cả phiếu đã xuất thì hỏi trước khi xuất lại. Quyết định 127: phiếu đã gắn lượt tiếp nhận mà hồ
 * sơ người bệnh chưa có mã y tế thì trang tự lấy mã người bệnh của lượt đó trên HIS (mỗi phiếu một lần, bấm Tải lại để thử lại), xong
 * thì tải lại danh sách; phiếu chưa lấy được hiện lý do. Rời trang thì dừng lấy mã (hủy lần gửi đang chạy, không gửi tiếp, không báo).
 * Quyết định 142: tài khoản xem được phiếu nhận định ngoại trú chọn thêm được loại phiếu này ở đầu trang. Quyết định 187: các tài khoản
 * đó mặc định thấy mọi loại phiếu trong một danh sách.
 */
export function PdfExportPage() {
  const { hasPermission } = useAuth()
  const [params, setParams] = useSearchParams()
  const canExportAssessments = hasAnyPermission(ASSESSMENT_PERMISSIONS, hasPermission)
  const requested = (Object.keys(kinds) as PdfExportKind[]).find((kind) => kindParams[kind] === params.get(KIND_PARAM))
  const kindView: KindView = canExportAssessments ? (requested ?? 'all') : 'consent'
  const switcher = canExportAssessments && (
    <div style={{ marginBottom: 16, overflowX: 'auto' }}>
      <Segmented<KindView>
        aria-label="Loại phiếu"
        value={kindView}
        options={kindViews}
        onChange={(value) => setParams(value === 'all' ? {} : { [KIND_PARAM]: kindParams[value] }, { replace: true })}
      />
    </div>
  )
  // Đổi loại phiếu là làm lại từ đầu: bộ lọc, phiếu đã chọn, việc lấy mã y tế của loại cũ không còn dùng.
  return <PdfExportContent key={kindView} kindView={kindView} switcher={switcher} />
}

function PdfExportContent({ kindView, switcher }: { kindView: KindView; switcher: ReactNode }) {
  const { user, hasPermission } = useAuth()
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const scopeAll = hasPermission(Permissions.ScopeAllDepartments)
  const canEditRule = hasPermission(Permissions.SettingsManage)
  // Quyết định 41: tài khoản thuộc nhiều khoa chọn được từng khoa của mình.
  const myDepartments = accountDepartments(user)
  const templates = useConsentTemplates(true, kindView === 'consent' && hasPermission(Permissions.TemplatesRead))
  const departments = useDepartments(false)
  const [filter, setFilter] = useState<PdfExportFilter>({ exported: 'false' })
  // null: chọn mọi phiếu xuất được của danh sách (mặc định); đổi bộ lọc thì chọn lại tất cả.
  const [selected, setSelected] = useState<string[] | null>(null)
  const [run, setRun] = useState<ExportRun | null>(null)
  const [confirmingReexport, setConfirmingReexport] = useState(false)
  const [editingRule, setEditingRule] = useState(false)
  const stopRef = useRef(false)
  // Quyết định 127: phiếu đã gửi lấy mã y tế (không gửi lại tới khi bấm Tải lại), các lần gửi chạy nối tiếp nhau và dừng khi rời trang.
  const fillAttempted = useRef(new Set<string>())
  const fillQueue = useRef(Promise.resolve())
  const fillAbort = useRef<AbortController | null>(null)
  const [fillRound, setFillRound] = useState(0)
  const [filling, setFilling] = useState<ReadonlySet<string>>(() => new Set())
  const [codeProblems, setCodeProblems] = useState<ReadonlyMap<string, string>>(() => new Map())
  const consents = usePdfExportList('consent', filter, kindView !== 'assessment')
  const assessments = usePdfExportList('assessment', filter, kindView !== 'consent')
  const lists = kindView === 'all' ? [consents, assessments] : [kindView === 'consent' ? consents : assessments]
  const rule = usePdfFileNameRule()
  const supported = canPickFolder()

  // Chờ đủ các loại rồi mới hiện, để không xuất thiếu một loại; đang tải bộ lọc mới thì chưa cho xuất danh sách cũ.
  const loading = lists.some((list) => list.isPending)
  const stale = lists.some((list) => list.isPlaceholderData)
  const failed = lists.filter((list) => list.isError)
  const range = lists.find((list) => list.data)?.data
  const truncated = lists.find((list) => list.data?.truncated)?.data
  const consentItems = kindView === 'assessment' || loading ? undefined : consents.data?.items
  const assessmentItems = kindView === 'consent' || loading ? undefined : assessments.data?.items
  const items = useMemo<ExportItem[]>(() => {
    const merged = [
      ...(consentItems ?? []).map((item): ExportItem => ({ ...item, kind: 'consent' })),
      ...(assessmentItems ?? []).map((item): ExportItem => ({ ...item, kind: 'assessment' })),
    ]
    // Máy chủ trả từng loại theo thứ tự hoàn tất; gộp lại vẫn theo thứ tự đó.
    return consentItems && assessmentItems
      ? merged.sort((a, b) => Date.parse(a.completedAtUtc) - Date.parse(b.completedAtUtc))
      : merged
  }, [consentItems, assessmentItems])
  const exportable = items.filter(isExportable)
  const chosenIds = new Set(selected ?? exportable.map((item) => item.formId))
  const chosen = exportable.filter((item) => chosenIds.has(item.formId))
  const reexports = chosen.filter(isExported)
  const problems = items.length - exportable.length
  const view: ExportedView = filter.exported ?? 'all'

  // Tên trùng trong cùng thư mục con (Windows không phân biệt hoa thường): khi xuất, file sau được thêm _2, _3…
  const duplicateNames = useMemo(() => {
    const counts = new Map<string, number>()
    for (const item of items) {
      if (item.fileName) {
        const key = pathKey(item)
        counts.set(key, (counts.get(key) ?? 0) + 1)
      }
    }
    return new Set([...counts].filter(([, count]) => count > 1).map(([name]) => name))
  }, [items])

  // Lấy mã y tế từ HIS theo từng lô; HIS không phản hồi thì dừng, các phiếu còn lại báo lý do. Điền được thì tải lại danh sách.
  // Đã rời trang (signal bị hủy) thì không gửi lô sau, không báo gì.
  const fillPatientCodes = async (pending: ExportItem[], signal: AbortSignal) => {
    const batches = (Object.keys(kinds) as PdfExportKind[]).flatMap((kind) => {
      const formIds = pending.filter((item) => item.kind === kind).map((item) => item.formId)
      return Array.from({ length: Math.ceil(formIds.length / PATIENT_CODE_FILL_BATCH) }, (_, index) => ({
        kind,
        formIds: formIds.slice(index * PATIENT_CODE_FILL_BATCH, (index + 1) * PATIENT_CODE_FILL_BATCH),
      }))
    })
    const problems = new Map<string, string>()
    let updated = 0
    try {
      for (let index = 0; index < batches.length && !signal.aborted; index += 1) {
        const result = await pdfExportApi.fillPatientCodes(batches[index].kind, batches[index].formIds, signal)
        updated += result.updated
        for (const { formId, problem } of result.problems) {
          problems.set(formId, problem)
        }
        if (result.hisUnavailable) {
          for (const formId of batches.slice(index + 1).flatMap((batch) => batch.formIds)) {
            problems.set(formId, HisUnavailableProblem)
          }
          break
        }
      }
    } catch (error) {
      if (!signal.aborted) {
        message.error(`Chưa lấy được mã y tế từ HIS: ${errorMessage(error)}`)
      }
    }
    if (signal.aborted) {
      return
    }
    const sent = new Set(pending.map((item) => item.formId))
    setFilling((current) => new Set([...current].filter((formId) => !sent.has(formId))))
    setCodeProblems((current) => new Map([...current, ...problems]))
    if (updated > 0) {
      message.success(`Đã cập nhật mã y tế từ HIS cho ${updated} hồ sơ người bệnh.`)
      void queryClient.invalidateQueries({ queryKey: pdfExportKeys.lists() })
    }
  }

  // Gửi lấy mã cho các phiếu cần mà chưa gửi; các lần gửi chạy nối tiếp nhau. Phiếu được đánh dấu đang lấy ngay khi xếp hàng, để
  // bấm Tải lại lúc phiếu còn chờ lượt không gửi lại phiếu đó.
  const fillPending = useEffectEvent(() => {
    const signal = fillAbort.current?.signal
    const pending = items.filter((item) => item.canFillPatientCode && !fillAttempted.current.has(item.formId))
    if (!signal || pending.length === 0) {
      return
    }
    for (const { formId } of pending) {
      fillAttempted.current.add(formId)
    }
    setFilling((current) => new Set([...current, ...pending.map((item) => item.formId)]))
    fillQueue.current = fillQueue.current.then(() => fillPatientCodes(pending, signal))
  })

  // Rời trang: hủy lần lấy mã đang gửi và các lần đang chờ; vào lại trang thì gửi lại từ đầu.
  useEffect(() => {
    const controller = new AbortController()
    fillAbort.current = controller
    return () => {
      controller.abort()
      fillAttempted.current = new Set()
      fillQueue.current = Promise.resolve()
    }
  }, [])

  // Mỗi khi có danh sách mới, hoặc bấm Tải lại (fillRound đổi).
  useEffect(() => {
    fillPending()
  }, [items, fillRound])

  const changeFilter = (patch: Partial<PdfExportFilter>) => {
    setSelected(null)
    setFilter((current) => ({ ...current, ...patch }))
  }

  const download = useMutation({
    mutationFn: async (item: ExportItem) => ({ blob: await pdfExportApi.file(item.kind, item.formId), fileName: item.fileName ?? `${item.formNo}.pdf` }),
    onSuccess: ({ blob, fileName }) => saveBlob(blob, fileName),
    onError: (error) => message.error(errorMessage(error)),
  })

  // Gọi thẳng từ sự kiện bấm nút: trình duyệt chỉ mở hộp chọn thư mục khi người dùng vừa thao tác.
  const start = async (targets: ExportItem[]) => {
    let folder: FileSystemDirectoryHandle
    try {
      folder = await pickFolder()
    } catch (error) {
      if (!isAbort(error)) {
        message.error(errorMessage(error))
      }
      return
    }
    stopRef.current = false
    const results = new Map<string, FolderExportResult>()
    setRun({ folderName: folder.name, items: targets, results, running: true, stopping: false, stoppedReason: null })
    const kindOf = new Map(targets.map((item) => [item.formId, item.kind]))
    const outcome = await exportToFolder(
      folder,
      targets.map((item) => ({ formId: item.formId, folder: item.folder, fileName: item.fileName ?? '', sha256: item.sha256 ?? '' })),
      (formId) => pdfExportApi.file(kindOf.get(formId)!, formId),
      (formId, path) => pdfExportApi.markExported(kindOf.get(formId)!, formId, path),
      (result) => {
        results.set(result.formId, result)
        setRun((current) => (current ? { ...current, results: new Map(results) } : current))
      },
      () => stopRef.current,
    )
    setRun((current) => (current ? { ...current, running: false, stopping: false, stoppedReason: outcome.stoppedReason } : current))
    // Danh sách tải lại với trạng thái đã xuất mới (lọc "Chưa xuất" thì phiếu vừa xuất không còn trong danh sách).
    setSelected(null)
    void queryClient.invalidateQueries({ queryKey: pdfExportKeys.lists() })
  }

  // Chọn cả phiếu đã xuất: hỏi trước (xuất lại hay chỉ xuất phiếu chưa xuất).
  const exportChosen = () => {
    if (reexports.length > 0) {
      setConfirmingReexport(true)
    } else {
      void start(chosen)
    }
  }

  const columns: TableColumnsType<ExportItem> = [
    {
      title: 'Số phiếu',
      key: 'formNo',
      width: 160,
      render: (_, item) => (
        <Link to={kinds[item.kind].detailPath(item)} style={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
          {item.formNo}
        </Link>
      ),
    },
    {
      title: 'Người bệnh',
      key: 'patient',
      width: 200,
      render: (_, item) => (
        <Flex vertical>
          <Typography.Text strong>{item.patientName}</Typography.Text>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {item.patientCode ?? 'Chưa có mã y tế'}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: 'Tên file',
      key: 'fileName',
      width: 300,
      render: (_, item) =>
        item.fileName ? (
          <Flex vertical align="start">
            <Typography.Text style={{ wordBreak: 'break-all' }}>
              <Typography.Text type="secondary" title={`Thư mục ${item.folder} (mã mẫu) trong thư mục bạn chọn`}>
                {`${item.folder}\\`}
              </Typography.Text>
              {item.fileName}
            </Typography.Text>
            {duplicateNames.has(pathKey(item)) && (
              <Tooltip title="Nhiều phiếu cùng tên file trong cùng thư mục mẫu: khi xuất, file sau được thêm _2, _3… vào cuối tên.">
                <Tag color="warning">Trùng tên</Tag>
              </Tooltip>
            )}
          </Flex>
        ) : filling.has(item.formId) ? (
          <Flex vertical align="start">
            <Tag color="processing">Đang lấy mã y tế</Tag>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Đang lấy mã người bệnh của lượt tiếp nhận đã gắn trên HIS…
            </Typography.Text>
          </Flex>
        ) : (
          <Flex vertical align="start">
            <Tag color="warning">Không xuất được</Tag>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {(item.canFillPatientCode && codeProblems.get(item.formId)) || item.problem}
            </Typography.Text>
          </Flex>
        ),
    },
    {
      title: 'Đã xuất',
      key: 'exported',
      width: 150,
      render: (_, item) => (
        <Flex vertical align="start">
          {item.lastExportedAtUtc ? (
            <Tooltip
              title={
                <>
                  Lần gần nhất: {formatDateTime(item.lastExportedAtUtc)}
                  {item.lastExportedByName && `, ${item.lastExportedByName}`}
                  {item.lastExportedPath && <div style={{ wordBreak: 'break-all' }}>{item.lastExportedPath}</div>}
                  {item.exportOutdated && <div>Phiếu đã ký lại sau lần xuất này: file cũ không còn đúng, xuất lại rồi bỏ file cũ.</div>}
                </>
              }
            >
              <Flex vertical align="start">
                {item.exportOutdated ? (
                  <Tag color="warning">Ký lại, cần xuất lại</Tag>
                ) : (
                  <Tag color="success">{item.exportCount > 1 ? `Đã xuất ${item.exportCount} lần` : 'Đã xuất'}</Tag>
                )}
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  {formatDateTime(item.lastExportedAtUtc)}
                </Typography.Text>
              </Flex>
            </Tooltip>
          ) : (
            <Tag>Chưa xuất</Tag>
          )}
          {item.sentToHisAtUtc && (
            <Typography.Text style={{ fontSize: 12 }}>Đã lên HIS {formatDateTime(item.sentToHisAtUtc)}</Typography.Text>
          )}
        </Flex>
      ),
    },
    { title: 'Hoàn tất', dataIndex: 'completedAtUtc', width: 130, render: (value: string) => formatDateTime(value) },
    { title: 'Lượt tiếp nhận', dataIndex: 'encounterNo', width: 140, render: (value: string | null) => value ?? '—' },
    {
      title: 'Mẫu phiếu',
      key: 'template',
      width: 240,
      render: (_, item) => (
        <Flex vertical>
          <Typography.Text>{item.templateName}</Typography.Text>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {item.templateCode} · {item.departmentName}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: '',
      key: 'download',
      width: 70,
      render: (_, item) =>
        isExportable(item) && (
          <Button
            size="small"
            type="text"
            icon={<DownloadOutlined />}
            aria-label={`Tải PDF phiếu ${item.formNo}`}
            title="Tải riêng file này về thư mục tải xuống (không tính là đã xuất)"
            loading={download.isPending && download.variables?.formId === item.formId}
            onClick={() => download.mutate(item)}
          />
        ),
    },
  ]

  return (
    <>
      <PageHeader
        title="Xuất PDF phiếu"
        extra={
          <Button type="primary" icon={<FolderOpenOutlined />} disabled={!supported || stale || chosen.length === 0} onClick={exportChosen}>
            {chosen.length > 0 ? `Chọn thư mục và xuất ${chosen.length} phiếu` : 'Chọn thư mục và xuất'}
          </Button>
        }
      />
      <Card>
        {switcher}
        <Typography.Paragraph type="secondary">
          Xuất PDF đã ký của các phiếu hoàn tất ra một thư mục trên máy (ví dụ thư mục để đưa vào hồ sơ bệnh án của HIS): mỗi mẫu phiếu một
          thư mục con đặt tên theo mã mẫu (tự tạo khi chưa có), tên file theo quy tắc đặt tên. Mặc định chỉ hiện phiếu chưa xuất; chọn cả
          phiếu đã xuất thì phần mềm hỏi lại trước khi xuất. Phiếu đã có trong thư mục từ lần xuất trước thì bỏ qua; tên trùng với file khác
          thì thêm _2, _3… File cũ không bị ghi đè. Phiếu đã gắn lượt tiếp nhận mà hồ sơ người bệnh chưa có mã y tế thì phần mềm tự lấy mã
          người bệnh của lượt đó trên HIS rồi tải lại danh sách.
        </Typography.Paragraph>
        <Flex gap={8} wrap align="center" style={{ marginBottom: 16 }}>
          <Typography.Text>
            Quy tắc đặt tên: <Typography.Text code>{rule.data ? `${rule.data.rule}.pdf` : '…'}</Typography.Text>
            {rule.data && (
              <Typography.Text type="secondary">
                {' '}
                — ví dụ {rule.data.example}
                {rule.data.isDefault && ' (mặc định)'}
              </Typography.Text>
            )}
          </Typography.Text>
          {canEditRule && (
            <Button size="small" icon={<EditOutlined />} disabled={!rule.data} onClick={() => setEditingRule(true)}>
              Sửa quy tắc
            </Button>
          )}
        </Flex>
        <Alert
          type="info"
          showIcon
          title={kindView === 'all' ? allKindsPrivacy : kinds[kindView].privacy}
          style={{ marginBottom: 16 }}
        />
        {!supported && (
          <Alert
            type="warning"
            showIcon
            title="Trình duyệt này không chọn được thư mục để ghi file."
            description="Dùng Google Chrome hoặc Microsoft Edge bản mới trên máy tính, mở phần mềm bằng địa chỉ https. Vẫn tải được từng file bằng nút tải ở cuối dòng."
            style={{ marginBottom: 16 }}
          />
        )}
        <Flex gap={12} wrap align="center" style={{ marginBottom: 16 }}>
          <Segmented<ExportedView>
            aria-label="Trạng thái xuất"
            value={view}
            options={exportedViews}
            onChange={(value) => changeFilter({ exported: value === 'all' ? undefined : value })}
          />
          <DatePicker.RangePicker
            format="DD/MM/YYYY"
            placeholder={['Hoàn tất từ ngày', 'Đến ngày']}
            aria-label="Ngày hoàn tất"
            value={filter.from && filter.to ? [dayjs(filter.from), dayjs(filter.to)] : range ? [dayjs(range.from), dayjs(range.to)] : null}
            onChange={(range) => {
              const [from, to] = (range ?? []) as (Dayjs | null)[]
              changeFilter({ from: from?.format('YYYY-MM-DD'), to: to?.format('YYYY-MM-DD') })
            }}
          />
          {kindView === 'consent' && (
            <Select
              allowClear
              placeholder="Mẫu phiếu (tất cả)"
              aria-label="Mẫu phiếu"
              style={{ minWidth: 220 }}
              options={(templates.data ?? []).map((t) => ({ value: t.id, label: `${t.code} – ${t.name}` }))}
              value={filter.templateId}
              onChange={(templateId?: string) => changeFilter({ templateId })}
              popupMatchSelectWidth={false}
            />
          )}
          {(scopeAll || myDepartments.length > 1) && (
            <Select
              allowClear
              placeholder={scopeAll ? 'Khoa/phòng (toàn viện)' : 'Khoa/phòng (các khoa của bạn)'}
              aria-label="Khoa/phòng"
              style={{ minWidth: 200 }}
              options={
                scopeAll ? (departments.data ?? []).map((d) => ({ value: d.id, label: d.name })) : myDepartments.map((d) => ({ value: d.id, label: d.name }))
              }
              value={filter.departmentId}
              onChange={(departmentId?: string) => changeFilter({ departmentId })}
              popupMatchSelectWidth={false}
            />
          )}
          <Button
            icon={<ReloadOutlined />}
            loading={lists.some((list) => list.isFetching)}
            onClick={() => {
              // Thử lấy mã y tế lại cho các phiếu chưa lấy được (trừ phiếu đang lấy).
              fillAttempted.current = new Set(filling)
              setCodeProblems(new Map())
              setFillRound((round) => round + 1)
              for (const list of lists) {
                void list.refetch()
              }
            }}
          >
            Tải lại
          </Button>
        </Flex>
        {failed.map((list) => (
          <Alert
            key={list === consents ? 'consent' : 'assessment'}
            type="error"
            showIcon
            title={
              kindView === 'all'
                ? `Chưa tải được ${kinds[list === consents ? 'consent' : 'assessment'].label}: ${errorMessageWithDetails(list.error)}`
                : errorMessageWithDetails(list.error)
            }
            style={{ marginBottom: 16 }}
          />
        ))}
        {filling.size > 0 && (
          <Alert
            type="info"
            showIcon
            title={`Đang lấy mã y tế từ HIS cho ${filling.size} phiếu đã gắn lượt tiếp nhận nhưng hồ sơ người bệnh chưa có mã…`}
            style={{ marginBottom: 16 }}
          />
        )}
        {truncated && (
          <Alert
            type="info"
            showIcon
            title={`Chỉ hiện ${truncated.maxItems} phiếu hoàn tất sớm nhất${kindView === 'all' ? ' của mỗi loại' : ''}. Thu hẹp khoảng ngày hoặc lọc theo ${kindView === 'consent' ? 'mẫu, khoa' : 'khoa'} để xuất hết.`}
            style={{ marginBottom: 16 }}
          />
        )}
        {items.length > 0 && (
          <Typography.Paragraph>
            {exportable.length} phiếu xuất được
            {problems > 0 && <Typography.Text type="warning">, {problems} phiếu thiếu thông tin để đặt tên file</Typography.Text>}.
          </Typography.Paragraph>
        )}
        <Table<ExportItem>
          rowKey="formId"
          size="small"
          columns={columns}
          dataSource={items}
          loading={loading}
          scroll={{ x: 1450 }}
          locale={{ emptyText: emptyTexts[view] }}
          pagination={{ defaultPageSize: 50, showSizeChanger: true, pageSizeOptions: [50, 100, 200, 500], showTotal: (total) => `${total} phiếu` }}
          rowSelection={{
            selectedRowKeys: [...chosenIds],
            onChange: (keys) => setSelected(keys.map(String)),
            getCheckboxProps: (item) => ({ disabled: !isExportable(item), 'aria-label': `Chọn phiếu ${item.formNo}` }),
            selections: [Table.SELECTION_ALL, Table.SELECTION_NONE],
          }}
        />
      </Card>
      {confirmingReexport && (
        <ReexportModal
          chosen={chosen}
          reexports={reexports}
          onCancel={() => setConfirmingReexport(false)}
          onExport={(targets) => {
            setConfirmingReexport(false)
            void start(targets)
          }}
        />
      )}
      {run && (
        <ExportModal
          run={run}
          onStop={() => {
            stopRef.current = true
            setRun((current) => (current ? { ...current, stopping: true } : current))
          }}
          onClose={() => setRun(null)}
        />
      )}
      {editingRule && rule.data && (
        <RuleModal
          rule={rule.data}
          onClose={() => setEditingRule(false)}
          onSaved={(saved) => {
            queryClient.setQueryData(pdfExportKeys.rule(), saved)
            void queryClient.invalidateQueries({ queryKey: pdfExportKeys.lists() })
            message.success('Đã lưu quy tắc đặt tên file.')
            setEditingRule(false)
          }}
        />
      )}
    </>
  )
}

/**
 * Hỏi trước khi xuất lại phiếu đã xuất (quyết định 114): chỉ xuất phiếu chưa xuất, hoặc xuất lại cả phiếu đã xuất. Các nút gọi xuất
 * ngay trong sự kiện bấm để trình duyệt mở được hộp chọn thư mục.
 */
function ReexportModal({
  chosen,
  reexports,
  onCancel,
  onExport,
}: {
  chosen: ExportItem[]
  reexports: ExportItem[]
  onCancel: () => void
  onExport: (targets: ExportItem[]) => void
}) {
  const fresh = chosen.filter((item) => !isExported(item))
  const listed = reexports.slice(0, MaxListedReexports)
  return (
    <Modal
      open
      width={640}
      title="Xuất lại phiếu đã xuất?"
      onCancel={onCancel}
      mask={{ closable: false }}
      destroyOnHidden
      footer={[
        <Button key="cancel" onClick={onCancel}>
          Hủy
        </Button>,
        fresh.length > 0 && (
          <Button key="fresh" type="primary" onClick={() => onExport(fresh)}>
            Chỉ xuất {fresh.length} phiếu chưa xuất
          </Button>
        ),
        <Button key="all" danger type={fresh.length > 0 ? 'default' : 'primary'} onClick={() => onExport(chosen)}>
          Xuất lại cả {chosen.length} phiếu
        </Button>,
      ]}
    >
      <Alert
        type="warning"
        showIcon
        title={`${reexports.length} trong ${chosen.length} phiếu đã chọn đã xuất ra thư mục trước đây.`}
        description="Xuất lại vào thư mục khác sẽ có thêm một bản file của phiếu đó. Thư mục đã có đúng file của phiếu thì phần mềm bỏ qua, không ghi trùng."
        style={{ marginBottom: 16 }}
      />
      <Flex vertical gap={4}>
        {listed.map((item) => (
          <Typography.Text key={item.formId}>
            {item.formNo} · {item.patientName}
            <Typography.Text type="secondary">
              {' '}
              — đã xuất {item.exportCount > 1 ? `${item.exportCount} lần, lần gần nhất ` : ''}
              {formatDateTime(item.lastExportedAtUtc!)}
            </Typography.Text>
          </Typography.Text>
        ))}
        {reexports.length > listed.length && (
          <Typography.Text type="secondary">… và {reexports.length - listed.length} phiếu đã xuất khác.</Typography.Text>
        )}
      </Flex>
    </Modal>
  )
}

const outcomeTags: Record<FolderExportOutcome, { label: string; color: string }> = {
  written: { label: 'Đã ghi', color: 'success' },
  exists: { label: 'Đã có trong thư mục', color: 'default' },
  failed: { label: 'Lỗi', color: 'error' },
}

/** Tiến độ và kết quả một lượt xuất ra thư mục. Đang xuất thì không đóng được, chỉ bấm dừng (dừng sau phiếu đang ghi). */
function ExportModal({ run, onStop, onClose }: { run: ExportRun; onStop: () => void; onClose: () => void }) {
  const results = [...run.results.values()]
  const count = (outcome: FolderExportOutcome) => results.filter((r) => r.outcome === outcome).length
  const written = count('written')
  const existing = count('exists')
  const failed = count('failed')
  const done = results.length
  const total = run.items.length
  const finished = !run.running

  const columns: TableColumnsType<ExportItem> = [
    { title: 'Số phiếu', dataIndex: 'formNo', width: 160, render: (formNo: string) => <span style={{ whiteSpace: 'nowrap' }}>{formNo}</span> },
    {
      title: 'Kết quả',
      key: 'result',
      render: (_, item) => {
        const result = run.results.get(item.formId)
        if (!result) {
          return <Tag>Chưa xuất</Tag>
        }
        const tag = outcomeTags[result.outcome]
        return (
          <Flex vertical align="start">
            <Flex gap={4} wrap align="center">
              <Tag color={tag.color}>{tag.label}</Tag>
              {result.fileName && (
                <Typography.Text style={{ wordBreak: 'break-all' }}>
                  <Typography.Text type="secondary">{`${result.folder}\\`}</Typography.Text>
                  {result.fileName}
                </Typography.Text>
              )}
            </Flex>
            {result.message && (
              <Typography.Text type={result.outcome === 'failed' ? 'danger' : 'secondary'} style={{ fontSize: 12 }}>
                {result.message}
              </Typography.Text>
            )}
          </Flex>
        )
      },
    },
  ]

  return (
    <Modal
      open
      width={720}
      title={`Xuất ${total} phiếu vào thư mục “${run.folderName}”`}
      onCancel={onClose}
      closable={finished}
      keyboard={finished}
      mask={{ closable: false }}
      destroyOnHidden
      footer={
        finished ? (
          <Button type="primary" onClick={onClose}>
            Đóng
          </Button>
        ) : (
          <Button danger loading={run.stopping} onClick={onStop}>
            Dừng
          </Button>
        )
      }
    >
      <Progress percent={total ? Math.round((done / total) * 100) : 100} format={() => `${done}/${total}`} aria-label="Tiến độ xuất" />
      <Typography.Paragraph style={{ marginTop: 8 }}>
        Đã ghi {written} file mới · {existing} phiếu đã có trong thư mục · {failed} lỗi
      </Typography.Paragraph>
      {run.stoppedReason && <Alert type="error" showIcon title={`Dừng xuất: ${run.stoppedReason}`} style={{ marginBottom: 16 }} />}
      {finished && !run.stoppedReason && done < total && (
        <Alert type="warning" showIcon title={`Đã dừng: còn ${total - done} phiếu chưa xuất.`} style={{ marginBottom: 16 }} />
      )}
      {finished && !run.stoppedReason && done === total && (
        <Alert
          type={failed > 0 ? 'warning' : 'success'}
          showIcon
          title={failed > 0 ? `Xong, ${failed} phiếu lỗi: xem lý do bên dưới rồi xuất lại.` : 'Đã xuất xong.'}
          style={{ marginBottom: 16 }}
        />
      )}
      <Table<ExportItem> rowKey="formId" size="small" columns={columns} dataSource={run.items} pagination={false} scroll={{ y: 320 }} />
    </Modal>
  )
}

interface RuleValues {
  rule: string
}

/** Sửa quy tắc đặt tên (quyền cấu hình hệ thống): bấm trường để thêm vào cuối, xem trước tên file mẫu. */
function RuleModal({ rule, onClose, onSaved }: { rule: PdfFileNameRule; onClose: () => void; onSaved: (saved: PdfFileNameRule) => void }) {
  const [form] = Form.useForm<RuleValues>()
  const value = Form.useWatch('rule', form) ?? rule.rule
  const [error, setError] = useState<string | null>(null)
  const save = useMutation({
    mutationFn: (values: RuleValues) => pdfExportApi.saveRule(values.rule),
    onSuccess: onSaved,
    onError: (e) => {
      if (!applyServerFieldErrors(form, e)) {
        setError(errorMessage(e))
      }
    },
  })

  return (
    <Modal
      open
      width={640}
      title="Quy tắc đặt tên file PDF"
      onCancel={onClose}
      mask={{ closable: false }}
      destroyOnHidden
      footer={[
        <Button key="default" onClick={() => form.setFieldsValue({ rule: rule.defaultRule })}>
          Dùng mặc định
        </Button>,
        <Button key="cancel" onClick={onClose}>
          Hủy
        </Button>,
        <Button key="save" type="primary" loading={save.isPending} onClick={() => form.submit()}>
          Lưu
        </Button>,
      ]}
    >
      <Typography.Paragraph type="secondary">
        Ghi chữ cố định xen các trường trong ngoặc nhọn; đuôi .pdf tự thêm. Không dùng các ký tự \ / : * ? &quot; &lt; &gt; |. Phiếu thiếu
        giá trị của một trường trong quy tắc (ví dụ chưa gắn lượt tiếp nhận) thì không xuất được. Mặc định: {rule.defaultRule}.
      </Typography.Paragraph>
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      <Form<RuleValues> form={form} layout="vertical" requiredMark={false} initialValues={{ rule: rule.rule }} onFinish={(values) => save.mutate(values)}>
        <Form.Item
          name="rule"
          label="Quy tắc"
          rules={[{ required: true, whitespace: true, message: 'Nhập quy tắc đặt tên.' }]}
          extra={`Ví dụ: ${previewName(value, rule.placeholders)}`}
        >
          <Input maxLength={rule.maxLength} spellCheck={false} autoComplete="off" />
        </Form.Item>
      </Form>
      <Typography.Text strong>Các trường (bấm để thêm vào cuối quy tắc)</Typography.Text>
      <Flex vertical gap={4} style={{ marginTop: 8 }}>
        {rule.placeholders.map((placeholder) => (
          <Flex key={placeholder.token} gap={8} align="center" wrap>
            <Button size="small" onClick={() => form.setFieldsValue({ rule: `${form.getFieldValue('rule') ?? ''}${placeholder.token}` })}>
              {placeholder.token}
            </Button>
            <Typography.Text type="secondary">
              {placeholder.description} (ví dụ {placeholder.example})
            </Typography.Text>
          </Flex>
        ))}
      </Flex>
    </Modal>
  )
}
