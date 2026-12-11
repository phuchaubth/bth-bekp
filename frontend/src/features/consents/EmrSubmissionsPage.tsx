import { CloudUploadOutlined, ReloadOutlined } from '@ant-design/icons'
import { useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  Button,
  Card,
  DatePicker,
  Flex,
  Form,
  Input,
  Modal,
  Progress,
  Segmented,
  Table,
  Tag,
  Typography,
  type TableColumnsType,
} from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link } from 'react-router'
import {
  emrApi,
  emrKeys,
  useEmrQueue,
  type EmrQueueItem,
  type EmrQueueRange,
  type EmrSendItem,
  type EmrSendOutcome,
} from '../../api/emr'
import { ApiError } from '../../api/http'
import { PageHeader } from '../../components/PageHeader'
import { applyServerFieldErrors, errorMessageWithDetails } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'

/** Đường dẫn trang gửi PDF phiếu đã ký lên EMR của HIS (quyết định 111). */
export const EMR_SUBMISSIONS_PATH = '/phieu-dong-thuan/gui-emr'

/** Phiếu chọn gửi được: đủ điều kiện, chưa gửi xong, không có người khác đang gửi. */
const canSendToEmr = (item: EmrQueueItem) => item.readiness === 'Ready' && item.status !== 'Sent' && !item.inProgress

type View = 'pending' | 'all'

const rangePresets = (): { label: string; value: [Dayjs, Dayjs] }[] => {
  const today = dayjs().startOf('day')
  return [
    { label: 'Hôm qua', value: [today.subtract(1, 'day'), today] },
    { label: '7 ngày gần đây', value: [today.subtract(6, 'day'), dayjs()] },
  ]
}

/** Trạng thái gửi EMR của một phiếu: đã gửi, đang gửi, chưa đủ điều kiện, gửi lỗi, gửi dở hoặc chưa gửi. */
function EmrStatus({ item }: { item: EmrQueueItem }) {
  const note = (text: string | null, danger = false) =>
    text ? (
      <Typography.Text type={danger ? 'danger' : 'secondary'} style={{ fontSize: 12 }}>
        {text}
      </Typography.Text>
    ) : null
  if (item.status === 'Sent') {
    return (
      <Flex vertical align="start">
        <Tag color="success">Đã gửi</Tag>
        {note(`${formatDateTime(item.sentAtUtc)}${item.sentByName ? ` · ${item.sentByName}` : ''}`)}
      </Flex>
    )
  }
  if (item.inProgress) {
    return <Tag color="processing">Đang gửi</Tag>
  }
  if (item.readiness !== 'Ready') {
    return (
      <Flex vertical align="start">
        <Tag color="warning">Chưa gửi được</Tag>
        {note(item.notReadyReason)}
      </Flex>
    )
  }
  if (item.status === 'Failed') {
    return (
      <Flex vertical align="start">
        <Tag color="error">Gửi lỗi</Tag>
        {note(item.error, true)}
      </Flex>
    )
  }
  if (item.status === 'Sending') {
    return (
      <Flex vertical align="start">
        <Tag color="warning">Gửi dở</Tag>
        {note('Lần gửi trước bị gián đoạn, gửi lại được.')}
      </Flex>
    )
  }
  return <Tag>Chưa gửi</Tag>
}

/**
 * Quyết định 111: gửi PDF phiếu đã ký lên hồ sơ bệnh án điện tử (EMR) của HIS. Nhân viên chọn khung giờ hoàn tất phiếu (mặc định từ
 * đầu ngày hôm nay), chọn phiếu rồi nhập tài khoản HIS một lần cho cả lượt gửi; giao diện chia lô gửi lần lượt và báo kết quả từng phiếu.
 */
