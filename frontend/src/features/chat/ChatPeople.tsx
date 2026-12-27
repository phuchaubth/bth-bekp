import { SearchOutlined } from '@ant-design/icons'
import { Alert, Button, Empty, Flex, Input, Spin, Tag, Typography } from 'antd'
import { useState, type ReactNode } from 'react'
import { useChatPeople, type ChatPerson } from '../../api/chat'
import { PersonAvatar } from '../../components/PersonAvatar'
import { errorMessage } from '../../utils/formErrors'
import { useDebouncedValue } from '../overtime/overtimeHelpers'
import { chatTime, describePerson, teamsLink } from './chatHelpers'

export function TeamsButton({ person }: { person: ChatPerson }) {
  if (!person.teamsEmail) return null
  return (
    <Button size="small" href={teamsLink(person.teamsEmail)} target="_blank" rel="noreferrer" aria-label={`Mở Teams với ${person.fullName}`}>
      Mở Teams
    </Button>
  )
}

/** Người này đang bật Không làm phiền: thấy trước khi nhắn. */
export function BusyTag({ until }: { until: string | null }) {
  return until ? <Tag color="orange" style={{ margin: 0 }}>Không làm phiền đến {chatTime(until)}</Tag> : null
}

export function PersonLine({ person, extra }: { person: ChatPerson; extra?: ReactNode }) {
  return (
    <>
      <PersonAvatar userId={person.id} name={person.fullName} />
      <span style={{ flex: 1, minWidth: 0 }}>
        <span className="chat-clip" style={{ display: 'block', fontWeight: 600 }}>
          {person.fullName}
          {!person.canChat && ' (đã ngưng sử dụng)'}
        </span>
        <Typography.Text type="secondary" className="chat-clip" style={{ display: 'block', fontSize: 12 }}>
          {describePerson(person)}
        </Typography.Text>
        <BusyTag until={person.busyUntilUtc} />
      </span>
      {extra}
    </>
  )
}

/** Tìm nhân viên theo tên hoặc khoa/phòng. `mark` là dấu ở cuối dòng (đã chọn, đã ở trong nhóm). */
export function PeopleSearch({
  onPick,
  mark,
  disabled,
}: {
  onPick: (person: ChatPerson) => void
  mark?: (person: ChatPerson) => ReactNode
  disabled?: (person: ChatPerson) => boolean
}) {
  const [text, setText] = useState('')
  const people = useChatPeople(useDebouncedValue(text.trim(), 300))
  return (
    <Flex vertical style={{ flex: 1, minHeight: 0 }}>
      <div style={{ padding: '12px 16px' }}>
        <Input
          prefix={<SearchOutlined />}
          allowClear
          value={text}
          maxLength={100}
          onChange={(e) => setText(e.target.value)}
          placeholder="Tìm theo tên hoặc khoa/phòng"
          aria-label="Tìm nhân viên theo tên hoặc khoa/phòng"
        />
      </div>
      <div style={{ flex: 1, minHeight: 0, overflowY: 'auto' }}>
        {people.isError && <Alert type="error" showIcon title={errorMessage(people.error)} />}
        {people.isPending && <Spin style={{ display: 'block', margin: 24 }} />}
        {people.data?.length === 0 && <Empty description="Không tìm thấy nhân viên" />}
        {people.data?.map((person) => (
          <button key={person.id} type="button" className="chat-row" disabled={disabled?.(person)} onClick={() => onPick(person)}>
            <PersonLine person={person} extra={mark?.(person)} />
          </button>
        ))}
        {(people.data?.length ?? 0) >= 30 && (
          <Typography.Paragraph type="secondary" style={{ padding: '8px 16px' }}>
            Chỉ hiện 30 người đầu. Gõ thêm tên để tìm đúng người.
          </Typography.Paragraph>
        )}
      </div>
    </Flex>
  )
}
