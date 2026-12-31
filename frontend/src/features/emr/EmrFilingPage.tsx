import { CloudUploadOutlined, FilePdfOutlined, ReloadOutlined } from '@ant-design/icons'
import { Alert, Button, Card, DatePicker, Flex, Segmented, Select, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import { emrApi, useEmrForms, type EmrFormItem, type EmrFormKind, type EmrFormQuery } from '../../api/emr'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { assessmentDetailPath } from '../assessments/assessmentAccess'
import { formPath } from '../consents/formPaths'
import { PdfModal } from '../nursing/NursingReportFields'
import { EmrTargetBanner } from './EmrTargetBanner'
import { branchName } from './folderTree'
import { HisAccountLinkStatus } from './HisAccountLinkStatus'
import { SendToHisModal } from './SendToHisModal'

type View = 'waiting' | 'failed' | 'notReady' | 'sent' | 'all'

const inView: Record<View, (item: EmrFormItem) => boolean> = {
  waiting: (item) => item.state === 'Ready' || item.state === 'Sending',
  failed: (item) => item.state === 'Failed',
  notReady: (item) => item.state === 'NotReady',
  sent: (item) => item.state === 'Sent',
  all: () => true,
}

const viewLabels: Record<View, string> = {
  waiting: 'Chưa gửi',
  failed: 'Lỗi',
  notReady: 'Chưa đủ điều kiện',
  sent: 'Đã lên HIS',
  all: 'Tất cả',
}

const views = Object.keys(viewLabels) as View[]

const canSend = (item: EmrFormItem) => item.state === 'Ready' || item.state === 'Failed'

const rowKeyOf = (item: { kind: EmrFormKind; formId: string }) => `${item.kind}:${item.formId}`

const small = { fontSize: 12 }

/**
 * Chọn nhanh khoảng ngày: khoa có khi làm bệnh án nội trú vào hôm sau, nên hay phải mở lại phiếu của những ngày trước. Nút nằm trên trang vì
 * bảng lịch rộng hơn màn hình điện thoại.
 */
const quickDates: [label: string, days: number][] = [
  ['Hôm nay', 1],
  ['Hôm qua và hôm nay', 2],
  ['7 ngày qua', 7],
]

function StateCell({ item, onOpenPdf }: { item: EmrFormItem; onOpenPdf: () => void }) {
  const earlier = item.earlierVersionSent && (
    <Typography.Text type="warning" style={small}>
      HIS còn bản của lần ký trước, cần gỡ bản đó trên HIS.
    </Typography.Text>
  )
  if (item.state === 'Sent') {
    return (
      <Flex vertical align="start">
        <Flex align="center" gap={4}>
          <Tag color="success">Đã lên HIS</Tag>
          {item.submissionId && (
            <Button type="link" size="small" icon={<FilePdfOutlined />} aria-label={`Xem PDF đã gửi của phiếu ${item.formNo}`} onClick={onOpenPdf}>
              Xem PDF đã gửi
            </Button>
          )}
        </Flex>
        <Typography.Text type="secondary" style={small}>
          {formatDateTime(item.sentAtUtc)}
          {item.sentByName ? ` · ${item.sentByName}` : ''}
        </Typography.Text>
        {earlier}
      </Flex>
    )
  }
  const [color, label] =
    item.state === 'Sending'
      ? ['processing', 'Đang gửi']
      : item.state === 'Failed'
        ? ['error', 'Gửi lỗi']
        : item.state === 'NotReady'
          ? ['warning', 'Chưa đủ điều kiện']
          : ['default', 'Chưa gửi']
  return (
    <Flex vertical align="start">
      <Tag color={color}>{label}</Tag>
      {item.note && (
        <Typography.Text type={item.state === 'Failed' ? 'danger' : 'secondary'} style={small}>
          {item.note}
        </Typography.Text>
      )}
      {earlier}
    </Flex>
  )
}

/**
 * Quyết định 196: đẩy PDF phiếu đã ký (phiếu đăng ký khám bệnh, giấy cam kết nhập viện, phiếu nhận định ban đầu) lên bệnh án của lượt
 * tiếp nhận trên HIS. Nhân viên chọn ngày ký, chọn phiếu rồi bấm gửi; mỗi bản ký chỉ lên HIS một lần. Trang cũng cho biết phiếu nào đã
 * lên, lỗi, còn thiếu gì.
 */
export function EmrFilingPage() {
  const { user, hasPermission } = useAuth()
  const scopeAll = hasPermission(Permissions.ScopeAllDepartments)
  const myDepartments = accountDepartments(user)
  const departments = useDepartments(false)
  const [query, setQuery] = useState<EmrFormQuery>({})
  const [view, setView] = useState<View>('waiting')
  const [kind, setKind] = useState<EmrFormKind | undefined>()
  const [selected, setSelected] = useState<string[]>([])
  const [sending, setSending] = useState<EmrFormItem[] | null>(null)
  const [pdf, setPdf] = useState<EmrFormItem | null>(null)
  const list = useEmrForms(query)
  const data = list.data
  const items = (data?.items ?? []).filter((item) => !kind || item.kind === kind)
  const shown = items.filter(inView[view])
  const ready = Boolean(data?.target && data.enabled)
  const chosen = shown.filter((item) => canSend(item) && selected.includes(rowKeyOf(item)))

  const change = (next: EmrFormQuery) => {
    setSelected([])
    setQuery((current) => ({ ...current, ...next }))
  }

  const columns: TableColumnsType<EmrFormItem> = [
    {
      title: 'Số phiếu',
      key: 'formNo',
      width: 160,
      render: (_, item) => (
        <Link
          to={item.kind === 'ConsentForm' ? formPath(item.templateCode, item.formId) : assessmentDetailPath(item.formId)}
          style={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}
        >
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
          <Typography.Text type="secondary" style={small}>
            {item.patientCode ?? 'Chưa có mã y tế'}
          </Typography.Text>
        </Flex>
      ),
    },
    // Đứng ngay sau người bệnh: màn hình hẹp vẫn thấy mà không phải kéo ngang.
    { title: 'Trạng thái', key: 'state', width: 280, render: (_, item) => <StateCell item={item} onOpenPdf={() => setPdf(item)} /> },
    { title: 'Ký xong', dataIndex: 'completedAtUtc', width: 140, render: (value: string) => formatDateTime(value) },
    { title: 'Lượt tiếp nhận', dataIndex: 'encounterNo', width: 150, render: (value: string | null) => value ?? '—' },
    {
      title: 'Mẫu phiếu',
      key: 'template',
      width: 260,
      render: (_, item) => (
        <Flex vertical>
          <Typography.Text>{item.templateName}</Typography.Text>
          <Typography.Text type="secondary" style={small}>
            {item.templateCode} · {item.departmentName}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: 'Nơi lưu trên HIS',
      key: 'place',
      width: 220,
      render: (_, item) =>
        item.documentTypeName ? (
          <Flex vertical>
            <Typography.Text>{`${branchName(item.folderInpatient === true)} › ${item.folderName}`}</Typography.Text>
            <Typography.Text type="secondary" style={small}>
              {item.documentTypeName}
            </Typography.Text>
          </Flex>
        ) : (
          '—'
        ),
    },
  ]

  return (
    <>
      <PageHeader
        title="Đẩy PDF lên HIS"
        extra={
          <Button
            type="primary"
            icon={<CloudUploadOutlined />}
            disabled={!ready || !data?.account.linked || chosen.length === 0}
            // Phiếu ngoại trú gửi trước: HIS lỗi riêng ở phần bệnh án nội trú làm dừng lượt gửi thì các phiếu này đã lên rồi.
            onClick={() => setSending([...chosen].sort((a, b) => Number(a.folderInpatient) - Number(b.folderInpatient)))}
          >
            {chosen.length > 0 ? `Gửi ${chosen.length} phiếu lên HIS` : 'Gửi lên HIS'}
          </Button>
        }
      />
      <Card>
        <Typography.Paragraph type="secondary">
          Phiếu đăng ký khám, giấy cam kết nhập viện và phiếu nhận định ban đầu đã ký xong. Chọn phiếu rồi bấm gửi: PDF đã ký được đính
          kèm vào bệnh án của đúng lượt tiếp nhận trên HIS, đứng tên bạn. Mỗi phiếu chỉ lên một lần, bấm lại không bị trùng. Giấy cam kết nhập
          viện nằm trong bệnh án nội trú nên chỉ gửi được khi khoa đã làm bệnh án trên HIS.
        </Typography.Paragraph>
        {data && !data.target && (
          <Alert type="warning" showIcon title="Máy chủ chưa cấu hình nối HIS để đẩy PDF. Liên hệ phòng CNTT." style={{ marginBottom: 16 }} />
        )}
        {data?.target && !data.enabled && (
          <Alert
            type="warning"
            showIcon
            title="Việc đẩy PDF lên HIS đang tắt. Quản trị bật ở Quản trị → Cấu hình hệ thống."
            style={{ marginBottom: 16 }}
          />
        )}
        {data?.target && <EmrTargetBanner target={data.target} />}
        {data?.target && (
          <div style={{ marginBottom: 16 }}>
            <HisAccountLinkStatus account={data.account} />
          </div>
        )}
        <Flex gap={12} wrap align="center" style={{ marginBottom: 16 }}>
          <DatePicker.RangePicker
            format="DD/MM/YYYY"
            aria-label="Ngày ký xong"
            allowClear={false}
            value={query.from && query.to ? [dayjs(query.from), dayjs(query.to)] : data ? [dayjs(data.from), dayjs(data.to)] : null}
            onChange={(range) => {
              const [from, to] = (range ?? []) as (Dayjs | null)[]
              change({ from: from?.format('YYYY-MM-DD'), to: to?.format('YYYY-MM-DD') })
            }}
          />
          <Flex gap={4} wrap>
            {quickDates.map(([label, days]) => (
              <Button
                key={label}
                size="small"
                onClick={() => change({ from: dayjs().subtract(days - 1, 'day').format('YYYY-MM-DD'), to: dayjs().format('YYYY-MM-DD') })}
              >
                {label}
              </Button>
            ))}
          </Flex>
          <Select<EmrFormKind>
            allowClear
            placeholder="Loại phiếu (tất cả)"
            aria-label="Loại phiếu"
            style={{ width: 320, maxWidth: '100%' }}
            value={kind}
            options={[
              { value: 'ConsentForm', label: 'Phiếu đăng ký khám, cam kết nhập viện' },
              { value: 'Assessment', label: 'Phiếu nhận định ban đầu' },
            ]}
            onChange={(value?: EmrFormKind) => {
              setSelected([])
              setKind(value)
            }}
          />
          {(scopeAll || myDepartments.length > 1) && (
            <Select
              allowClear
              placeholder={scopeAll ? 'Khoa/phòng (toàn viện)' : 'Khoa/phòng (các khoa của bạn)'}
              aria-label="Khoa/phòng"
              style={{ minWidth: 200 }}
              options={(scopeAll ? (departments.data ?? []) : myDepartments).map((d) => ({ value: d.id, label: d.name }))}
              value={query.departmentId}
              onChange={(departmentId?: string) => change({ departmentId })}
              popupMatchSelectWidth={false}
            />
          )}
          <Button icon={<ReloadOutlined />} loading={list.isFetching} onClick={() => void list.refetch()}>
            Tải lại
          </Button>
        </Flex>
        <div style={{ marginBottom: 16, maxWidth: '100%', overflowX: 'auto' }}>
          <Segmented<View>
            aria-label="Trạng thái"
            value={view}
            onChange={(value) => {
              setSelected([])
              setView(value)
            }}
            options={views.map((value) => ({ value, label: `${viewLabels[value]} (${items.filter(inView[value]).length})` }))}
          />
        </div>
        {list.isError && <Alert type="error" showIcon title={errorMessageWithDetails(list.error)} style={{ marginBottom: 16 }} />}
        {data?.truncated && (
          <Alert
            type="info"
            showIcon
            title="Có nhiều phiếu hơn số hiện được. Thu hẹp khoảng ngày hoặc chọn khoa để xem hết."
            style={{ marginBottom: 16 }}
          />
        )}
        <Table<EmrFormItem>
          rowKey={rowKeyOf}
          size="small"
          columns={columns}
          dataSource={shown}
          loading={list.isPending}
          scroll={{ x: 1450 }}
          locale={{ emptyText: view === 'all' ? 'Không có phiếu ký xong trong khoảng ngày này.' : `Không có phiếu nào ở mục "${viewLabels[view]}".` }}
          pagination={{ defaultPageSize: 50, showSizeChanger: true, pageSizeOptions: [50, 100, 200, 500], showTotal: (total) => `${total} phiếu` }}
          rowSelection={
            ready
              ? {
                  selectedRowKeys: chosen.map(rowKeyOf),
                  onChange: (keys) => setSelected(keys.map(String)),
                  getCheckboxProps: (item) => ({ disabled: !canSend(item), 'aria-label': `Chọn phiếu ${item.formNo}` }),
                  selections: [Table.SELECTION_ALL, Table.SELECTION_NONE],
                }
              : undefined
          }
        />
      </Card>
      {sending && data && (
        <SendToHisModal
          items={sending}
          maxBatch={data.maxBatch}
          onClose={() => {
            setSending(null)
            setSelected([])
          }}
        />
      )}
      <PdfModal
        open={pdf !== null}
        title={`PDF đã gửi: phiếu ${pdf?.formNo ?? ''}`}
        fileName={`${pdf?.formNo ?? 'phieu'}.pdf`}
        queryKey={['emr-sent-pdf', pdf?.submissionId]}
        load={() => emrApi.sentPdf(pdf!.submissionId!)}
        onClose={() => setPdf(null)}
      />
    </>
  )
}
