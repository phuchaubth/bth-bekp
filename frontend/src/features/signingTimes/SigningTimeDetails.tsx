import { Descriptions, Tag } from 'antd'
import { SIGNING_TIME_STATUS_COLORS, SIGNING_TIME_STATUS_LABELS, type SigningTime, type SigningTimeStatus } from '../../api/signingTimes'
import { formatDateTime } from '../../utils/format'

export function SigningTimeStatusTag({ status }: { status: SigningTimeStatus }) {
  return <Tag color={SIGNING_TIME_STATUS_COLORS[status]}>{SIGNING_TIME_STATUS_LABELS[status]}</Tag>
}

const decision = (name: string | null, at: string | null) => (name ? `${name}, ${formatDateTime(at)}` : null)

/** Đủ thông tin để đối chiếu: giờ đề xuất, giờ ký thực tế, lý do, ai duyệt lúc nào. */
export function SigningTimeDetails({ item }: { item: SigningTime }) {
  const department = decision(item.departmentDecidedByName, item.departmentDecidedAtUtc)
  const planning = decision(item.planningDecidedByName, item.planningDecidedAtUtc)
  return (
    <Descriptions size="small" column={{ xs: 1, md: 2 }}>
      <Descriptions.Item label="Giờ đề xuất">
        <strong>{formatDateTime(item.proposedAtUtc)}</strong>
      </Descriptions.Item>
      <Descriptions.Item label="Người đề xuất">
        {item.requestedByName}, {formatDateTime(item.requestedAtUtc)}
      </Descriptions.Item>
      <Descriptions.Item label="Lý do" span="filled">
        {item.reason}
      </Descriptions.Item>
      {department && <Descriptions.Item label="Trưởng khoa">{department}</Descriptions.Item>}
      {planning && <Descriptions.Item label="Phòng KHTH">{planning}</Descriptions.Item>}
      {item.departmentNote && (
        <Descriptions.Item label="Ý kiến Trưởng khoa" span="filled">
          {item.departmentNote}
        </Descriptions.Item>
      )}
      {item.planningNote && (
        <Descriptions.Item label="Ý kiến Phòng KHTH" span="filled">
          {item.planningNote}
        </Descriptions.Item>
      )}
      {item.rejectReason && (
        <Descriptions.Item label="Lý do không duyệt" span="filled">
          {item.rejectReason}
        </Descriptions.Item>
      )}
      {item.usedAtUtc && <Descriptions.Item label="Giờ ký thực tế">{formatDateTime(item.usedAtUtc)}</Descriptions.Item>}
    </Descriptions>
  )
}
