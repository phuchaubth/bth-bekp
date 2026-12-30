import { FilePdfOutlined } from '@ant-design/icons'
import {
  Alert,
  Button,
  Card,
  Col,
  ConfigProvider,
  Form,
  Input,
  InputNumber,
  Modal,
  Radio,
  Row,
  Spin,
  Typography,
  type FormInstance,
  type InputNumberProps,
} from 'antd'
import { useQuery } from '@tanstack/react-query'
import { useEffect, useMemo, useState, type ReactNode } from 'react'
import type {
  NursingReport,
  NursingReportFormDefinition,
  NursingReportFormula,
  NursingReportItem,
  NursingReportWard,
  NursingReportWardTable,
  NursingWardTableKey,
} from '../../api/nursingReports'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { evaluateFormula, statusTag, sumOfValues, toFormValues, wardTablesOf, type NursingReportFormValues } from './nursingReportUtils'

/** Dòng trạng thái: ai gửi lúc nào, ai lưu nháp lúc nào. */
export function ReportStatus({ report }: { report: NursingReport }) {
  return (
    <Typography.Paragraph style={{ marginBottom: 12 }}>
      {statusTag(report.status)}
      {report.status === 'Submitted' && report.submittedAtUtc && (
        <Typography.Text type="secondary">
          Gửi lúc {formatDateTime(report.submittedAtUtc)}
          {report.submittedBy ? ` bởi ${report.submittedBy}` : ''}
        </Typography.Text>
      )}
      {report.status === 'Draft' && report.updatedAtUtc && (
        <Typography.Text type="secondary">
          Lưu lúc {formatDateTime(report.updatedAtUtc)}
          {report.updatedBy ? ` bởi ${report.updatedBy}` : ''}, chưa gửi Phòng Điều dưỡng
        </Typography.Text>
      )}
    </Typography.Paragraph>
  )
}

/**
 * Ô của dòng tự cộng, sửa được (quyết định 131). Form chỉ giữ số người báo cáo tự gõ; chưa gõ thì ô hiện `auto` (tổng các dòng
 * con, đổi theo khi các dòng con đổi). Gõ số là giữ số đó; xóa trống là tự cộng lại: đang gõ thì ô để trống cho dễ gõ số khác,
 * rời ô mới hiện lại tổng.
 */
function SumInput({
  value,
  onChange,
  auto,
  ...props
}: Omit<InputNumberProps<number>, 'value' | 'onChange'> & {
  value?: number | null
  onChange?: (value: number | null) => void
  auto: number | null
}) {
  const [cleared, setCleared] = useState(false)
  const shown = typeof value === 'number' ? value : cleared ? null : auto
  return (
    <InputNumber<number>
      {...props}
      value={shown}
      onChange={(next) => {
        setCleared(next === null)
        onChange?.(next)
      }}
      onBlur={(event) => {
        setCleared(false)
        props.onBlur?.(event)
      }}
    />
  )
}

/**
 * Các ô nhập của báo cáo khoa theo bản giấy: phần số liệu (mục I–VI), phần tick, phần báo cáo nhập thêm. Khóa cả form khi
 * không sửa được (đã gửi, không phải khoa mình), chữ vẫn đậm để dễ đọc. Dòng có công thức (Số NB hiện tại, quyết định 46) không
 * nhập được: đang sửa thì tính ngay theo các ô khác như máy chủ sẽ tính khi lưu; xem báo cáo đã lưu thì hiện số đã lưu. Mẫu
 * riêng của khoa (quyết định 131) theo `definition`: dòng tự cộng sửa được (`sumOf`) và bảng theo khoa (`wardTables`, mỗi khoa
 * trong `report.wards` một ô).
 */
