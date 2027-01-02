import { useMutation } from '@tanstack/react-query'
import { Alert, Empty, Flex, Input, Typography } from 'antd'
import { useState } from 'react'
import { CHAT_SEARCH_MAX, CHAT_SEARCH_MIN, chatApi, type ChatFound } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { chatDay, chatTime, type ChatJump } from './chatHelpers'

/** Chữ trước chỗ tìm thấy; dài hơn thì cắt bớt để chỗ đó nằm trong mấy dòng đầu. */
const LEAD = 40

function FoundText({ item, length }: { item: ChatFound; length: number }) {
  const from = item.openTake !== null && item.matchAt > LEAD ? item.matchAt - LEAD : 0
  const end = item.matchAt + length
  return (
    <span className={item.openTake !== null ? 'chat-found-clip' : 'chat-found-full'}>
      {from > 0 && '…'}
      {item.text.slice(from, item.matchAt)}
      <mark>{item.text.slice(item.matchAt, end)}</mark>
      {item.text.slice(end)}
    </span>
  )
}

/** Tìm chữ trong một cuộc trò chuyện (quyết định 154), không phân biệt dấu. Bấm một tin thì mở cuộc trò chuyện tại tin đó. */
export function ChatSearch({ conversationId, onPick }: { conversationId: string; onPick: (to: ChatJump) => void }) {
  const [text, setText] = useState('')
  const search = useMutation({ mutationFn: (wanted: string) => chatApi.search(conversationId, wanted) })
  const wanted = text.trim()
  const length = (search.variables ?? '').normalize('NFC').length

  return (
    <>
      <div style={{ padding: '12px 16px', borderBottom: '1px solid #e1e6ec' }}>
        <Input.Search
          autoFocus
          allowClear
          enterButton="Tìm"
          value={text}
          maxLength={CHAT_SEARCH_MAX}
          loading={search.isPending}
          placeholder="Chữ cần tìm, không cần dấu"
          aria-label="Chữ cần tìm trong cuộc trò chuyện"
          onChange={(e) => setText(e.target.value)}
          onSearch={(_, __, info) => {
            if (info?.source !== 'clear' && wanted.length >= CHAT_SEARCH_MIN) search.mutate(wanted)
          }}
        />
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          Nhập ít nhất {CHAT_SEARCH_MIN} ký tự. Chỉ tìm được chữ, không tìm trong hình.
        </Typography.Text>
      </div>
      <div style={{ flex: 1, minHeight: 0, overflowY: 'auto' }} role="region" aria-label="Kết quả tìm">
        {search.isError && <Alert type="error" showIcon title={errorMessage(search.error)} />}
        {search.data?.items.length === 0 && <Empty description={`Không có tin nào có "${search.variables}"`} style={{ marginTop: 32 }} />}
        {search.data?.items.map((item) => (
          <button
            key={item.id}
            type="button"
            className="chat-row"
            disabled={item.openTake === null}
            onClick={() => item.openTake !== null && onPick({ sequence: item.sequence, take: item.openTake })}
          >
            <span style={{ flex: 1, minWidth: 0 }}>
              <Flex justify="space-between" gap={8} style={{ fontSize: 12 }}>
                <strong>{item.senderName}</strong>
                <Typography.Text type="secondary" style={{ fontSize: 11, flex: 'none' }}>
                  {chatDay(item.sentAtUtc)} {chatTime(item.sentAtUtc)}
                </Typography.Text>
              </Flex>
              <FoundText item={item} length={length} />
            </span>
          </button>
        ))}
        {search.data?.hasMore && <Alert type="info" showIcon title="Còn nhiều tin khác. Gõ thêm chữ để tìm hẹp hơn." />}
        {search.data && !search.data.complete && <Alert type="info" showIcon title="Cuộc trò chuyện quá dài: chưa tìm tới các tin cũ nhất." />}
      </div>
    </>
  )
}