export function EmrSubmissionsPage() {
  const [range, setRange] = useState<EmrQueueRange | null>(null)
  const [view, setView] = useState<View>('pending')
  const [selected, setSelected] = useState<string[]>([])
  const [sending, setSending] = useState<EmrQueueItem[] | null>(null)
  const queue = useEmrQueue(range)
  const data = queue.data
  const enabled = data?.enabled ?? false
  const items = data?.items ?? []
  const pending = items.filter((item) => item.status !== 'Sent')
  const shown = view === 'pending' ? pending : items
  const selectedIds = new Set(selected)
  const chosen = shown.filter((item) => selectedIds.has(item.formId) && canSendToEmr(item))

  const changeRange = (dates: (Dayjs | null)[] | null) => {
    const [from, to] = dates ?? []
    setSelected([])
    setRange(from && to ? { from: from.toISOString(), to: to.toISOString() } : null)
  }

  // Trạng thái EMR đứng ngay sau người bệnh: màn hình hẹp vẫn thấy mà không phải kéo ngang.
  const columns: TableColumnsType<EmrQueueItem> = [
    {
      title: 'Số phiếu',
      key: 'formNo',
      width: 160,
      render: (_, item) => (
        <Link to={`/phieu-dong-thuan/${item.formId}`} style={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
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
    { title: 'Trạng thái EMR', key: 'status', width: 240, render: (_, item) => <EmrStatus item={item} /> },
    { title: 'Hoàn tất', dataIndex: 'completedAtUtc', width: 130, render: (value: string) => formatDateTime(value) },
    { title: 'Lượt tiếp nhận', dataIndex: 'encounterNo', width: 150, render: (value: string | null) => value ?? '—' },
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
      title: 'Nơi lưu EMR',
      key: 'target',
      width: 220,
      render: (_, item) =>
        item.documentTypeName ? (
          <Flex vertical>
            <Typography.Text>{item.documentTypeName}</Typography.Text>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {item.folderName}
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
        title="Gửi PDF phiếu lên EMR"
        extra={
          <Button
            type="primary"
            icon={<CloudUploadOutlined />}
            disabled={!enabled || chosen.length === 0}
            onClick={() => setSending(chosen)}
          >
            {chosen.length > 0 ? `Gửi lên EMR (${chosen.length} phiếu)` : 'Gửi lên EMR'}
          </Button>
        }
      />
      <Card>
        <Typography.Paragraph type="secondary">
          Phiếu đã hoàn tất trong khung giờ, thuộc khoa/phòng của bạn. Chọn phiếu rồi bấm “Gửi lên EMR”: phần mềm xác thực tài khoản HIS
          của bạn, tải PDF đã ký lên HIS và ghi vào hồ sơ EMR (hồ sơ ngoại trú) đúng loại tài liệu, nút cây đã chọn cho mẫu phiếu. Mỗi
          phiếu chỉ gửi một lần.
        </Typography.Paragraph>
        {data && !enabled && (
          <Alert
            type="warning"
            showIcon
            title="Máy chủ chưa cấu hình gửi PDF lên EMR của HIS. Liên hệ phòng CNTT."
            style={{ marginBottom: 16 }}
          />
        )}
        <Flex gap={12} wrap align="center" style={{ marginBottom: 16 }}>
          <DatePicker.RangePicker
            showTime={{ format: 'HH:mm' }}
            format="DD/MM/YYYY HH:mm"
            placeholder={['Hoàn tất từ', 'Đến']}
            value={range ? [dayjs(range.from), dayjs(range.to)] : data ? [dayjs(data.from), dayjs(data.to)] : null}
            presets={rangePresets()}
            onChange={changeRange}
          />
          <Button icon={<ReloadOutlined />} loading={queue.isFetching} onClick={() => void queue.refetch()}>
            Tải lại
          </Button>
          <Segmented<View>
            value={view}
            onChange={setView}
            options={[
              { value: 'pending', label: `Chưa gửi (${pending.length})` },
              { value: 'all', label: `Tất cả (${items.length})` },
            ]}
          />
        </Flex>
        {queue.isError && <Alert type="error" showIcon title={errorMessageWithDetails(queue.error)} style={{ marginBottom: 16 }} />}
        {data?.truncated && (
          <Alert
            type="info"
            showIcon
            title={`Chỉ hiện ${data.maxItems} phiếu đầu tiên của khung giờ này. Thu hẹp khung giờ để xem hết.`}
            style={{ marginBottom: 16 }}
          />
        )}
        <Table<EmrQueueItem>
          rowKey="formId"
          size="small"
          columns={columns}
          dataSource={shown}
          loading={queue.isPending}
          scroll={{ x: 1360 }}
          locale={{ emptyText: view === 'pending' ? 'Không có phiếu chưa gửi trong khung giờ này.' : 'Không có phiếu hoàn tất trong khung giờ này.' }}
          pagination={{ defaultPageSize: 50, showSizeChanger: true, pageSizeOptions: [50, 100, 200, 500], showTotal: (total) => `${total} phiếu` }}
          rowSelection={
            enabled
              ? {
                  selectedRowKeys: selected,
                  onChange: (keys) => setSelected(keys.map(String)),
                  getCheckboxProps: (item) => ({ disabled: !canSendToEmr(item), 'aria-label': `Chọn phiếu ${item.formNo}` }),
                  selections: [Table.SELECTION_ALL, Table.SELECTION_NONE],
                }
              : undefined
          }
        />
      </Card>
      {sending && data && (
        <SendToEmrModal
          items={sending}
          digitalSigning={data.digitalSigning}
          maxBatch={data.maxBatch}
          onClose={() => {
            setSending(null)
            setSelected([])
          }}
        />
      )}
    </>
  )
}

interface SendValues {
  hisUsername: string
  hisPassword: string
  serial?: string
  pin?: string
}

const outcomeTags: Record<EmrSendOutcome, { label: string; color: string }> = {
  Sent: { label: 'Đã gửi', color: 'success' },
  AlreadySent: { label: 'Đã gửi trước đó', color: 'success' },
  InProgress: { label: 'Người khác đang gửi', color: 'processing' },
  NotReady: { label: 'Chưa gửi được', color: 'warning' },
  NotFound: { label: 'Không tìm thấy', color: 'default' },
  Failed: { label: 'Lỗi', color: 'error' },
}

/** Kết quả không cần gửi lại: đã lên EMR hoặc gửi lại cũng không được (phiếu chưa đủ điều kiện, không còn trong phạm vi). */
const finalOutcomes: readonly EmrSendOutcome[] = ['Sent', 'AlreadySent', 'NotReady', 'NotFound']

function sendErrorMessage(error: unknown): string {
  return error instanceof ApiError && error.status === 429
    ? 'Đã gửi nhiều lô trong thời gian ngắn. Chờ khoảng một phút rồi bấm gửi tiếp.'
    : errorMessageWithDetails(error)
}

/**
 * Hộp gửi lên EMR: tài khoản HIS của người gửi (và số serial, mã PIN chứng thư số khi máy chủ bật ký số) dùng cho cả lượt gửi. Phiếu
 * được gửi theo lô `maxBatch` phiếu, lô sau gửi khi lô trước xong. Lô dừng (sai mã PIN, HIS lỗi…) thì báo lý do, giữ hộp để sửa rồi gửi
 * tiếp các phiếu chưa gửi được. Mật khẩu HIS, mã PIN chỉ nằm trong hộp này, đóng hộp là mất, không lưu ở đâu.
 */
function SendToEmrModal({
  items,
  digitalSigning,
  maxBatch,
  onClose,
}: {
  items: EmrQueueItem[]
  digitalSigning: boolean
  maxBatch: number
  onClose: () => void
}) {
  const [form] = Form.useForm<SendValues>()
  const queryClient = useQueryClient()
  const [results, setResults] = useState<ReadonlyMap<string, EmrSendItem>>(new Map())
  const [progress, setProgress] = useState<{ done: number; total: number } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [employee, setEmployee] = useState<string | null>(null)
  const sending = progress !== null
  const remaining = items.filter((item) => {
    const result = results.get(item.formId)
    return !result || !finalOutcomes.includes(result.outcome)
  })
  const sent = items.filter((item) => {
    const outcome = results.get(item.formId)?.outcome
    return outcome === 'Sent' || outcome === 'AlreadySent'
  }).length
  const fields: readonly (keyof SendValues)[] = digitalSigning ? ['hisUsername', 'hisPassword', 'serial', 'pin'] : ['hisUsername', 'hisPassword']

  const send = async (values: SendValues) => {
    const ids = remaining.map((item) => item.formId)
    const next = new Map(results)
    setError(null)
    setProgress({ done: 0, total: ids.length })
    try {
      for (let start = 0; start < ids.length; start += maxBatch) {
        const result = await emrApi.send({
          formIds: ids.slice(start, start + maxBatch),
          hisUsername: values.hisUsername.trim(),
          hisPassword: values.hisPassword,
          ...(digitalSigning ? { serial: (values.serial ?? '').trim(), pin: values.pin ?? '' } : {}),
        })
        result.items.forEach((item) => next.set(item.formId, item))
        setResults(new Map(next))
        setEmployee(result.hisEmployeeName)
        setProgress({ done: Math.min(start + maxBatch, ids.length), total: ids.length })
        if (result.stoppedReason) {
          setError(`Dừng gửi: ${result.stoppedReason} Các phiếu còn lại chưa gửi.`)
          const field = fields.find((name) => name === result.stoppedField)
          if (field) {
            form.setFields([{ name: field, errors: [result.stoppedReason] }])
          }
          break
        }
      }
    } catch (e) {
      if (!applyServerFieldErrors(form, e)) {
        setError(sendErrorMessage(e))
      }
    } finally {
      setProgress(null)
      void queryClient.invalidateQueries({ queryKey: emrKeys.submissions() })
    }
  }

  const resultColumns: TableColumnsType<EmrQueueItem> = [
    { title: 'Số phiếu', dataIndex: 'formNo', width: 170, render: (formNo: string) => <span style={{ whiteSpace: 'nowrap' }}>{formNo}</span> },
    { title: 'Người bệnh', dataIndex: 'patientName', width: 170 },
    {
      title: 'Kết quả',
      key: 'result',
      render: (_, item) => {
        const result = results.get(item.formId)
        if (!result) {
          return <Tag>Chưa gửi</Tag>
        }
        const tag = outcomeTags[result.outcome]
        return (
          <Flex vertical align="start">
            <Tag color={tag.color}>{tag.label}</Tag>
            <Typography.Text type={result.outcome === 'Failed' ? 'danger' : 'secondary'} style={{ fontSize: 12 }}>
              {result.message}
            </Typography.Text>
          </Flex>
        )
      },
    },
  ]

  return (
    <Modal
      open
      width={720}
      title={`Gửi ${items.length} phiếu lên EMR`}
      onCancel={onClose}
      closable={!sending}
      keyboard={!sending}
      mask={{ closable: false }}
      destroyOnHidden
      footer={[
        <Button key="close" onClick={onClose} disabled={sending}>
          {results.size > 0 ? 'Đóng' : 'Hủy'}
        </Button>,
        remaining.length > 0 && (
          <Button key="send" type="primary" icon={<CloudUploadOutlined />} loading={sending} onClick={() => form.submit()}>
            {results.size > 0 ? `Gửi tiếp ${remaining.length} phiếu chưa gửi được` : 'Gửi'}
          </Button>
        ),
      ]}
    >
      <Typography.Paragraph type="secondary">
        Phần mềm dùng tài khoản HIS của bạn để xác thực với HIS; bản đính kèm trên EMR ghi bạn là người tạo.
        {digitalSigning && ' PDF được ký số bằng chứng thư số của bạn trước khi gửi.'} Mật khẩu
        {digitalSigning && ', mã PIN'} chỉ dùng cho lượt gửi này, phần mềm không lưu.
      </Typography.Paragraph>
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      {progress && (
        <Progress
          percent={progress.total ? Math.round((progress.done / progress.total) * 100) : 0}
          format={() => `${progress.done}/${progress.total}`}
          aria-label="Tiến độ gửi"
          style={{ marginBottom: 16 }}
        />
      )}
      {results.size > 0 && (
        <Alert
          type={sent === items.length ? 'success' : 'warning'}
          showIcon
          title={`Đã gửi ${sent}/${items.length} phiếu lên EMR${employee ? ` (tài khoản HIS: ${employee})` : ''}.`}
          style={{ marginBottom: 16 }}
        />
      )}
      {remaining.length > 0 && (
        <Form<SendValues> form={form} layout="vertical" requiredMark={false} disabled={sending} onFinish={(values) => void send(values)}>
          <Flex gap={12} wrap>
            <Form.Item
              name="hisUsername"
              label="Tài khoản HIS"
              style={{ flex: '1 1 220px' }}
              rules={[{ required: true, whitespace: true, message: 'Nhập tài khoản HIS.' }]}
            >
              <Input maxLength={100} autoComplete="off" spellCheck={false} />
            </Form.Item>
            <Form.Item
              name="hisPassword"
              label="Mật khẩu HIS"
              style={{ flex: '1 1 220px' }}
              rules={[{ required: true, message: 'Nhập mật khẩu HIS.' }]}
            >
              <Input.Password maxLength={200} autoComplete="off" />
            </Form.Item>
          </Flex>
          {digitalSigning && (
            <Flex gap={12} wrap>
              <Form.Item
                name="serial"
                label="Số serial chứng thư số"
                style={{ flex: '1 1 220px' }}
                rules={[
                  { required: true, whitespace: true, message: 'Nhập số serial chứng thư số.' },
                  { pattern: /^\s*[A-Za-z0-9]+\s*$/, message: 'Serial chỉ gồm chữ và số, không dấu cách.' },
                ]}
              >
                <Input maxLength={64} autoComplete="off" spellCheck={false} />
              </Form.Item>
              <Form.Item
                name="pin"
                label="Mã PIN chứng thư số"
                style={{ flex: '1 1 220px' }}
                rules={[{ required: true, message: 'Nhập mã PIN chứng thư số.' }]}
              >
                <Input.Password maxLength={32} autoComplete="off" />
              </Form.Item>
            </Flex>
          )}
        </Form>
      )}
      {results.size > 0 && (
        <Table<EmrQueueItem>
          rowKey="formId"
          size="small"
          columns={resultColumns}
          dataSource={items}
          pagination={false}
          scroll={{ y: 280 }}
        />
      )}
    </Modal>
  )
}
