import { useMutation } from '@tanstack/react-query'
import { Alert, App, AutoComplete, Checkbox, Col, DatePicker, Form, Input, InputNumber, Modal, Row, Select, Spin, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  COST_CHANGE_REASONS,
  COST_CHANGE_REASON_LABELS,
  TRANSITION_METHODS,
  TRANSITION_METHOD_LABELS,
  depreciationApi,
  formatAmount,
  formatRate,
  useAssetDepreciation,
  type AssetDepreciation,
  type CostChangeReason,
  type DepreciationCategory,
  type DepreciationRegulation,
  type DepreciationTransitionMethod,
} from '../../api/equipmentDepreciation'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors } from './equipmentAccess'
import { textOrNull, useDepreciationSaved } from './depreciationHelpers'
import { MoneyInput } from './DepreciationParts'

const required = (message: string) => [{ required: true, message }]

interface RegulationValues {
  name: string
  documentNumber?: string
  effectiveFrom: Dayjs
  appliesFromYear: number
  minCost: number
  minLifeYears: number
  transitionMethod: DepreciationTransitionMethod
  note?: string
  copyFromId?: string
}

/**
 * Thêm hoặc sửa một bộ quy định hao mòn: văn bản, ngày hiệu lực, năm bắt đầu áp dụng, tiêu chuẩn tài sản cố định, cách tính với tài sản
 * đang dùng dở. Bộ mới có thể chép danh mục loại tài sản và phần gắn loại thiết bị từ một bộ đã có.
 */
export function RegulationModal({
  regulation,
  regulations,
  onSaved,
  onClose,
}: {
  regulation: DepreciationRegulation | null
  regulations: DepreciationRegulation[]
  onSaved: (id: string) => void
  onClose: () => void
}) {
  const [form] = Form.useForm<RegulationValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: RegulationValues) => {
      const body = {
        name: values.name.trim(),
        documentNumber: textOrNull(values.documentNumber),
        effectiveFrom: values.effectiveFrom.format('YYYY-MM-DD'),
        appliesFromYear: values.appliesFromYear,
        minCost: values.minCost,
        minLifeYears: values.minLifeYears,
        transitionMethod: values.transitionMethod,
        note: textOrNull(values.note),
        copyFromId: regulation ? null : (values.copyFromId ?? null),
      }
      return regulation ? depreciationApi.updateRegulation(regulation.id, body) : depreciationApi.createRegulation(body)
    },
    onSuccess: (detail) => {
      saved()
      void message.success(regulation ? 'Đã lưu bộ quy định.' : `Đã thêm bộ quy định ${detail.regulation.name}.`)
      onSaved(detail.regulation.id)
      onClose()
    },
    onError: (e) => {
      const unmapped = applyFieldErrors(form, e)
      setError(unmapped.length > 0 ? unmapped.join(' ') : null)
    },
  })
  const latest = regulations.at(-1)
  return (
    <Modal
      open
      width={720}
      title={regulation ? `Sửa bộ quy định: ${regulation.name}` : 'Thêm bộ quy định'}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={
          regulation
            ? {
                name: regulation.name,
                documentNumber: regulation.documentNumber ?? undefined,
                effectiveFrom: dayjs(regulation.effectiveFrom),
                appliesFromYear: regulation.appliesFromYear,
                minCost: regulation.minCost,
                minLifeYears: regulation.minLifeYears,
                transitionMethod: regulation.transitionMethod,
                note: regulation.note ?? undefined,
              }
            : {
                minCost: latest?.minCost ?? 10_000_000,
                minLifeYears: latest?.minLifeYears ?? 1,
                transitionMethod: latest?.transitionMethod ?? 'RemainingValueOverRemainingYears',
                copyFromId: latest?.id,
              }
        }
      >
        <Row gutter={16}>
          <Col xs={24} sm={14}>
            <Form.Item name="name" label="Tên bộ quy định" rules={required('Nhập tên bộ quy định.')}>
              <Input maxLength={200} placeholder="Ví dụ: Thông tư …/…/TT-BTC" />
            </Form.Item>
          </Col>
          <Col xs={24} sm={10}>
            <Form.Item name="documentNumber" label="Số văn bản">
              <Input maxLength={100} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="effectiveFrom" label="Ngày có hiệu lực" rules={required('Chọn ngày có hiệu lực.')}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              name="appliesFromYear"
              label="Áp dụng từ năm tài chính"
              rules={required('Nhập năm bắt đầu áp dụng.')}
              extra="Hao mòn từ năm này trở đi tính theo bộ này, đến khi có bộ sau."
            >
              <InputNumber min={2000} max={2100} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              name="minCost"
              label="Nguyên giá tối thiểu của tài sản cố định"
              rules={required('Nhập nguyên giá tối thiểu.')}
              extra="Dưới mức này là công cụ, dụng cụ: không tính hao mòn."
            >
              <MoneyInput />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="minLifeYears" label="Thời gian sử dụng tối thiểu (năm)" rules={required('Nhập thời gian sử dụng tối thiểu.')}>
              <InputNumber min={0} max={100} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item
              name="transitionMethod"
              label="Tài sản đã dùng từ trước khi áp dụng bộ này"
              rules={required('Chọn cách tính.')}
              extra="Cách tính hao mòn năm của tài sản đang dùng dở khi đổi quy định."
            >
              <Select options={TRANSITION_METHODS.map((m) => ({ value: m, label: TRANSITION_METHOD_LABELS[m] }))} />
            </Form.Item>
          </Col>
          {regulation ? null : (
            <Col span={24}>
              <Form.Item name="copyFromId" label="Chép danh mục loại tài sản và phần gắn loại thiết bị từ">
                <Select
                  allowClear
                  showSearch
                  optionFilterProp="label"
                  placeholder="Không chép (danh mục trống)"
                  options={regulations.map((r) => ({ value: r.id, label: r.name }))}
                />
              </Form.Item>
            </Col>
          )}
          <Col span={24}>
            <Form.Item name="note" label="Ghi chú">
              <Input.TextArea rows={2} maxLength={1000} />
            </Form.Item>
          </Col>
        </Row>
      </Form>
    </Modal>
  )
}