export function NursingReportFields({
  definition,
  report,
  form,
  editable,
}: {
  definition: NursingReportFormDefinition
  report: NursingReport
  form: FormInstance<NursingReportFormValues>
  editable: boolean
}) {
  const initialValues = useMemo(() => toFormValues(report, definition), [report, definition])
  useEffect(() => {
    form.resetFields()
    form.setFieldsValue(initialValues)
  }, [form, initialValues])
  const number = (key: string, label: ReactNode, hint?: string | null) => {
    const input = (
      <Form.Item
        key={key}
        name={['values', key]}
        label={label}
        labelCol={{ flex: 'auto' }}
        wrapperCol={{ flex: '120px' }}
        labelAlign="start"
        colon={false}
        style={{ marginBottom: hint ? 2 : 8 }}
      >
        <InputNumber min={0} max={definition.maxValue} precision={0} style={{ width: '100%' }} aria-label={typeof label === 'string' ? label : key} />
      </Form.Item>
    )
    return hint ? (
      <>
        {input}
        <Typography.Paragraph type="secondary" style={{ fontSize: 12, marginBottom: 8 }}>
          {hint}
        </Typography.Paragraph>
      </>
    ) : (
      input
    )
  }
  const labels = Object.fromEntries(definition.sections.flatMap((s) => s.items.map((i) => [i.key, i.label] as const)))
  const computed = (item: NursingReportItem & { formula: NursingReportFormula }) => {
    const { base, add, subtract } = item.formula
    const formulaText = `Tự tính: ${[base, ...add].map((k) => labels[k] ?? k).join(' + ')}${subtract.map((k) => ` − ${labels[k] ?? k}`).join('')}`
    return (
      <>
        <Form.Item
          label={item.label}
          labelCol={{ flex: 'auto' }}
          wrapperCol={{ flex: '120px' }}
          labelAlign="start"
          colon={false}
          style={{ marginBottom: 2 }}
        >
          <Form.Item noStyle shouldUpdate>
            {() => {
              const value = editable
                ? evaluateFormula(item.formula, form.getFieldValue('values') as NursingReportFormValues['values'] | undefined)
                : (report.values[item.key] ?? null)
              return (
                <InputNumber
                  aria-label={item.label}
                  disabled
                  status={value !== null && value < 0 ? 'error' : undefined}
                  value={value}
                  style={{ width: '100%' }}
                />
              )
            }}
          </Form.Item>
        </Form.Item>
        {/* Công thức ghi dưới ô, rộng cả cột (để trong nhãn thì nhãn cao hơn ô, đè lên ô số). */}
        <Typography.Paragraph type="secondary" style={{ fontSize: 12, marginBottom: 8 }}>
          {formulaText}
        </Typography.Paragraph>
      </>
    )
  }
  // Dòng tự cộng, sửa được (quyết định 131): đang sửa thì ô hiện tổng các dòng con cho tới khi người báo cáo gõ số khác; xem báo
  // cáo đã lưu thì hiện số đã lưu. Số khác tổng các dòng con thì ghi kèm tổng để người xem biết số đã được sửa.
  const summed = (item: NursingReportItem & { sumOf: string[] }) => (
    <Form.Item noStyle shouldUpdate>
      {() => {
        const values = editable ? (form.getFieldValue('values') as NursingReportFormValues['values'] | undefined) : report.values
        const sum = sumOfValues(item.sumOf, values)
        const own = values?.[item.key]
        const count = item.sumOf.length
        const edited = typeof own === 'number' && own !== (sum ?? 0)
        return (
          <>
            <Form.Item
              name={['values', item.key]}
              label={item.label}
              labelCol={{ flex: 'auto' }}
              wrapperCol={{ flex: '120px' }}
              labelAlign="start"
              colon={false}
              style={{ marginBottom: 2 }}
            >
              <SumInput
                aria-label={item.label}
                min={0}
                max={definition.maxValue}
                precision={0}
                style={{ width: '100%' }}
                auto={editable ? sum : (report.values[item.key] ?? null)}
              />
            </Form.Item>
            <Typography.Paragraph type="secondary" style={{ fontSize: 12, marginBottom: 8 }}>
              {`Tự cộng ${count} dòng 1/–${count}/${editable ? '; sửa được nếu cần' : ''}${edited ? ` (tổng ${count} dòng: ${sum ?? 0})` : ''}`}
            </Typography.Paragraph>
          </>
        )
      }}
    </Form.Item>
  )
  // Bảng theo khoa của mẫu Khám bệnh (quyết định 131): dòng tiêu đề bảng rồi mỗi khoa một ô số; tên khoa do máy chủ trả (báo cáo
  // đã gửi giữ tên lúc gửi).
  const wards = report.wards ?? []
  const wardNumber = (table: NursingReportWardTable & { key: NursingWardTableKey }, ward: NursingReportWard) => (
    <Form.Item
      name={['wards', ward.departmentId, table.key]}
      label={ward.name}
      labelCol={{ flex: 'auto' }}
      wrapperCol={{ flex: '120px' }}
      labelAlign="start"
      colon={false}
      style={{ marginBottom: 8 }}
    >
      <InputNumber
        min={0}
        max={definition.maxValue}
        precision={0}
        style={{ width: '100%' }}
        aria-label={`${table.title.replace(/\s*:\s*$/, '')} – ${ward.name}`}
      />
    </Form.Item>
  )
  const wardTable = (table: NursingReportWardTable & { key: NursingWardTableKey }) => (
    <div key={table.key}>
      <Typography.Paragraph strong style={{ marginTop: 4, marginBottom: 8 }}>
        {table.title}
      </Typography.Paragraph>
      {wards.length === 0 ? (
        <Typography.Paragraph type="secondary">
          Phòng Điều dưỡng chưa chọn khoa cho bảng này (Khoa báo cáo và số giường).
        </Typography.Paragraph>
      ) : (
        <Row gutter={24}>
          {wards.map((ward) => (
            <Col key={ward.departmentId} xs={24} sm={12} lg={8}>
              {wardNumber(table, ward)}
            </Col>
          ))}
        </Row>
      )}
    </div>
  )

  return (
    <ConfigProvider theme={{ token: { colorTextDisabled: 'rgba(0, 0, 0, 0.82)' } }}>
      <Form form={form} initialValues={initialValues} disabled={!editable} layout="horizontal" labelWrap requiredMark={false}>
        <Typography.Title level={5}>PHẦN SỐ LIỆU</Typography.Title>
        {definition.sections.map((section) => (
          <Card key={section.title} size="small" title={section.title} style={{ marginBottom: 12 }}>
            {section.valueKey && number(section.valueKey, 'Số ca')}
            <Row gutter={24}>
              {section.items
                .filter((item) => !item.legacy || typeof report.values[item.key] === 'number')
                .map((item) => (
                <Col key={item.key} xs={24} md={12}>
                  {item.formula
                    ? computed({ ...item, formula: item.formula })
                    : item.sumOf?.length
                      ? summed({ ...item, sumOf: item.sumOf })
                      : number(item.key, item.label, editable ? item.hint : null)}
                </Col>
              ))}
            </Row>
            {wardTablesOf(section).map(wardTable)}
          </Card>
        ))}

        <Typography.Title level={5}>PHẦN TICK</Typography.Title>
        <Card size="small" style={{ marginBottom: 12 }}>
          {definition.checks.map((check) => (
            <Form.Item
              key={check.key}
              name={['checks', check.key]}
              label={check.label}
              labelCol={{ flex: '260px' }}
              labelAlign="start"
              colon={false}
              style={{ marginBottom: 8 }}
            >
              <Radio.Group
                aria-label={check.label}
                options={[
                  { value: 'issue', label: definition.issueLabel },
                  { value: 'ok', label: definition.okLabel },
                ]}
              />
            </Form.Item>
          ))}
        </Card>

        <Typography.Title level={5}>PHẦN BÁO CÁO (NHẬP THÊM)</Typography.Title>
        <Form.Item name="notes" label={definition.notesLabel} layout="vertical">
          <Input.TextArea autoSize={{ minRows: 3, maxRows: 16 }} maxLength={definition.notesMaxLength} showCount />
        </Form.Item>
      </Form>
    </ConfigProvider>
  )
}

