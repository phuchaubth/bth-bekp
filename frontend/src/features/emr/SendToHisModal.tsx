import { CloudUploadOutlined } from '@ant-design/icons'
import { useQueryClient } from '@tanstack/react-query'
import { Alert, Button, Flex, Modal, Progress, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { emrApi, emrKeys, type EmrFormItem, type EmrSendItem, type EmrSendOutcome } from '../../api/emr'
import { ApiError } from '../../api/http'
import { errorMessageWithDetails } from '../../utils/formErrors'

const outcomeTags: Record<EmrSendOutcome, { label: string; color: string }> = {
  Sent: { label: 'Đã lên HIS', color: 'success' },
  AlreadySent: { label: 'Đã lên từ trước', color: 'success' },
  InProgress: { label: 'Người khác đang gửi', color: 'processing' },
  NeedsConfirmation: { label: 'Chờ bạn xác nhận', color: 'warning' },
  NotReady: { label: 'Chưa đủ điều kiện', color: 'warning' },
  NotFound: { label: 'Không tìm thấy', color: 'default' },
  Failed: { label: 'Lỗi', color: 'error' },
  Skipped: { label: 'Không gửi', color: 'default' },
}

/** Kết quả gửi lại được ngay: chưa gửi tới, đang có người gửi hoặc lỗi. Phiếu chờ xác nhận có nút riêng. */
const canRetry = (outcome: EmrSendOutcome | undefined) => outcome === undefined || outcome === 'Failed' || outcome === 'InProgress'

function sendError(error: unknown): string {
  return error instanceof ApiError && error.status === 429
    ? 'Đã gửi nhiều lần trong thời gian ngắn. Chờ khoảng một phút rồi gửi tiếp.'
    : errorMessageWithDetails(error)
}

/**
 * Gửi các phiếu đã chọn theo lô `maxBatch` phiếu, lô sau gửi khi lô trước xong, báo kết quả từng phiếu. HIS lỗi thì dừng, giữ hộp để
 * gửi tiếp các phiếu còn lại. HIS đã có file cùng loại ở đúng vị trí đó thì hỏi lại rồi mới gửi.
 */
export function SendToHisModal({ items, maxBatch, onClose }: { items: EmrFormItem[]; maxBatch: number; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [results, setResults] = useState<ReadonlyMap<string, EmrSendItem>>(new Map())
  const [progress, setProgress] = useState<{ done: number; total: number } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const sending = progress !== null
  const started = results.size > 0 || error !== null
  const outcomeOf = (item: EmrFormItem) => results.get(item.formId)?.outcome
  const remaining = items.filter((item) => canRetry(outcomeOf(item)))
  const asking = items.filter((item) => outcomeOf(item) === 'NeedsConfirmation')
  const sent = items.filter((item) => outcomeOf(item) === 'Sent' || outcomeOf(item) === 'AlreadySent').length
  // Trạng thái lúc chọn phiếu (quyết định 206).
  const skipped = items.filter((item) => item.state === 'Skipped').length
  const sendsItself = items.some((item) => item.state === 'Waiting' || item.state === 'AwaitingLink')

  const send = async (targets: EmrFormItem[], allowExisting: boolean) => {
    const next = new Map(results)
    setError(null)
    setProgress({ done: 0, total: targets.length })
    try {
      for (let start = 0; start < targets.length; start += maxBatch) {
        const batch = targets.slice(start, start + maxBatch)
        const result = await emrApi.send(
          batch.map(({ kind, formId }) => ({ kind, formId })),
          allowExisting,
        )
        result.items.forEach((item) => next.set(item.formId, item))
        setResults(new Map(next))
        setProgress({ done: start + batch.length, total: targets.length })
        if (result.stoppedReason) {
          setError(`Đã dừng: ${result.stoppedReason} Các phiếu còn lại chưa gửi.`)
          break
        }
      }
    } catch (e) {
      setError(sendError(e))
    } finally {
      setProgress(null)
      void queryClient.invalidateQueries({ queryKey: emrKeys.forms })
    }
  }

  const columns: TableColumnsType<EmrFormItem> = [
    { title: 'Số phiếu', dataIndex: 'formNo', width: 160, render: (formNo: string) => <span style={{ whiteSpace: 'nowrap' }}>{formNo}</span> },
    { title: 'Người bệnh', dataIndex: 'patientName', width: 170 },
    {
      title: 'Kết quả',
      key: 'result',
      render: (_, item) => {
        const result = results.get(item.formId)
        if (!result) {
          return <Tag>Chưa gửi</Tag>
        }
        return (
          <Flex vertical align="start">
            <Tag color={outcomeTags[result.outcome].color}>{outcomeTags[result.outcome].label}</Tag>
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
      title={`Gửi ${items.length} phiếu lên HIS`}
      onCancel={onClose}
      closable={!sending}
      keyboard={!sending}
      mask={{ closable: false }}
      destroyOnHidden
      footer={[
        <Button key="close" onClick={onClose} disabled={sending}>
          {started ? 'Đóng' : 'Hủy'}
        </Button>,
        asking.length > 0 && (
          <Button key="confirm" danger disabled={sending} onClick={() => void send(asking, true)}>
            Vẫn gửi {asking.length} phiếu chờ xác nhận
          </Button>
        ),
        remaining.length > 0 && (
          <Button key="send" type="primary" icon={<CloudUploadOutlined />} loading={sending} onClick={() => void send(remaining, false)}>
            {started ? `Gửi tiếp ${remaining.length} phiếu` : 'Gửi'}
          </Button>
        ),
      ]}
    >
      <Typography.Paragraph type="secondary">
        File trên HIS ghi bạn là người tạo{sendsItself && ', kể cả phiếu đang chờ tự gửi'}. Phần mềm này không gỡ được file đã lên HIS: gửi nhầm
        thì báo người quản lý HIS gỡ.
      </Typography.Paragraph>
      {skipped > 0 && !started && (
        <Alert
          type="warning"
          showIcon
          title={`${skipped} phiếu đã được đánh dấu không gửi. Bấm Gửi thì các phiếu này cũng lên HIS.`}
          style={{ marginBottom: 16 }}
        />
      )}
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      {asking.length > 0 && !sending && (
        <Alert
          type="warning"
          showIcon
          title={`${asking.length} phiếu chưa gửi: lượt tiếp nhận đã có file cùng loại ở đúng vị trí đó trên HIS.`}
          description="Mở HIS xem file đó trước. Nếu vẫn cần thêm bản này thì bấm “Vẫn gửi”."
          style={{ marginBottom: 16 }}
        />
      )}
      {progress && (
        <Progress
          percent={Math.round((progress.done / progress.total) * 100)}
          format={() => `${progress.done}/${progress.total}`}
          aria-label="Tiến độ gửi"
          style={{ marginBottom: 16 }}
        />
      )}
      {results.size > 0 && !sending && (
        <Alert
          type={sent === items.length ? 'success' : 'info'}
          showIcon
          title={`Đã lên HIS ${sent}/${items.length} phiếu.`}
          style={{ marginBottom: 16 }}
        />
      )}
      <Table<EmrFormItem>
        rowKey="formId"
        size="small"
        columns={columns}
        dataSource={items}
        pagination={false}
        scroll={{ x: 560, y: 320 }}
      />
    </Modal>
  )
}