interface CategoryValues {
  code: string
  name: string
  groupName: string
  lifeYears?: number | null
  ratePercent?: number | null
  sortOrder: number
}

/** Thêm hoặc sửa một loại tài sản của bộ quy định: mã, tên, nhóm, thời gian sử dụng (năm), tỷ lệ hao mòn (% mỗi năm). */
export function CategoryModal({
  regulationId,
  category,
  groups,
  nextOrder,
  onClose,
}: {
  regulationId: string
  category: DepreciationCategory | null
  groups: string[]
  nextOrder: number
  onClose: () => void
}) {
  const [form] = Form.useForm<CategoryValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: CategoryValues) =>
      depreciationApi.saveCategory(regulationId, category?.id ?? null, {
        code: values.code.trim(),
        name: values.name.trim(),
        groupName: values.groupName.trim(),
        lifeYears: values.lifeYears ?? null,
        ratePercent: values.ratePercent ?? null,
        sortOrder: values.sortOrder,
      }),
    onSuccess: () => {
      saved()
      void message.success('Đã lưu loại tài sản.')
      onClose()
    },
    onError: (e) => {
      const unmapped = applyFieldErrors(form, e)
      setError(unmapped.length > 0 ? unmapped.join(' ') : null)
    },
  })
  return (
    <Modal
      open
      title={category ? `Sửa loại tài sản: ${category.code}` : 'Thêm loại tài sản'}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={category ?? { sortOrder: nextOrder }}
      >
        <Row gutter={16}>
          <Col xs={24} sm={8}>
            <Form.Item name="code" label="Mã loại" rules={required('Nhập mã loại.')}>
              <Input maxLength={30} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={16}>
            <Form.Item name="name" label="Tên loại tài sản" rules={required('Nhập tên loại tài sản.')}>
              <Input maxLength={300} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item name="groupName" label="Nhóm tài sản" rules={required('Nhập nhóm tài sản.')} extra="Bảng tính hao mòn cộng theo nhóm này.">
              <AutoComplete
                maxLength={200}
                options={groups.map((g) => ({ value: g, label: g }))}
                filterOption={(text, option) => (option?.value ?? '').toLocaleLowerCase('vi').includes(text.toLocaleLowerCase('vi'))}
              />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="lifeYears" label="Thời gian sử dụng (năm)" extra="Trống: ghi riêng từng tài sản.">
              <InputNumber min={1} max={100} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="ratePercent" label="Tỷ lệ hao mòn (% năm)">
              <InputNumber min={0} max={100} precision={2} decimalSeparator="," style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="sortOrder" label="Thứ tự" rules={required('Nhập thứ tự.')}>
              <InputNumber min={0} max={9999} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
        </Row>
      </Form>
    </Modal>
  )
}