/** Tạo đường dẫn tạm cho file tải về, tự thu hồi khi đóng. */
function useObjectUrl(blob: Blob | undefined) {
  const url = useMemo(() => (blob ? URL.createObjectURL(blob) : null), [blob])
  useEffect(
    () => () => {
      if (url) {
        URL.revokeObjectURL(url)
      }
    },
    [url],
  )
  return url
}

/**
 * Trình duyệt có hiện được PDF ngay trong trang không. Nhiều trình duyệt trên điện thoại (ví dụ Chrome trên Android) không hiện được,
 * khung xem để trống: thay bằng lời nhắc tải file. Trình duyệt không cho biết thì coi như hiện được.
 */
function canShowPdfInline() {
  return typeof navigator === 'undefined' || navigator.pdfViewerEnabled !== false
}

/** Xem PDF (tải có xác thực khi mở), có nút tải về. Trình duyệt không hiện được PDF trong trang thì nhắc tải file về để xem, in. */
export function PdfModal({
  open,
  title,
  fileName,
  queryKey,
  load,
  onClose,
}: {
  open: boolean
  title: string
  fileName: string
  queryKey: readonly unknown[]
  load: () => Promise<Blob>
  onClose: () => void
}) {
  const pdf = useQuery({ queryKey: [...queryKey, 'pdf'], queryFn: load, enabled: open, gcTime: 0 })
  const url = useObjectUrl(open ? pdf.data : undefined)
  return (
    <Modal
      open={open}
      onCancel={onClose}
      title={title}
      width="min(1000px, 96vw)"
      footer={
        url && (
          <a href={url} download={fileName}>
            <Button icon={<FilePdfOutlined />}>Tải PDF</Button>
          </a>
        )
      }
      destroyOnHidden
    >
      {pdf.isError ? (
        <Alert type="error" showIcon title={errorMessage(pdf.error)} />
      ) : url ? (
        canShowPdfInline() ? (
          <iframe title={title} src={url} style={{ width: '100%', height: '75vh', border: 0 }} />
        ) : (
          <Alert
            type="info"
            showIcon
            title="Trình duyệt trên thiết bị này không hiện được PDF ngay trong trang."
            description="Bấm Tải PDF để tải file về máy, rồi mở bằng ứng dụng xem PDF của thiết bị để xem hoặc in."
          />
        )
      ) : (
        <Spin style={{ display: 'block', padding: 48 }} />
      )}
    </Modal>
  )
}
