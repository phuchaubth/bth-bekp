import { CloudUploadOutlined, FilePdfOutlined, ReloadOutlined } from '@ant-design/icons'
import { useIsFetching, useQueryClient } from '@tanstack/react-query'
import { Alert, Button, Card, DatePicker, Flex, Segmented, Select, Table, Tabs, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import {
  emrApi,
  emrKeys,
  useEmrForms,
  useEmrRemovals,
  useEmrSummary,
  type EmrFormItem,
  type EmrFormKind,
  type EmrRange,
} from '../../api/emr'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { PdfModal } from '../nursing/NursingReportFields'
import { EmrAutoStatusAlert } from './EmrAutoStatusAlert'
import { EmrFormLink, EmrPatientCell, EmrPlaceCell } from './EmrFormCells'
import { EmrReconcileTab } from './EmrReconcileTab'
import { EmrRemovalsTab } from './EmrRemovalsTab'
import { countDays, countItems, formStates, isInView, isUnsentView, viewLabels, views, type EmrView, type ViewCounts } from './emrStates'
import { EmrTargetBanner } from './EmrTargetBanner'
import { HisAccountLinkStatus } from './HisAccountLinkStatus'
import { SendToHisModal } from './SendToHisModal'
import { SkipFormsModal } from './SkipFormsModal'

const FORMS_TAB = 'phieu'
const REMOVALS_TAB = 'can-go'
const RECONCILE_TAB = 'doi-chieu'
const tabs = [FORMS_TAB, REMOVALS_TAB, RECONCILE_TAB]

const DAY = 'YYYY-MM-DD'

/** Khoảng ngày trên địa chỉ trang; thiếu, sai dạng hoặc ngược thì bỏ, máy chủ lấy hôm nay. */
function rangeOf(params: URLSearchParams): EmrRange {
  const [from, to] = [params.get('tu'), params.get('den')]
  const isDay = (value: string | null): value is string => dayjs(value).format(DAY) === value
  return isDay(from) && isDay(to) && from <= to ? { from, to } : {}
}

const canSend = (item: EmrFormItem) => formStates[item.state].canSend
const canSkip = (item: EmrFormItem) => formStates[item.state].canSkip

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
  const { label, color } = formStates[item.state]
  const sent = item.state === 'Sent'
  return (
    <Flex vertical align="start">
      <Flex align="center" gap={4}>
        <Tag color={color}>{label}</Tag>
        {sent && item.submissionId && (
          <Button type="link" size="small" icon={<FilePdfOutlined />} aria-label={`Xem PDF đã gửi của phiếu ${item.formNo}`} onClick={onOpenPdf}>
            Xem PDF đã gửi
          </Button>
        )}
      </Flex>
      {sent && (
        <Typography.Text type="secondary" style={small}>
          {formatDateTime(item.sentAtUtc)}
          {item.sentByName ? ` · ${item.sentByName}` : ''}
          {item.automatic ? ' (tự gửi)' : ''}
        </Typography.Text>
      )}
      {sent && item.attachmentId && (
        <Typography.Text type="secondary" style={small} copyable={{ text: item.attachmentId }}>
          Mã đối chiếu
        </Typography.Text>
      )}
      {item.state === 'Waiting' && item.plannedAtUtc && (
        <Typography.Text type="secondary" style={small}>
          Dự kiến từ {formatDateTime(item.plannedAtUtc)}
        </Typography.Text>
      )}
      {item.note && (
        <Typography.Text type={item.state === 'Failed' ? 'danger' : 'secondary'} style={small}>
          {item.note}
        </Typography.Text>
      )}
      {item.earlierVersionSent && (
        <Typography.Text type="warning" style={small}>
          HIS còn bản của lần ký trước, cần gỡ bản đó trên HIS.
        </Typography.Text>
      )}
    </Flex>
  )
}

/**
 * Quyết định 196: đẩy PDF phiếu đã ký (phiếu đăng ký khám bệnh, giấy cam kết nhập viện, phiếu nhận định ban đầu) lên bệnh án của lượt
 * tiếp nhận trên HIS. Nhân viên chọn ngày ký, chọn phiếu rồi bấm gửi; mỗi bản ký chỉ lên HIS một lần. Trang cũng cho biết phiếu nào đã
 * lên, lỗi, còn thiếu gì. Quyết định 206: phần mềm tự gửi phiếu ký xong nên trang có thêm tình trạng việc tự gửi, đánh dấu không gửi, các
 * file phải gỡ trên HIS và bảng đối chiếu theo ngày.
 *
 * Địa chỉ trang: `tab` (phieu, can-go, doi-chieu), `xem` (mục của danh sách phiếu, xem `viewLabels`), `tu`, `den` (yyyy-MM-dd).
 */