/** Mở chốt hao mòn của một năm: bắt buộc ghi lý do (lưu trong lịch sử kỳ tính). */
export function ReopenModal({ year, onClose }: { year: number; onClose: () => void }) {
  const [form] = Form.useForm<{ reason: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const reopen = useMutation({
    mutationFn: (values: { reason: string }) => depreciationApi.reopen(year, values.reason.trim()),
    onSuccess: () => {
      saved()
      void message.success(`Đã mở chốt hao mòn năm ${year}.`)
      onClose()
    },
    onError: (e) => setError(errorMessage(e)),
  })
  return (
    <Modal
      open
      title={`Mở chốt hao mòn năm ${year}`}
      okText="Mở chốt"
      cancelText="Đóng"
      confirmLoading={reopen.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph type="secondary">
        Sau khi mở chốt, Phòng TCKT sửa số liệu, bấm Tính lại rồi Chốt lại. Số liệu đã chốt giữ nguyên cho đến khi tính lại.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" onFinish={(values) => reopen.mutate(values)}>
        <Form.Item name="reason" label="Lý do mở chốt" rules={[{ required: true, whitespace: true, message: 'Nhập lý do mở chốt.' }]}>
          <Input.TextArea rows={3} maxLength={500} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface FinanceValues {
  cost?: number | null
  special: boolean
  categoryCode?: string
  lifeYears?: number | null
  startYear?: number | null
  openingYear?: number | null
  openingAccumulated?: number | null
  note?: string
}

function FinanceForm({ data, onClose }: { data: AssetDepreciation; onClose: () => void }) {
  const [form] = Form.useForm<FinanceValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const locked = data.lastClosedYear !== null
  const save = useMutation({
    mutationFn: (values: FinanceValues) =>
      depreciationApi.saveFinance(data.assetId, {
        kind: values.special ? 'Special' : 'Auto',
        categoryCode: values.categoryCode ?? null,
        lifeYears: values.lifeYears ?? null,
        startYear: values.startYear ?? null,
        openingYear: values.openingYear ?? null,
        openingAccumulated: values.openingAccumulated ?? null,
        cost: values.cost ?? null,
        note: textOrNull(values.note),
      }),
    onSuccess: () => {
      saved()
      void message.success('Đã lưu thông tin kế toán của tài sản.')
      onClose()
    },
    onError: (e) => {
      const unmapped = applyFieldErrors(form, e)
      setError(unmapped.length > 0 ? unmapped.join(' ') : null)
    },
  })
  return (
    <Modal
      open
      width={720}
      title={`Thông tin kế toán: ${data.assetCode} · ${data.assetName}`}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      {locked ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Tài sản đã có hao mòn chốt đến năm ${data.lastClosedYear}: nguyên giá, năm bắt đầu và số dư đầu kỳ chỉ sửa được sau khi mở chốt; thay đổi nguyên giá ghi bằng nút Ghi thay đổi nguyên giá.`}
        />
      ) : null}
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={{
          cost: data.cost,
          special: data.finance.kind === 'Special',
          categoryCode: data.finance.categoryCode ?? undefined,
          lifeYears: data.finance.lifeYears,
          startYear: data.finance.startYear,
          openingYear: data.finance.openingYear,
          openingAccumulated: data.finance.openingAccumulated,
          note: data.finance.note ?? undefined,
        }}
      >
        <Row gutter={16}>
          <Col xs={24} sm={12}>
            <Form.Item name="cost" label="Nguyên giá theo sổ kế toán">
              <MoneyInput />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              name="startYear"
              label="Năm bắt đầu tính hao mòn"
              extra="Trống: lấy năm đưa vào sử dụng trên hồ sơ."
            >
              <InputNumber min={1950} max={2100} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="openingYear" label="Số dư tính đến 31/12 năm" extra="Năm của số hao mòn lũy kế lấy từ sổ kế toán.">
              <InputNumber min={1950} max={2100} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="openingAccumulated" label="Hao mòn lũy kế đến ngày đó">
              <MoneyInput />
            </Form.Item>
          </Col>
          <Col xs={24} sm={14}>
            <Form.Item name="categoryCode" label="Loại tài sản (ghi riêng)" extra="Trống: theo loại thiết bị đã gắn ở bộ quy định.">
              <Select
                allowClear
                showSearch
                optionFilterProp="label"
                options={data.categories.map((c) => ({
                  value: c.code,
                  label: `${c.code} · ${c.name}${c.lifeYears ? ` (${c.lifeYears} năm, ${formatRate(c.ratePercent)})` : ''}`,
                }))}
              />
            </Form.Item>
          </Col>
          <Col xs={24} sm={10}>
            <Form.Item name="lifeYears" label="Thời gian sử dụng riêng (năm)" extra="Chỉ ghi khi loại tài sản không quy định sẵn.">
              <InputNumber min={1} max={100} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item name="special" valuePropName="checked">
              <Checkbox>Tài sản cố định đặc thù (theo dõi trên sổ, không tính hao mòn)</Checkbox>
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item name="note" label="Ghi chú">
              <Input.TextArea rows={2} maxLength={500} />
            </Form.Item>
          </Col>
        </Row>
      </Form>
    </Modal>
  )
}

/** Thông tin kế toán của một tài sản (Phòng TCKT): nguyên giá, năm bắt đầu, số dư đầu kỳ, loại tài sản ghi riêng, đặc thù. */
export function AssetFinanceModal({ assetId, onClose }: { assetId: string; onClose: () => void }) {
  const query = useAssetDepreciation(assetId)
  if (query.data) {
    return <FinanceForm data={query.data} onClose={onClose} />
  }
  return (
    <Modal open title="Thông tin kế toán của tài sản" footer={null} onCancel={onClose} destroyOnHidden>
      {query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />}
    </Modal>
  )
}

interface CostChangeValues {
  changedOn: Dayjs
  reason: CostChangeReason
  direction: 'up' | 'down'
  amount: number
  documentNumber?: string
  note?: string
}

/** Ghi một lần thay đổi nguyên giá (nâng cấp, tháo dỡ, đánh giá lại…): ngày, lý do, số tiền tăng hoặc giảm, số chứng từ. */
export function CostChangeModal({ data, onClose }: { data: AssetDepreciation; onClose: () => void }) {
  const [form] = Form.useForm<CostChangeValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useDepreciationSaved()
  const { message } = App.useApp()
  const direction = Form.useWatch('direction', form)
  const amount = Form.useWatch('amount', form)
  const after = amount ? data.cost + (direction === 'down' ? -amount : amount) : null
  const save = useMutation({
    mutationFn: (values: CostChangeValues) =>
      depreciationApi.addCostChange(data.assetId, {
        changedOn: values.changedOn.format('YYYY-MM-DD'),
        reason: values.reason,
        amount: values.direction === 'down' ? -values.amount : values.amount,
        documentNumber: textOrNull(values.documentNumber),
        note: textOrNull(values.note),
      }),
    onSuccess: () => {
      saved()
      void message.success('Đã ghi thay đổi nguyên giá.')
      onClose()
    },
    onError: (e) => {
      const unmapped = applyFieldErrors(form, e)
      setError(unmapped.length > 0 ? unmapped.join(' ') : null)
    },
  })
  return (
    <Modal
      open
      title={`Ghi thay đổi nguyên giá: ${data.assetCode}`}
      okText="Ghi"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph type="secondary">
        {`Nguyên giá hiện tại: ${formatAmount(data.cost)} đ. Hao mòn tính lại từ năm của ngày thay đổi; các năm đã chốt giữ nguyên.`}
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={{ changedOn: dayjs(), direction: 'up', reason: 'Upgrade' }}
      >
        <Row gutter={16}>
          <Col xs={24} sm={12}>
            <Form.Item name="changedOn" label="Ngày thay đổi" rules={required('Chọn ngày thay đổi.')}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="reason" label="Lý do" rules={required('Chọn lý do.')}>
              <Select options={COST_CHANGE_REASONS.map((r) => ({ value: r, label: COST_CHANGE_REASON_LABELS[r] }))} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="direction" label="Tăng hay giảm" rules={required('Chọn tăng hoặc giảm.')}>
              <Select
                options={[
                  { value: 'up', label: 'Tăng nguyên giá' },
                  { value: 'down', label: 'Giảm nguyên giá' },
                ]}
              />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              name="amount"
              label="Số tiền"
              rules={required('Nhập số tiền thay đổi.')}
              extra={after !== null ? `Nguyên giá sau thay đổi: ${formatAmount(after)} đ` : undefined}
            >
              <MoneyInput min={1} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item name="documentNumber" label="Số chứng từ, quyết định">
              <Input maxLength={100} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item name="note" label="Ghi chú">
              <Input.TextArea rows={2} maxLength={500} />
            </Form.Item>
          </Col>
        </Row>
      </Form>
    </Modal>
  )
}
