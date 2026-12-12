import { Form, Select, Space, Tag, Typography } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { useDepartments } from '../../api/admin'
import {
  MEETING_MINUTES_STATUS_COLORS,
  MEETING_MINUTES_STATUS_LABELS,
  MEETING_RESPONSE_COLORS,
  MEETING_RESPONSE_LABELS,
  MEETING_ROOM_STATUS_COLORS,
  MEETING_ROOM_STATUS_LABELS,
  useMeetingGroups,
  useMeetingPeople,
  useMeetingRoles,
  type MeetingListItem,
  type MeetingResponse,
  type MeetingRoomStatus,
} from '../../api/meetings'
import { personOption, type PersonOption } from './meetingHelpers'

export function RoomStatusTag({ status }: { status: MeetingRoomStatus }) {
  return status === 'None' ? null : <Tag color={MEETING_ROOM_STATUS_COLORS[status]}>{MEETING_ROOM_STATUS_LABELS[status]}</Tag>
}

export function ResponseTag({ response }: { response: MeetingResponse }) {
  return <Tag color={MEETING_RESPONSE_COLORS[response]}>{MEETING_RESPONSE_LABELS[response]}</Tag>
}

/** Thẻ trạng thái của cuộc họp: đã hủy, đã kết thúc, họp mở, họp kín, định kỳ, phòng, có thay đổi, biên bản (quyết định 85c). */
/**
 * Quyết định 95: thư ký bấm Bắt đầu thì "Đang họp"; đến giờ họp mà chưa bấm thì "Chờ bắt đầu" (điểm danh vẫn mở từ 15 phút trước giờ
 * họp, chưa bắt đầu thì không ai bị tính đi trễ).
 */
export function ProgressTag({ item }: { item: MeetingListItem }) {
  if (item.status !== 'Scheduled' || item.ended) {
    return null
  }
  if (item.startedAtUtc) {
    return <Tag color="green">Đang họp</Tag>
  }
  return dayjs(item.startsAtUtc).isAfter(dayjs()) ? null : <Tag color="gold">Chờ bắt đầu</Tag>
}

export function MeetingTags({ item }: { item: MeetingListItem }) {
  return (
    <Space size={4} wrap>
      {item.status === 'Cancelled' ? <Tag color="error">Đã hủy</Tag> : item.ended ? <Tag>Đã kết thúc</Tag> : <ProgressTag item={item} />}
      {item.kind === 'Open' ? <Tag color="cyan">Họp mở</Tag> : null}
      {item.isConfidential && !item.hidden ? <Tag color="purple">Họp kín</Tag> : null}
      {item.seriesId ? <Tag title={item.seriesRule ?? undefined}>Định kỳ</Tag> : null}
      {item.status === 'Scheduled' ? <RoomStatusTag status={item.roomStatus} /> : null}
      {item.changed ? <Tag color="orange">Có thay đổi</Tag> : null}
      {item.minutesStatus ? (
        <Tag color={MEETING_MINUTES_STATUS_COLORS[item.minutesStatus]}>
          Biên bản: {MEETING_MINUTES_STATUS_LABELS[item.minutesStatus].toLowerCase()}
        </Tag>
      ) : null}
    </Space>
  )
}

/** Câu trả lời của tôi (người được mời, không phải chủ trì, thư ký). */
export function MyResponse({ item }: { item: MeetingListItem }) {
  const { me } = item
  if (!me.invited || me.chair || me.secretary || !me.response) {
    return null
  }
  return (
    <Space size={4} wrap>
      <ResponseTag response={me.response} />
      {me.substituteStatus === 'Pending' ? <Tag color="gold">Chờ duyệt người thay: {me.substituteName}</Tag> : null}
      {me.substituteStatus === 'Rejected' ? <Tag color="error">Không đồng ý người thay</Tag> : null}
      {me.response === 'Replaced' && me.substituteName ? (
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          Người dự thay: {me.substituteName}
        </Typography.Text>
      ) : null}
    </Space>
  )
}

interface PersonSelectProps {
  id?: string
  value?: string | string[] | null
  onChange?: (value: string | string[] | null) => void
  multiple?: boolean
  /** Người đã biết tên (người đang chọn khi sửa, người dùng hiện tại) để hiện tên trước khi tìm. */
  known?: PersonOption[]
  /** Bỏ khỏi kết quả tìm (người đã có tên trong cuộc họp). */
  exclude?: string[]
  placeholder?: string
  'aria-label'?: string
}

