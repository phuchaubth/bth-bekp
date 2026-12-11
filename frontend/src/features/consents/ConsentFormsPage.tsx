import { CheckCircleOutlined, CloudUploadOutlined, PlusOutlined, ScanOutlined } from '@ant-design/icons'
import { Alert, Button, Card, DatePicker, Flex, Input, Modal, Select, Table, Typography, type TableColumnsType } from 'antd'
import type { Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { formStatusLabels, useConsentForms, type ConsentFormListItem, type ConsentFormQuery, type ConsentFormStatus } from '../../api/consentForms'
import { useConsentTemplates } from '../../api/consentTemplates'
import { useFeatures } from '../../api/features'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { parseCccdQr } from '../patients/cccdQrParser'
import { QrScanInput } from '../patients/QrScanInput'
import { EMR_SUBMISSIONS_PATH } from './EmrSubmissionsPage'
import { FormStatusTag } from './FormStatusTag'
import { QuickConfirm } from './QuickConfirm'

const statusOptions = (Object.keys(formStatusLabels) as ConsentFormStatus[]).map((value) => ({ value, label: formStatusLabels[value] }))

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
  const { emrSend } = useFeatures()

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
    { title: 'Trạng thái', dataIndex: 'status', width: 120, render: (status: ConsentFormStatus) => <FormStatusTag status={status} /> },
    { title: 'Người lập', dataIndex: 'createdByName', width: 170 },
    { title: 'Ngày lập', dataIndex: 'createdAtUtc', width: 150, render: (value: string) => formatDateTime(value) },
    ...(canSign
      ? [
          {
            title: '',
            key: 'confirm',
            width: 120,
            fixed: 'right' as const,
            render: (_: unknown, form: ConsentFormListItem) =>
              form.status === 'PendingSignature' && (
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
        title="Phiếu đồng thuận"
        extra={
          <Flex gap={8} wrap>
            {/* Quyết định 111: gửi PDF phiếu đã ký lên EMR, chỉ khi máy chủ đã cấu hình. */}
            {canSign && emrSend && (
              <Link to={EMR_SUBMISSIONS_PATH}>
                <Button icon={<CloudUploadOutlined />}>Gửi EMR</Button>
              </Link>
            )}
            {hasPermission(Permissions.ConsentsCreate) && (
              <Button type="primary" icon={<PlusOutlined />} onClick={() => navigate('/phieu-dong-thuan/tao-moi')}>
                Lập phiếu
              </Button>
            )}
          </Flex>
        }
      />
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }}>
          <Input.Search
            allowClear
            placeholder="Tìm theo số phiếu, họ tên, mã người bệnh, số CCCD"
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
            onChange={(status?: ConsentFormStatus) => update({ status })}
            style={{ width: 160 }}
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
            title={`Phiếu của người bệnh ${scannedName} (theo CCCD vừa quét). Phiếu đang chờ ký: bấm “Xác nhận” để ký xác nhận ngay.`}
            style={{ marginBottom: 16 }}
          />
        )}
        {isError && <Alert type="error" showIcon title={errorMessage(error)} style={{ marginBottom: 16 }} />}
        <Table<ConsentFormListItem>
          rowKey="id"
          columns={columns}
          dataSource={data?.items}
          loading={isPending || isFetching}
          scroll={{ x: 1100 }}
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
