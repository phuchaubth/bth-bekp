import { SearchOutlined } from '@ant-design/icons'
import { Alert, Empty, Input, Spin, Tag, Typography } from 'antd'
import { useState } from 'react'
import { useChatOnDuty, type ChatPerson } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { PersonLine } from './ChatPeople'
import { chatTime } from './chatHelpers'

const plain = (text: string) => text.normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/gi, 'd').toLowerCase()

/** Ai đang trực lúc này theo lịch trực đã duyệt (quyết định 152): chọn khoa rồi bấm vào người, không cần nhớ tên. */
export function OnDutyList({ userId, busy, onPick }: { userId: string | undefined; busy: boolean; onPick: (person: ChatPerson) => void }) {
  const duty = useChatOnDuty()
  const [text, setText] = useState('')
  const groups = duty.data?.filter((g) => plain(g.title).includes(plain(text.trim())))
  return (
    <>
      <div style={{ padding: '12px 16px' }}>
        <Input prefix={<SearchOutlined />} allowClear value={text} maxLength={100} onChange={(e) => setText(e.target.value)} placeholder="Tìm khoa/phòng" aria-label="Tìm khoa/phòng đang trực" />
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          Lấy từ lịch trực đã duyệt. Khoa chưa có lịch trực được duyệt thì không có ở đây.
        </Typography.Text>
      </div>
      <div style={{ flex: 1, minHeight: 0, overflowY: 'auto' }}>
        {duty.isPending && <Spin style={{ display: 'block', margin: 24 }} />}
        {duty.isError && <Alert type="error" showIcon title={errorMessage(duty.error)} />}
        {groups?.length === 0 && <Empty description={text ? 'Không có lịch trực của khoa/phòng này' : 'Lúc này chưa có ai trên lịch trực đã duyệt'} />}
        {groups?.map((g) => (
          <section key={g.title} aria-label={g.title}>
            <Typography.Title level={5} style={{ margin: 0, padding: '10px 16px 4px' }}>
              {g.title} {g.isHospital && <Tag color="cyan">Toàn viện</Tag>}
            </Typography.Title>
            {g.people.map(({ person, untilUtc }) => (
              <button key={person.id} type="button" className="chat-row" disabled={busy || person.id === userId} onClick={() => onPick(person)}>
                <PersonLine person={person} extra={person.id === userId ? <Tag>Bạn</Tag> : <Typography.Text type="secondary">đến {chatTime(untilUtc)}</Typography.Text>} />
              </button>
            ))}
          </section>
        ))}
      </div>
    </>
  )
}