export function EmrFilingPage() {
  const { user, hasPermission } = useAuth()
  const scopeAll = hasPermission(Permissions.ScopeAllDepartments)
  const myDepartments = accountDepartments(user)
  const departments = useDepartments(false)
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const [departmentId, setDepartmentId] = useState<string | undefined>()
  const [kind, setKind] = useState<EmrFormKind | undefined>()
  const [selected, setSelected] = useState<string[]>([])
  const [sending, setSending] = useState<EmrFormItem[] | null>(null)
  const [skipping, setSkipping] = useState<EmrFormItem[] | null>(null)
  const [pdf, setPdf] = useState<EmrFormItem | null>(null)
  const tab = tabs.find((key) => key === params.get('tab')) ?? FORMS_TAB
  const view = views.find((key) => key === params.get('xem')) ?? 'waiting'
  const range: EmrRange = { ...rangeOf(params), departmentId }
  const unsent = isUnsentView(view)
  const list = useEmrForms({ ...range, unsent })
  const summary = useEmrSummary(range)
  const removals = useEmrRemovals()
  const fetching = useIsFetching({ queryKey: emrKeys.forms }) > 0
  const data = list.data
  const items = (data?.items ?? []).filter((item) => !kind || item.kind === kind)
  const shown = items.filter((item) => isInView(item, view))
  const ready = Boolean(data?.target && data.enabled)
  const chosen = shown.filter((item) => (canSend(item) || canSkip(item)) && selected.includes(rowKeyOf(item)))
  const sendable = chosen.filter(canSend)
  const skippable = chosen.filter(canSkip)

  // Số ở nhãn đếm trong danh sách đang hiện, để nhãn luôn khớp với các dòng bên dưới. Danh sách có giới hạn số phiếu và thường chỉ gồm phiếu chưa
  // lên HIS, nên mục nào không đếm được thì lấy số của bảng đối chiếu (bảng không lọc theo loại phiếu); vẫn không biết chắc thì không ghi số.
  const counts: ViewCounts = {
    ...(!kind && summary.data && !summary.isPlaceholderData ? countDays(summary.data.days) : {}),
    ...(data && !data.truncated && !list.isPlaceholderData ? countItems(items, unsent) : {}),
  }

  const change = (changes: Record<string, string | undefined>) => {
    setSelected([])
    const next = new URLSearchParams(params)
    for (const [name, value] of Object.entries(changes)) {
      if (value) {
        next.set(name, value)
      } else {
        next.delete(name)
      }
    }
    setParams(next, { replace: true })
  }

  /** Phần mềm tự gửi trong lúc trang đang mở, nên sang mục, thẻ khác thì hỏi lại. Đang hỏi dở thì chờ câu trả lời đó. */
  const refresh = (queryKey: readonly string[]) => void queryClient.invalidateQueries({ queryKey }, { cancelRefetch: false })

  /** Mở các phiếu của một số trong bảng đối chiếu. Thêm một bước vào lịch sử trang: bấm Quay lại là về bảng. */
  const openDay = (day: string, target: EmrView) => {
    setSelected([])
    // Bảng đối chiếu tính cả hai loại phiếu.
    setKind(undefined)
    setParams({ xem: target, tu: day, den: day })
  }

  const columns: TableColumnsType<EmrFormItem> = [
    { title: 'Số phiếu', key: 'formNo', width: 160, render: (_, item) => <EmrFormLink form={item} /> },
    { title: 'Người bệnh', key: 'patient', width: 200, render: (_, item) => <EmrPatientCell form={item} /> },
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
    { title: 'Nơi lưu trên HIS', key: 'place', width: 220, render: (_, item) => <EmrPlaceCell form={item} /> },
  ]

  const filters = (
    <Flex gap={12} wrap align="center" style={{ marginBottom: 16 }}>
      <DatePicker.RangePicker
        format="DD/MM/YYYY"
        aria-label="Ngày ký xong"
        allowClear={false}
        value={range.from && range.to ? [dayjs(range.from), dayjs(range.to)] : data ? [dayjs(data.from), dayjs(data.to)] : null}
        onChange={(dates) => {
          const [from, to] = (dates ?? []) as (Dayjs | null)[]
          change({ tu: from?.format(DAY), den: to?.format(DAY) })
        }}
      />
      <Flex gap={4} wrap>
        {quickDates.map(([label, days]) => (
          <Button
            key={label}
            size="small"
            onClick={() => change({ tu: dayjs().subtract(days - 1, 'day').format(DAY), den: dayjs().format(DAY) })}
          >
            {label}
          </Button>
        ))}
      </Flex>
      {tab === FORMS_TAB && (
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
      )}
      {(scopeAll || myDepartments.length > 1) && (
        <Select
          allowClear
          placeholder={scopeAll ? 'Khoa/phòng (toàn viện)' : 'Khoa/phòng (các khoa của bạn)'}
          aria-label="Khoa/phòng"
          style={{ minWidth: 200 }}
          options={(scopeAll ? (departments.data ?? []) : myDepartments).map((d) => ({ value: d.id, label: d.name }))}
          value={departmentId}
          onChange={(value?: string) => {
            setSelected([])
            setDepartmentId(value)
          }}
          popupMatchSelectWidth={false}
        />
      )}
      <Button icon={<ReloadOutlined />} loading={fetching} onClick={() => void queryClient.invalidateQueries({ queryKey: emrKeys.forms })}>
        Tải lại
      </Button>
    </Flex>
  )

  return (
    <>
      <PageHeader
        title="Đẩy PDF lên HIS"
        extra={
          tab === FORMS_TAB && (
            <Flex gap={8} wrap>
              <Button disabled={!ready || skippable.length === 0} onClick={() => setSkipping(skippable)}>
                Không gửi
              </Button>
              <Button
                type="primary"
                icon={<CloudUploadOutlined />}
                disabled={!ready || !data?.account.linked || sendable.length === 0}
                // Phiếu ngoại trú gửi trước: HIS lỗi riêng ở phần bệnh án nội trú làm dừng lượt gửi thì các phiếu này đã lên rồi.
                onClick={() => setSending([...sendable].sort((a, b) => Number(a.folderInpatient) - Number(b.folderInpatient)))}
              >
                {sendable.length > 0 ? `Gửi ${sendable.length} phiếu lên HIS` : 'Gửi lên HIS'}
              </Button>
            </Flex>
          )
        }
      />
      <Card>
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
        {data?.auto && <EmrAutoStatusAlert auto={data.auto} asOf={list.dataUpdatedAt} />}
        <Tabs
          activeKey={tab}
          destroyOnHidden
          onChange={(key) => {
            change({ tab: key === FORMS_TAB ? undefined : key })
            refresh(emrKeys.forms)
          }}
          items={[
            {
              key: FORMS_TAB,
              label: 'Phiếu',
              children: (
                <>
                  <Typography.Paragraph type="secondary">
                    Phiếu đăng ký khám, giấy cam kết nhập viện và phiếu nhận định ban đầu đã ký xong. Chọn phiếu rồi bấm gửi: PDF đã ký được
                    đính kèm vào bệnh án của đúng lượt tiếp nhận trên HIS, đứng tên bạn. Mỗi phiếu chỉ lên một lần, bấm lại không bị trùng.
                    Giấy cam kết nhập viện nằm trong bệnh án nội trú nên chỉ gửi được khi khoa đã làm bệnh án trên HIS.
                    {data?.auto && ' Phiếu “Chưa gửi” phần mềm không tự gửi, phải chọn rồi bấm gửi.'}
                  </Typography.Paragraph>
                  {filters}
                  <div style={{ marginBottom: 16, maxWidth: '100%', overflowX: 'auto' }}>
                    <Segmented<EmrView>
                      aria-label="Trạng thái"
                      value={view}
                      onChange={(value) => {
                        change({ xem: value === 'waiting' ? undefined : value })
                        // Mục dùng danh sách khác thì danh sách đó tự tải.
                        refresh(isUnsentView(value) === unsent ? emrKeys.forms : emrKeys.summary)
                      }}
                      options={views.map((value) => ({
                        value,
                        label: counts[value] === undefined ? viewLabels[value] : `${viewLabels[value]} (${counts[value]})`,
                      }))}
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
                    loading={list.isPending || list.isPlaceholderData}
                    scroll={{ x: 1450 }}
                    locale={{
                      emptyText: view === 'all' ? 'Không có phiếu ký xong trong khoảng ngày này.' : `Không có phiếu nào ở mục "${viewLabels[view]}".`,
                    }}
                    pagination={{
                      defaultPageSize: 50,
                      showSizeChanger: true,
                      pageSizeOptions: [50, 100, 200, 500],
                      showTotal: (total) => `${total} phiếu`,
                    }}
                    rowSelection={
                      ready
                        ? {
                            selectedRowKeys: chosen.map(rowKeyOf),
                            onChange: (keys) => setSelected(keys.map(String)),
                            getCheckboxProps: (item) => ({ disabled: !canSend(item) && !canSkip(item), 'aria-label': `Chọn phiếu ${item.formNo}` }),
                            selections: [Table.SELECTION_ALL, Table.SELECTION_NONE],
                          }
                        : undefined
                    }
                  />
                </>
              ),
            },
            {
              key: REMOVALS_TAB,
              label: removals.data?.length ? `Cần gỡ trên HIS (${removals.data.length})` : 'Cần gỡ trên HIS',
              children: <EmrRemovalsTab />,
            },
            {
              key: RECONCILE_TAB,
              label: 'Đối chiếu theo ngày',
              children: (
                <>
                  {filters}
                  <EmrReconcileTab range={range} onOpen={openDay} />
                </>
              ),
            },
          ]}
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
      {skipping && data && (
        <SkipFormsModal
          items={skipping}
          maxBatch={data.maxBatch}
          onClose={() => {
            setSkipping(null)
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
