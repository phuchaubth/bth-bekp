import { CheckCircleOutlined, PlusOutlined, ScanOutlined } from '@ant-design/icons'
import { Alert, Button, Card, DatePicker, Flex, Input, Modal, Select, Table, Typography, type TableColumnsType } from 'antd'
import type { Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import {
  formStatusLabels,
  useConsentForms,
  type ConsentFormListItem,
  type ConsentFormQuery,
  type ConsentFormStatus,
  type ConsentSigningStage,
} from '../../api/consentForms'
import { useConsentTemplates } from '../../api/consentTemplates'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { parseCccdQr } from '../patients/cccdQrParser'
import { QrScanInput } from '../patients/QrScanInput'
import { FormStatusTag } from './FormStatusTag'
import { QuickConfirm } from './QuickConfirm'

/** Lọc theo trạng thái, hoặc phiếu chờ ký đang chờ người bệnh hay chờ bệnh viện ký xác nhận (quyết định 117). */
type StatusFilter = ConsentFormStatus | ConsentSigningStage

const statusOptions: { value: StatusFilter; label: string }[] = [
  { value: 'Draft', label: formStatusLabels.Draft },
  { value: 'PendingSignature', label: 'Chờ ký (tất cả)' },
  { value: 'AwaitingPatient', label: 'Chờ người bệnh ký' },
  { value: 'AwaitingHospital', label: 'Chờ bệnh viện ký xác nhận' },
  { value: 'Completed', label: formStatusLabels.Completed },
  { value: 'Cancelled', label: formStatusLabels.Cancelled },
  { value: 'Revoked', label: formStatusLabels.Revoked },
]

const isStage = (value: StatusFilter): value is ConsentSigningStage => value === 'AwaitingPatient' || value === 'AwaitingHospital'

/** Màn hình 3: danh sách phiếu (lọc, phân trang ở máy chủ; chỉ thấy phiếu trong phạm vi khoa). */
export function ConsentFormsPage() {
  const { hasPermission } = useAuth()
  const navigate = useNavigate()
  const [query, setQuery] = useState<ConsentFormQuery>({ page: 1, pageSize: 20 })
  const { data, isPending, isFetching, isError, error } = useConsentForms(query)
  const templates = useConsentTemplates(true, hasPermission(Permissions.TemplatesRead))
  const update = (patch: Partial<ConsentFormQuery>) => setQuery((current) => ({ ...current, ...patch, page: 1 }))
  const [keyword, setKeyword] = useState('')
  const [scanOpen, setScanOpen] = useState(false)
  const [scanError, setScanError] = useState<string | null>(null)
  // Người bệnh vừa quét CCCD: hiện tên để nhân viên biết danh sách đang lọc theo ai.
  const [scannedName, setScannedName] = useState<string | null>(null)
  const [confirmId, setConfirmId] = useState<string | null>(null)
  const canSign = hasPermission(Permissions.ConsentsSign)

  const search = (text: string) => {
    setKeyword(text)
    setScannedName(null)
    update({ keyword: text.trim() || undefined })
  }

  /** Quét mã QR trên CCCD (quyết định 110): lọc danh sách theo số CCCD, chỉ còn phiếu của người bệnh đó. */
  const onScan = (raw: string) => {
    const parsed = parseCccdQr(raw)
    if (!parsed.ok) {
      setScanError(parsed.errors.join(' '))
      return
    }
    setScanError(null)
    setScanOpen(false)
    setKeyword(parsed.card.citizenId)
    setScannedName(parsed.card.fullName)
    update({ keyword: parsed.card.citizenId })
  }

  const columns: TableColumnsType<ConsentFormListItem> = [
    {
      title: 'Số phiếu',
      dataIndex: 'formNo',
      width: 170,
      fixed: 'left',
      render: (formNo: string, form) => (
        <Link to={`/phieu-dong-thuan/${form.id}`} style={{ fontVariantNumeric: 'tabular-nums' }}>
          {formNo}
        </Link>
      ),
    },
    {
      title: 'Người bệnh',
      key: 'patient',
      width: 220,
      render: (_, form) => (
        <Flex vertical>
          <Typography.Text strong>{form.patientName}</Typography.Text>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {form.patientCode ?? 'Chưa có mã người bệnh'}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: 'Mẫu phiếu',
      key: 'template',
      width: 280,
      render: (_, form) => (
        <Flex vertical>
          <Typography.Text>{form.templateName}</Typography.Text>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {form.templateCode} · phiên bản {form.templateVersionNo}
          </Typography.Text>
        </Flex>
      ),
    },
    { title: 'Khoa/phòng', dataIndex: 'departmentName', width: 170 },
    {
      title: 'Trạng thái',
      dataIndex: 'status',
      width: 170,
      // Quyết định 117: phiếu chờ ký ghi rõ đang chờ người bệnh ký hay chờ bệnh viện ký xác nhận.
      render: (status: ConsentFormStatus, form) =>
        status === 'PendingSignature' ? (
          <Flex vertical gap={2} align="flex-start">
            <FormStatusTag status={status} />
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {form.awaitingHospital ? 'Chờ bệnh viện xác nhận' : 'Chờ người bệnh ký'}
            </Typography.Text>
          </Flex>
        ) : (
          <FormStatusTag status={status} />
        ),
    },
    { title: 'Người lập', dataIndex: 'createdByName', width: 170 },
    { title: 'Ngày lập', dataIndex: 'createdAtUtc', width: 150, render: (value: string) => formatDateTime(value) },
    ...(canSign
      ? [
          {
            title: '',
            key: 'confirm',
            width: 120,
            fixed: 'right' as const,
            // Bệnh viện chỉ ký xác nhận sau khi người bệnh đã ký (quyết định 117: phiếu người bệnh chưa ký không có nút).
            render: (_: unknown, form: ConsentFormListItem) =>
              form.status === 'PendingSignature' &&
              form.awaitingHospital && (
                <Button size="small" icon={<CheckCircleOutlined />} onClick={() => setConfirmId(form.id)}>
                  Xác nhận
                </Button>
              ),
          },
        ]
      : []),
  ]

  return (
    <>
      <PageHeader
        title="Phiếu đăng ký khám bệnh ngoại trú"
        extra={
          hasPermission(Permissions.ConsentsCreate) && (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => navigate('/phieu-dong-thuan/tao-moi')}>
              Lập phiếu
            </Button>
          )
        }
      />
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          <Input.Search
            allowClear
            placeholder="Tìm theo họ tên, số CCCD, số phiếu, mã người bệnh"
            aria-label="Tìm phiếu"
            value={keyword}
            onChange={(e) => setKeyword(e.target.value)}
            onSearch={search}
            style={{ width: 340, maxWidth: '100%' }}
          />
          <Button icon={<ScanOutlined />} onClick={() => setScanOpen(true)}>
            Quét CCCD
          </Button>
          <Select
            allowClear
            placeholder="Trạng thái"
            aria-label="Lọc theo trạng thái"
            options={statusOptions}
            onChange={(value?: StatusFilter) =>
              update(value && isStage(value) ? { status: undefined, stage: value } : { status: value, stage: undefined })
            }
            style={{ width: 220 }}
            popupMatchSelectWidth={false}
          />
          {templates.data && (
            <Select
              allowClear
              placeholder="Mẫu phiếu"
              aria-label="Lọc theo mẫu phiếu"
              options={templates.data.map((t) => ({ value: t.id, label: `${t.code} – ${t.name}` }))}
              onChange={(templateId?: string) => update({ templateId })}
              style={{ width: 280, maxWidth: '100%' }}
              popupMatchSelectWidth={false}
            />
          )}
          <DatePicker.RangePicker
            format="DD/MM/YYYY"
            placeholder={['Từ ngày', 'Đến ngày']}
            onChange={(range) => {
              const [from, to] = (range ?? []) as (Dayjs | null)[]
              update({ from: from?.format('YYYY-MM-DD'), to: to?.format('YYYY-MM-DD') })
            }}
          />
        </Flex>
        {scannedName && (
          <Alert
            type="info"
            showIcon
            title={`Phiếu của người bệnh ${scannedName} (theo CCCD vừa quét). Phiếu người bệnh đã ký, chờ bệnh viện xác nhận: bấm “Xác nhận” để ký xác nhận ngay.`}
            style={{ marginBottom: 16 }}
          />
        )}
        {isError && <Alert type="error" showIcon title={errorMessage(error)} style={{ marginBottom: 16 }} />}
        <Table<ConsentFormListItem>
          rowKey="id"
          columns={columns}
          dataSource={data?.items}
          loading={isPending || isFetching}
          scroll={{ x: 1150 }}
          locale={{ emptyText: 'Chưa có phiếu nào.' }}
          pagination={{
            current: query.page,
            pageSize: query.pageSize,
            total: data?.totalCount,
            showSizeChanger: true,
            showTotal: (total) => `Tổng ${total} phiếu`,
            onChange: (page, pageSize) => setQuery((current) => ({ ...current, page, pageSize })),
          }}
          onRow={(form) => ({ onDoubleClick: () => navigate(`/phieu-dong-thuan/${form.id}`) })}
        />
      </Card>
      <Modal
        open={scanOpen}
        title="Quét CCCD của người bệnh"
        footer={null}
        destroyOnHidden
        onCancel={() => {
          setScanOpen(false)
          setScanError(null)
        }}
      >
        <Typography.Paragraph type="secondary">
          Quét mã QR trên CCCD (máy quét 2D, camera hoặc chụp ảnh) để chỉ hiện phiếu của người bệnh này.
        </Typography.Paragraph>
        <QrScanInput onScan={onScan} autoFocus />
        {scanError && <Alert type="warning" showIcon title={scanError} style={{ marginTop: 12 }} />}
      </Modal>
      {confirmId && <QuickConfirm formId={confirmId} onClose={() => setConfirmId(null)} />}
    </>
  )
}
