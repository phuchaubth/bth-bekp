import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Input, Spin, Typography } from 'antd'
import { useState } from 'react'
import { chatApi, chatKeys, useChatPreference, type ChatPreference } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'

const HOURS = [1, 4, 8, 24]
const MAX_REPLIES = 5
const REPLY_MAX = 100

function Editor({ data }: { data: ChatPreference }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [replies, setReplies] = useState(() => Array.from({ length: MAX_REPLIES }, (_, i) => data.quickReplies[i] ?? ''))
  const save = useMutation({
    mutationFn: (work: { run: () => Promise<ChatPreference>; done: string }) => work.run(),
    onSuccess: (result, work) => {
      queryClient.setQueryData(chatKeys.preference, result)
      setReplies(Array.from({ length: MAX_REPLIES }, (_, i) => result.quickReplies[i] ?? ''))
      message.success(work.done)
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const filled = replies.map((r) => r.trim()).filter(Boolean)

  return (
    <Flex vertical gap={12} style={{ padding: 16, overflowY: 'auto' }}>
      <Typography.Text strong>Không làm phiền</Typography.Text>
      <Typography.Text type="secondary">
        Điện thoại không báo tin thường, đồng nghiệp thấy bạn đang bận trước khi nhắn. <strong>Tin ưu tiên vẫn báo.</strong>
      </Typography.Text>
      {data.busyUntilUtc ? (
        <Flex align="center" gap={8} wrap>
          <span>Đang bật đến {formatDateTime(data.busyUntilUtc)}</span>
          <Button loading={save.isPending} onClick={() => save.mutate({ run: () => chatApi.setBusy(null), done: 'Đã tắt Không làm phiền.' })}>
            Tắt
          </Button>
        </Flex>
      ) : (
        <Flex gap={8} wrap>
          {HOURS.map((h) => (
            <Button key={h} disabled={save.isPending} onClick={() => save.mutate({ run: () => chatApi.setBusy(h), done: `Đã bật Không làm phiền trong ${h} giờ.` })}>
              {h} giờ
            </Button>
          ))}
        </Flex>
      )}
      <Typography.Text strong style={{ marginTop: 12 }}>
        Câu trả lời nhanh
      </Typography.Text>
      <Typography.Text type="secondary">Tối đa {MAX_REPLIES} câu, chỉ bạn thấy. Bấm vào câu trong khung nhắn tin là gửi ngay.</Typography.Text>
      {replies.map((reply, i) => (
        <Input
          key={i}
          value={reply}
          maxLength={REPLY_MAX}
          aria-label={`Câu trả lời nhanh ${i + 1}`}
          onChange={(e) => setReplies(replies.map((r, k) => (k === i ? e.target.value : r)))}
        />
      ))}
      <Flex gap={8}>
        <Button
          type="primary"
          loading={save.isPending}
          disabled={filled.length === 0}
          onClick={() => save.mutate({ run: () => chatApi.setQuickReplies(filled), done: 'Đã lưu câu trả lời nhanh.' })}
        >
          Lưu
        </Button>
        <Button disabled={save.isPending} onClick={() => save.mutate({ run: () => chatApi.setQuickReplies(null), done: 'Đã dùng lại các câu có sẵn.' })}>
          Dùng câu có sẵn
        </Button>
      </Flex>
    </Flex>
  )
}

/** Lựa chọn riêng của tôi trong Chat: Không làm phiền, câu trả lời nhanh. */
export function ChatPreferences() {
  const preference = useChatPreference()
  if (preference.isError) return <Alert type="error" showIcon title={errorMessage(preference.error)} />
  return preference.data ? <Editor data={preference.data} /> : <Spin style={{ margin: 24 }} />
}
