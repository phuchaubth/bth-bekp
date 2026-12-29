import { FilePdfOutlined, SaveOutlined, SendOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, DatePicker, Flex, Form, Popconfirm, Select, Spin, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { accountDepartments } from '../../api/auth'
import { ApiError } from '../../api/http'
import {
  nursingKeys,
  nursingReportsApi,
  useNursingDelegations,
  useNursingReport,
  useNursingReportForm,
  type NursingDelegation,
  type NursingReport,
  type NursingReportFormDefinition,
} from '../../api/nursingReports'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { HisEntryCard } from './HisEntryCard'
import { NursingReportFields, PdfModal, ReportStatus } from './NursingReportFields'
import {
  delegationContents,
  delegationPeriod,
  formKindOf,
  formulaItems,
  toSaveInput,
  type NursingReportFormValues,
} from './nursingReportUtils'

const DATE = 'YYYY-MM-DD'

/**
 * Báo cáo công tác điều dưỡng hằng ngày của khoa (quyết định 31): điều dưỡng chọn ngày, nhập theo bản giấy, lưu nháp hoặc
 * gửi Phòng Điều dưỡng. Gửi xong thì khóa; cần sửa thì đề nghị Phòng Điều dưỡng trả lại khoa. Khi HIS lỗi, khoa nhập số liệu HIS
 * thuộc nhiệm vụ của khoa ở thẻ riêng (quyết định 35); khoa không phải báo cáo nhưng được giao chỉ số thì chỉ thấy thẻ này.
 * Tài khoản thuộc nhiều khoa (quyết định 41) chọn khoa; mặc định là khoa chính. Người được ủy quyền (quyết định 48) chọn được
 * khoa được ủy quyền (hoặc mở từ trang Ủy quyền, `?khoa=`), chỉ với các ngày trong thời gian ủy quyền. Mỗi báo cáo hiện theo mẫu
 * của nó (quyết định 131: Lâm sàng, Khám bệnh, Điều trị ban ngày).
 */
export function NursingReportPage() {
  const { user } = useAuth()
  const myDepartments = accountDepartments(user)
  const [searchParams] = useSearchParams()
  const [date, setDate] = useState<Dayjs>(() => dayjs())
  // Chưa chọn: khoa chính (máy chủ tự lấy theo tài khoản).
  const [departmentId, setDepartmentId] = useState<string | undefined>(() => searchParams.get('khoa') ?? undefined)
  const reportDate = date.format(DATE)
  const report = useNursingReport(reportDate, departmentId)
  // Mẫu theo báo cáo (quyết định 131). Trong lúc chờ báo cáo thì tải sẵn mẫu Lâm sàng (đa số khoa dùng) song song như trước.
  const formKind = formKindOf(report.data)
  const definition = useNursingReportForm(formKind)
  const delegations = useNursingDelegations(false)
  // Ủy quyền đang hiệu lực mà mình là người được ủy quyền.
  const delegated = (delegations.data ?? []).filter((d) => d.delegateUserId === user?.id && d.status === 'Active')
  const ownIds = new Set(myDepartments.map((d) => d.id))
  const departmentOptions = [
    ...myDepartments.map((d) => ({ value: d.id, label: d.name })),
    ...delegated
      .filter((d, index) => !ownIds.has(d.departmentId) && delegated.findIndex((o) => o.departmentId === d.departmentId) === index)
      .map((d) => ({ value: d.departmentId, label: `${d.departmentName} (được ủy quyền)` })),
  ]
  const selectedId = departmentId ?? myDepartments[0]?.id
  const delegation = delegated.find((d) => d.departmentId === selectedId)
  // Khoa chỉ làm được theo ủy quyền: chỉ chọn được ngày trong thời gian ủy quyền.
  const onlyDelegated = (id: string | undefined) =>
    id !== undefined && !ownIds.has(id) ? delegated.find((d) => d.departmentId === id) : undefined
  const period = onlyDelegated(selectedId)
  const outsidePeriod = (d: Dayjs, p: NursingDelegation) => d.isBefore(dayjs(p.startDate), 'day') || d.isAfter(dayjs(p.endDate), 'day')
  const changeDepartment = (id: string) => {
    setDepartmentId(id)
    const next = onlyDelegated(id)
    // Ngày đang chọn ở ngoài thời gian ủy quyền: chuyển về ngày bắt đầu ủy quyền (đang hiệu lực nên không sau hôm nay).
    if (next && outsidePeriod(date, next)) {
      setDate(dayjs(next.startDate))
    }
  }

  return (
    <>
      <PageHeader
        title="Báo cáo điều dưỡng của khoa"
        extra={
          <Flex gap={8} wrap>
            {departmentOptions.length > 1 && (
              <Select
                aria-label="Khoa"
                // Mở bằng `?khoa=` khi danh sách ủy quyền chưa tải xong: chưa hiện mã khoa thô.
                value={departmentOptions.some((o) => o.value === selectedId) ? selectedId : undefined}
                options={departmentOptions}
                onChange={changeDepartment}
                style={{ minWidth: 220 }}
                popupMatchSelectWidth={false}
              />
            )}
            <DatePicker
              value={date}
              format="DD/MM/YYYY"
              allowClear={false}
              aria-label="Ngày báo cáo"
              disabledDate={(d) => d.isAfter(dayjs(), 'day') || (period !== undefined && outsidePeriod(d, period))}
              onChange={(d) => d && setDate(d)}
            />
          </Flex>
        }
      />
      {delegation && <DelegationAlert delegation={delegation} />}
      {definition.isError || report.isError ? (
        <Alert type="error" showIcon title={errorMessage(definition.error ?? report.error)} />
      ) : !definition.data || !report.data ? (
        <Spin style={{ display: 'block', padding: 48 }} />
      ) : report.data.reportVisible === false ? (
        <>
          <Alert
            type="info"
            showIcon
            style={{ marginBottom: 12 }}
            title={`Bạn chỉ được ủy quyền nhập số liệu HIS của ${report.data.departmentName}.`}
            description="Báo cáo của khoa không thuộc nội dung được ủy quyền nên không hiện ở đây."
          />
          {report.data.hisEntry && (
            <HisEntryCard
              key={`${report.data.departmentId}-${reportDate}-${report.data.hisEntry.updatedAtUtc ?? 'new'}`}
              report={report.data}
              entry={report.data.hisEntry}
              maxValue={definition.data.maxValue}
              queryDepartmentId={departmentId}
            />
          )}
        </>
      ) : !report.data.isReportingDepartment && report.data.hisEntry ? (
        <>
          <Alert
            type="info"
            showIcon
            title={`${report.data.departmentName} không phải gửi báo cáo công tác điều dưỡng.`}
            description="Khoa chỉ nhập các số liệu HIS được Phòng Điều dưỡng giao, khi HIS lỗi."
          />
          <HisEntryCard
            key={`${report.data.departmentId}-${reportDate}-${report.data.hisEntry.updatedAtUtc ?? 'new'}`}
            report={report.data}
            entry={report.data.hisEntry}
            maxValue={definition.data.maxValue}
            queryDepartmentId={departmentId}
          />
        </>
      ) : (
        <>
          <ReportEditor
            // Mẫu của báo cáo đổi (Phòng Điều dưỡng vừa đổi mẫu của khoa khi báo cáo chưa lưu): dựng lại form theo mẫu mới.
            key={`${report.data.departmentId}-${reportDate}-${report.data.id ?? 'new'}-${formKind}`}
            definition={definition.data}
            report={report.data}
            queryDepartmentId={departmentId}
          />
          {report.data.hisEntry && (
            <HisEntryCard
              key={`${report.data.departmentId}-${reportDate}-${report.data.hisEntry.updatedAtUtc ?? 'new'}`}
              report={report.data}
              entry={report.data.hisEntry}
              maxValue={definition.data.maxValue}
              queryDepartmentId={departmentId}
            />
          )}
        </>
      )}
    </>
  )
}

/** Đang làm theo ủy quyền (quyết định 48): của ai, thời gian, nội dung. */
function DelegationAlert({ delegation }: { delegation: NursingDelegation }) {
  return (
    <Alert
      type="info"
      showIcon
      style={{ marginBottom: 12 }}
      title={`Bạn làm thay theo ủy quyền của ${delegation.delegatorName} (${delegation.departmentName}), ${delegationPeriod(delegation)}.`}
      description={`Nội dung được ủy quyền: ${delegationContents(delegation.contents)}. Bảng tổng hợp ghi "được ${delegation.delegatorName} ủy quyền".`}
    />
  )
}

function ReportEditor({
  definition,
  report,
  queryDepartmentId,
}: {
  definition: NursingReportFormDefinition
  report: NursingReport
  /** Khoa đã chọn ở đầu trang (khóa bộ nhớ đệm); chưa chọn là khoa chính. */
  queryDepartmentId?: string
}) {
  const [form] = Form.useForm<NursingReportFormValues>()
  const [pdfOpen, setPdfOpen] = useState(false)
  // Máy chủ từ chối lưu vì mẫu báo cáo của khoa vừa được đổi (quyết định 131): giữ thông báo của máy chủ trên trang kèm nút tải
  // lại, không chỉ hiện vài giây.
  const [formChanged, setFormChanged] = useState<string | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (submit: boolean) =>
      nursingReportsApi.save({
        ...toSaveInput(definition, form.getFieldsValue(true), report, submit),
        departmentId: report.departmentId,
      }),
    onSuccess: (saved, submit) => {
      setFormChanged(null)
      queryClient.setQueryData(nursingKeys.daily(report.reportDate, queryDepartmentId), saved)
      void queryClient.invalidateQueries({ queryKey: nursingKeys.all })
      message.success(submit ? 'Đã gửi báo cáo cho Phòng Điều dưỡng.' : 'Đã lưu nháp.')
    },
    // Không trả về kết quả của message.error: React Query sẽ chờ thông báo đóng (3 giây) rồi mới hết trạng thái đang lưu.
    onError: (e) => {
      if (e instanceof ApiError && e.code === 'nursing_reports.form_changed') {
        setFormChanged(e.message)
        return
      }
      message.error(errorMessageWithDetails(e))
    },
  })
  // Tải lại báo cáo và mẫu. Mẫu đã đổi thì trang dựng lại form theo mẫu mới (số vừa nhập theo mẫu cũ phải nhập lại).
  const reload = () => {
    setFormChanged(null)
    void queryClient.invalidateQueries({ queryKey: nursingKeys.all })
  }
  const labels = Object.fromEntries(definition.sections.flatMap((s) => s.items.map((i) => [i.key, i.label] as const)))

  const submit = () => {
    const checks = form.getFieldValue('checks') as Record<string, string | null | undefined> | undefined
    const missing = definition.checks.filter((c) => !checks?.[c.key])
    if (missing.length > 0) {
      form.setFields(missing.map((c) => ({ name: ['checks', c.key], errors: ['Chọn một trong hai ô.'] })))
      message.error('Chọn "Ổn" hoặc "Không ổn" cho mọi dòng của phần tick trước khi gửi.')
      return
    }
    // Dòng tính tự động (quyết định 46) cần số gốc, ví dụ Số NB ngày hôm trước để tính Số NB hiện tại.
    const values = form.getFieldValue('values') as NursingReportFormValues['values'] | undefined
    const noBase = formulaItems(definition).filter((i) => typeof values?.[i.formula.base] !== 'number')
    if (noBase.length > 0) {
      const texts = noBase.map((i) => `Nhập ${labels[i.formula.base] ?? i.formula.base} để tính ${i.label}.`)
      form.setFields(noBase.map((i, index) => ({ name: ['values', i.formula.base], errors: [texts[index]] })))
      message.error(texts.join(' '))
      return
    }
    save.mutate(true)
  }
  const bases = new Set(formulaItems(definition).map((i) => i.formula.base))
  // Số NB ngày hôm trước lấy từ báo cáo đã gửi gần nhất (quyết định 69): ngày hôm trước khoa chưa gửi thì là báo cáo trước đó,
  // ghi rõ ngày và đổi khung sang màu vàng để khoa kiểm tra lại.
  const dayBefore = dayjs(report.reportDate).subtract(1, 'day')
  const baseKeys = report.carriedOverKeys.filter((k) => bases.has(k))
  const olderSource = baseKeys.length > 0 && report.carriedOverFrom !== null && dayjs(report.carriedOverFrom).isBefore(dayBefore, 'day')
  const baseSource = olderSource
    ? `theo báo cáo đã gửi ngày ${dayjs(report.carriedOverFrom).format('DD/MM/YYYY')} do báo cáo ngày ${dayBefore.format('DD/MM/YYYY')} chưa gửi`
    : 'theo báo cáo đã gửi hôm trước'
  // Mẫu Khám bệnh (quyết định 131), Thủ thuật (quyết định 168) không có dòng chỉ tiêu: chỉ điền sẵn nhân sự.
  const carried = ['Outpatient', 'Procedure'].includes(formKindOf(report)) ? 'nhân sự' : 'nhân sự và chỉ tiêu'
  const prefilled = [
    ...(report.carriedOverKeys.some((k) => !bases.has(k)) ? [`${carried} theo báo cáo đã gửi gần nhất của khoa`] : []),
    ...baseKeys.map((k) => `${(labels[k] ?? k).toLowerCase().replace(/^số nb/, 'số NB')} ${baseSource}`),
  ]

  const title = `${definition.title} – ${report.departmentName}`
  return (
    <Card
      title={
        <Flex vertical>
          <span>{title}</span>
          <Typography.Text type="secondary" style={{ fontWeight: 'normal' }}>
            Ngày {dayjs(report.reportDate).format('DD/MM/YYYY')}
          </Typography.Text>
        </Flex>
      }
      extra={
        report.id && (
          <Button icon={<FilePdfOutlined />} onClick={() => setPdfOpen(true)}>
            In PDF
          </Button>
        )
      }
    >
      <ReportStatus report={report} />
      {!report.isReportingDepartment && (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title="Khoa chưa có trong danh sách khoa báo cáo điều dưỡng."
          description="Vui lòng liên hệ Phòng Điều dưỡng để được thêm vào danh sách."
        />
      )}
      {report.status === 'Draft' && report.reopenReason && (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Phòng Điều dưỡng đã trả lại báo cáo cho khoa${report.reopenedBy ? ` (${report.reopenedBy})` : ''}.`}
          description={`Lý do: ${report.reopenReason}. Sửa rồi bấm "Gửi báo cáo" lại.`}
        />
      )}
      {report.status === 'New' && prefilled.length > 0 && (
        <Alert
          type={olderSource ? 'warning' : 'info'}
          showIcon
          style={{ marginBottom: 12 }}
          title={`Đã điền sẵn ${prefilled.join('; ')}. Kiểm tra lại trước khi gửi.`}
        />
      )}
      {report.status === 'Submitted' && (
        <Alert
          type="success"
          showIcon
          style={{ marginBottom: 12 }}
          title="Báo cáo đã gửi Phòng Điều dưỡng."
          description="Cần sửa thì đề nghị Phòng Điều dưỡng trả lại khoa."
        />
      )}

      <NursingReportFields definition={definition} report={report} form={form} editable={report.canEdit} />

      {formChanged && (
        <Alert
          type="error"
          showIcon
          style={{ marginBottom: 12 }}
          title={formChanged}
          action={
            <Button size="small" onClick={reload}>
              Tải lại
            </Button>
          }
        />
      )}
      {report.canEdit && (
        <Flex gap={8} wrap justify="end">
          <Button icon={<SaveOutlined />} loading={save.isPending && save.variables === false} onClick={() => save.mutate(false)}>
            Lưu nháp
          </Button>
          <Popconfirm
            title="Gửi báo cáo cho Phòng Điều dưỡng?"
            description="Sau khi gửi, khoa không sửa được nữa; cần sửa thì đề nghị Phòng Điều dưỡng trả lại khoa."
            okText="Gửi"
            cancelText="Xem lại"
            onConfirm={submit}
          >
            <Button type="primary" icon={<SendOutlined />} loading={save.isPending && save.variables === true}>
              Gửi báo cáo
            </Button>
          </Popconfirm>
        </Flex>
      )}

      {report.id && (
        <PdfModal
          open={pdfOpen}
          title={`PDF ${title}`}
          fileName={`bao-cao-dieu-duong-${report.reportDate}.pdf`}
          queryKey={[...nursingKeys.daily(report.reportDate), report.id, report.updatedAtUtc]}
          load={() => nursingReportsApi.pdf(report.id!)}
          onClose={() => setPdfOpen(false)}
        />
      )}
    </Card>
  )
}
