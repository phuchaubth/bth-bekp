import { Alert, Card, Empty, Flex, Grid, Progress, Segmented, Spin, Table, Typography, type TableProps } from 'antd'
import dayjs from 'dayjs'
import { useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import {
  useOutpatientTimeline,
  type OutpatientFormKind,
  type OutpatientMilestone,
  type OutpatientTimeline,
  type TimelineDays,
} from '../../api/reports'
import { BORDER } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { Permissions, hasAnyPermission } from '../../auth/permissions'
import { BarChart } from '../../components/BarChart'
import { formatNumber } from '../../components/chartUtils'
import { errorMessage } from '../../utils/formErrors'
import { ASSESSMENT_PERMISSIONS, assessmentDetailPath } from '../assessments/assessmentAccess'
import { ATTENTION_COLOR, COMPLETED_COLOR, CREATED_COLOR } from './dashboardColors'
import { formatMinutes } from './formatMinutes'

type TimelineItem = OutpatientTimeline['items'][number]

const KIND_LABELS: Record<OutpatientFormKind, string> = {
  Registration: 'Phiếu đăng ký khám bệnh',
  Nurse: 'Nhận định – Điều dưỡng',
  Doctor: 'Nhận định – Bác sĩ',
}

const COMPLETED_LABELS: Record<OutpatientFormKind, string> = {
  Registration: 'Nhân viên ký hoàn tất',
  Nurse: 'Điều dưỡng ký hoàn tất',
  Doctor: 'Bác sĩ ký hoàn tất',
}

const milestoneLabel = (kind: OutpatientFormKind, milestone: OutpatientMilestone) =>
  milestone === 'Created' ? 'Lập phiếu' : milestone === 'PatientSigned' ? 'Người bệnh ký' : COMPLETED_LABELS[kind]

const DAY_OPTIONS: { value: TimelineDays; label: string }[] = [
  { value: 1, label: 'Hôm nay' },
  { value: 7, label: '7 ngày' },
  { value: 30, label: '30 ngày' },
]

const milestoneAt = (item: TimelineItem, milestone: OutpatientMilestone) =>
  milestone === 'Created' ? item.createdAtUtc : milestone === 'PatientSigned' ? item.patientSignedAtUtc : item.completedAtUtc

/** Số phút theo giờ:phút hiện trên màn hình (bỏ giây), như máy chủ. */
const minutesBetween = (start: string | null, end: string | null) =>
  start && end ? dayjs(end).startOf('minute').diff(dayjs(start).startOf('minute'), 'minute') : null

/**
 * Thời gian thực hiện phiếu ngoại trú (quyết định 180): số phiếu qua từng mốc, theo giờ trong ngày và mốc của từng phiếu. Mỗi loại phiếu
 * chỉ hiện khi tài khoản có quyền xem; không hiện tên người bệnh.
 */
export function OutpatientTimelineCard() {
  const { hasPermission } = useAuth()
  const kinds: OutpatientFormKind[] = [
    ...(hasPermission(Permissions.ConsentsRead) ? (['Registration'] as const) : []),
    ...(hasAnyPermission(ASSESSMENT_PERMISSIONS, hasPermission) ? (['Nurse', 'Doctor'] as const) : []),
  ]
  return kinds.length > 0 ? <TimelineCard kinds={kinds} /> : null
}

function TimelineCard({ kinds }: { kinds: OutpatientFormKind[] }) {
  const [kind, setKind] = useState(kinds[0])
  const [days, setDays] = useState<TimelineDays>(1)
  const compact = !Grid.useBreakpoint().md
  const { data, error, isPending } = useOutpatientTimeline(kind, days)

  return (
    <Card
      size="small"
      role="group"
      aria-label="Thời gian thực hiện phiếu ngoại trú"
      title="Ngoại trú: thời gian thực hiện phiếu"
      extra={<Segmented size="small" aria-label="Khoảng ngày" value={days} onChange={setDays} options={DAY_OPTIONS} />}
    >
      <Flex vertical gap={16}>
        {kinds.length > 1 && (
          <Segmented
            aria-label="Loại phiếu"
            vertical={compact}
            value={kind}
            onChange={setKind}
            options={kinds.map((value) => ({ value, label: KIND_LABELS[value] }))}
            style={{ alignSelf: 'start' }}
          />
        )}
        {isPending ? (
          <Spin />
        ) : !data ? (
          <Alert type="error" showIcon title={errorMessage(error)} />
        ) : data.total === 0 ? (
          <Empty
            image={Empty.PRESENTED_IMAGE_SIMPLE}
            description={days === 1 ? 'Hôm nay chưa có phiếu nào được lập.' : `Không có phiếu nào được lập trong ${days} ngày qua.`}
          />
        ) : (
          <TimelineBody data={data} showDate={days > 1} />
        )}
      </Flex>
    </Card>
  )
}

function TimelineBody({ data, showDate }: { data: OutpatientTimeline; showDate: boolean }) {
  const { kind, steps, limitMinutes, hours } = data
  const busy = hours.filter((h) => h.created > 0 || h.completed > 0).map((h) => h.hour)
  // Luôn đủ giờ hành chính để so sánh các ngày; phiếu ngoài giờ thì nới thêm.
  const shownHours = hours.filter((h) => h.hour >= Math.min(6, ...busy) && h.hour <= Math.max(17, ...busy))

  return (
    <>
      <section aria-label="Số phiếu qua từng mốc">
        <Heading>Số phiếu qua từng mốc</Heading>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
          {steps.map((step, index) => {
            const previous = index === 0 ? 'tiếp nhận' : milestoneLabel(kind, steps[index - 1].milestone).toLowerCase()
            return (
              <Box key={step.milestone} title={`${index + 1}. ${milestoneLabel(kind, step.milestone)}`} value={formatNumber(step.reached)}>
                <Progress
                  aria-hidden
                  percent={(step.reached / data.total) * 100}
                  showInfo={false}
                  size={{ height: 6 }}
                  strokeColor={CREATED_COLOR}
                  style={{ lineHeight: 1, margin: '6px 0' }}
                />
                <Typography.Text type="secondary">
                  {step.medianMinutes === null ? (
                    `Chưa có số phút từ lúc ${previous}`
                  ) : (
                    <>
                      Thường mất <strong>{formatMinutes(step.medianMinutes)}</strong> từ lúc {previous}
                    </>
                  )}
                </Typography.Text>
                {index > 0 && <Attention count={step.waiting} text="phiếu đang chờ mốc này" none="Không còn phiếu chờ" />}
              </Box>
            )
          })}
          <Box title="Từ tiếp nhận đến hoàn tất" value={data.medianMinutes === null ? '—' : formatMinutes(data.medianMinutes)}>
            <Typography.Text type="secondary">
              {data.maxMinutes === null ? 'Chưa có phiếu hoàn tất gắn lượt tiếp nhận' : `Lâu nhất ${formatMinutes(data.maxMinutes)}`}
            </Typography.Text>
            {limitMinutes > 0 && (
              <Attention
                count={data.overdue}
                text={`phiếu quá hạn ký ${formatMinutes(limitMinutes)}`}
                none={`Không có phiếu quá hạn ký ${formatMinutes(limitMinutes)}`}
              />
            )}
          </Box>
        </div>
      </section>
      <section aria-label="Theo giờ trong ngày">
        <Heading>Theo giờ trong ngày</Heading>
        <BarChart
          title={`${KIND_LABELS[kind]}: số phiếu lập và ký hoàn tất theo giờ trong ngày`}
          labels={shownHours.map((h) => `${h.hour} giờ`)}
          series={[
            { name: 'Phiếu lập', color: CREATED_COLOR, values: shownHours.map((h) => h.created) },
            { name: 'Ký hoàn tất', color: COMPLETED_COLOR, values: shownHours.map((h) => h.completed) },
          ]}
        />
      </section>
      <section aria-label="Mốc thời gian từng phiếu">
        <Heading>Mốc thời gian từng phiếu</Heading>
        <TimelineTable data={data} showDate={showDate} />
        <Typography.Paragraph type="secondary" style={{ margin: '8px 0 0', fontSize: 12 }}>
          {data.total > data.items.length && `Hiện ${data.items.length} trong ${formatNumber(data.total)} phiếu, mới nhất trước. `}
          {kind === 'Registration' && 'Phiếu đăng ký chỉ biết giờ tiếp nhận khi nhân viên chọn lượt và ký hoàn tất. '}
          Giờ trong bảng là giờ thực tế.
        </Typography.Paragraph>
      </section>
    </>
  )
}

function TimelineTable({ data, showDate }: { data: OutpatientTimeline; showDate: boolean }) {
  const { kind, steps } = data
  const time = (at: string) => dayjs(at).format(showDate ? 'DD/MM HH:mm' : 'HH:mm')
  const columns: TableProps<TimelineItem>['columns'] = [
    {
      title: 'Số phiếu',
      dataIndex: 'number',
      render: (number: string, item) => (
        <Link to={kind === 'Registration' ? `/phieu-dong-thuan/${item.id}` : assessmentDetailPath(item.id)} style={{ whiteSpace: 'nowrap' }}>
          {number}
        </Link>
      ),
    },
    { title: 'Tiếp nhận', dataIndex: 'receivedAt', render: (at: string | null) => (at ? time(at) : 'Chưa gắn lượt') },
    ...steps.map((step, index) => ({
      title: milestoneLabel(kind, step.milestone),
      key: step.milestone,
      render: (_: unknown, item: TimelineItem) => {
        const at = milestoneAt(item, step.milestone)
        if (!at) {
          return <Typography.Text style={{ color: ATTENTION_COLOR, fontWeight: 600 }}>Đang chờ</Typography.Text>
        }
        const gap = minutesBetween(index === 0 ? item.receivedAt : milestoneAt(item, steps[index - 1].milestone), at)
        return (
          <>
            {time(at)}
            {gap !== null && (
              <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
                {gap < 0 ? 'trước khi tiếp nhận' : `+${formatMinutes(gap)}`}
              </Typography.Text>
            )}
          </>
        )
      },
    })),
    {
      title: 'Từ tiếp nhận đến hoàn tất',
      key: 'total',
      render: (_, item) => {
        const minutes = minutesBetween(item.receivedAt, item.completedAtUtc)
        const text = minutes === null || minutes < 0 ? '–' : formatMinutes(minutes)
        return item.overdue ? (
          <Typography.Text style={{ color: ATTENTION_COLOR, fontWeight: 600 }}>{text === '–' ? 'Quá hạn ký' : `${text} (quá hạn ký)`}</Typography.Text>
        ) : (
          text
        )
      },
    },
  ]
  return <Table size="small" rowKey="id" columns={columns} dataSource={data.items} pagination={false} scroll={{ x: 760 }} />
}

const Heading = ({ children }: { children: ReactNode }) => (
  <Typography.Text strong style={{ display: 'block', marginBottom: 8 }}>
    {children}
  </Typography.Text>
)

function Box({ title, value, children }: { title: string; value: string; children: ReactNode }) {
  return (
    <div role="group" aria-label={title} style={{ border: `1px solid ${BORDER}`, borderRadius: 8, padding: 12 }}>
      <Typography.Text strong>{title}</Typography.Text>
      <div style={{ fontSize: 24, fontWeight: 600, lineHeight: 1.3 }}>{value}</div>
      {children}
    </div>
  )
}

function Attention({ count, text, none }: { count: number; text: string; none: string }) {
  return (
    <Typography.Text
      type={count > 0 ? undefined : 'secondary'}
      style={{ display: 'block', ...(count > 0 && { color: ATTENTION_COLOR, fontWeight: 600 }) }}
    >
      {count > 0 ? `${formatNumber(count)} ${text}` : none}
    </Typography.Text>
  )
}