/**
 * Chọn nhân viên (mọi nhân viên, không gồm tài khoản màn hình; quyết định 95): gõ ít nhất 2 ký tự của họ tên, tên đăng nhập hoặc chức
 * danh (máy chủ tìm, tối đa 50 người).
 */
export function PersonSelect({ id, value, onChange, multiple = false, known = [], exclude = [], placeholder, ...rest }: PersonSelectProps) {
  const [search, setSearch] = useState('')
  const term = search.trim()
  const people = useMeetingPeople(term, term.length >= 2)
  // Tên của người đã chọn (kết quả tìm đổi theo chữ gõ nên giữ riêng để ô đã chọn vẫn hiện tên).
  const [labels, setLabels] = useState<Record<string, string>>({})
  const found = term.length >= 2 ? (people.data ?? []).map(personOption) : []
  const selected = value === null || value === undefined ? [] : Array.isArray(value) ? value : [value]
  const nameOf = (userId: string) => labels[userId] ?? known.find((k) => k.value === userId)?.label ?? found.find((f) => f.value === userId)?.label
  const options = [
    ...selected.map((userId) => ({ value: userId, label: nameOf(userId) ?? 'Người đã chọn' })),
    ...(term.length >= 2 ? found : known).filter((o) => !selected.includes(o.value) && !exclude.includes(o.value)),
  ]

  const remember = (ids: string[]) => {
    const add = Object.fromEntries(ids.map((userId) => [userId, nameOf(userId)]).filter(([, label]) => label)) as Record<string, string>
    setLabels((current) => ({ ...current, ...add }))
  }

  return (
    <Select
      id={id}
      aria-label={rest['aria-label']}
      mode={multiple ? 'multiple' : undefined}
      showSearch
      allowClear
      filterOption={false}
      searchValue={search}
      onSearch={setSearch}
      value={multiple ? selected : (selected[0] ?? undefined)}
      onChange={(next: string | string[] | undefined) => {
        const ids = next === undefined ? [] : Array.isArray(next) ? next : [next]
        remember(ids)
        setSearch('')
        onChange?.(multiple ? ids : (ids[0] ?? null))
      }}
      loading={people.isFetching}
      placeholder={placeholder ?? 'Gõ ít nhất 2 ký tự của họ tên để tìm'}
      notFoundContent={term.length >= 2 ? (people.isFetching ? 'Đang tìm…' : 'Không tìm thấy nhân viên.') : 'Gõ họ tên để tìm.'}
      options={options}
      style={{ width: '100%' }}
    />
  )
}

/**
 * Bốn cách mời (quyết định 85a): từng người, cả khoa/phòng (người có khoa/phòng chính là khoa đó), nhóm đặt sẵn (Phòng HCQT lập), vai
 * trò. Dùng trong biểu mẫu tạo cuộc họp và hộp Mời thêm; tên ô là `userIds`, `departmentIds`, `groupIds`, `roleIds`.
 */
export function InviteFields({ exclude = [] }: { exclude?: string[] }) {
  const departments = useDepartments(false)
  const groups = useMeetingGroups()
  const roles = useMeetingRoles()
  return (
    <>
      <Form.Item name="userIds" label="Mời từng người">
        <PersonSelect multiple exclude={exclude} />
      </Form.Item>
      <Form.Item name="departmentIds" label="Mời cả khoa/phòng" extra="Mời mọi nhân viên có khoa/phòng chính là khoa/phòng đã chọn.">
        <Select
          mode="multiple"
          allowClear
          showSearch
          optionFilterProp="label"
          placeholder="Chọn khoa/phòng"
          loading={departments.isPending}
          options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))}
        />
      </Form.Item>
      <Form.Item name="groupIds" label="Mời theo nhóm" extra="Nhóm đặt sẵn do Phòng HCQT lập (ví dụ Ban Giám đốc, Hội đồng thuốc).">
        <Select
          mode="multiple"
          allowClear
          showSearch
          optionFilterProp="label"
          placeholder={groups.data?.length === 0 ? 'Chưa có nhóm nào' : 'Chọn nhóm'}
          loading={groups.isPending}
          options={(groups.data ?? []).map((g) => ({ value: g.id, label: `${g.name} (${g.members.length} người)` }))}
        />
      </Form.Item>
      <Form.Item name="roleIds" label="Mời theo vai trò" extra="Mời mọi người có vai trò đã chọn.">
        <Select
          mode="multiple"
          allowClear
          showSearch
          optionFilterProp="label"
          placeholder="Chọn vai trò"
          loading={roles.isPending}
          options={(roles.data ?? []).map((r) => ({ value: r.id, label: `${r.name} (${r.memberCount} người)` }))}
        />
      </Form.Item>
    </>
  )
}
