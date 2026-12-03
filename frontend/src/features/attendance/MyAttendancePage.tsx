import { CheckOutlined, EditOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Col, Popconfirm, Row, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import {
  ATTENDANCE_PART_LABELS,
  attendanceApi,
  attendanceKeys,
  formatPeriodMonth,
  formatWorkDays,
  useAttendanceMe,
  useAttendanceSymbols,
  type AttendanceCorrection,
  type AttendanceExplanationKind,
  type AttendanceMeDay,
} from '../../api/attendance'
import { StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { MyOvertimeCard } from '../overtime/OvertimeParts'
import { monthParam, parseMonth, symbolName, symbolNames, useAttendanceSaved, weekdayLabel } from './attendanceHelpers'
import { CorrectionModal } from './AttendanceModals'
import { CodeText, CorrectionStatusTag, MonthPicker, SheetStatusTag } from './AttendanceParts'
import { ExplanationModal } from './PunchModals'
import { LateEarly, PunchDayTag, PunchTimes } from './PunchParts'

/**
 * Công của tôi (quyết định 81a): công từng ngày (sáng, chiều) theo bảng chấm công của khoa/phòng chính; tự xác nhận công hằng ngày (hạn:
 * hết ngày làm việc tiếp theo, quá hạn ghi xác nhận muộn); ngày nghỉ phép đã duyệt không cần xác nhận; đề nghị sửa công gửi người chấm
 * công của khoa.
 */
export function MyAttendancePage() {
  const [params, setParams] = useSearchParams()
  const picked = parseMonth(params.get('thang'))
  const me = useAttendanceMe(picked?.year, picked?.month)
  const symbols = useAttendanceSymbols()
  const names = symbolNames(symbols.data)
  const saved = useAttendanceSaved()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [correcting, setCorrecting] = useState<AttendanceMeDay | null>(null)
  const [explaining, setExplaining] = useState<{ date: string; kind: AttendanceExplanationKind; minutes: number } | null>(null)
  const data = me.data
  const today = dayjs().format('YYYY-MM-DD')

  const confirm = useMutation({
    mutationFn: (date: string) => attendanceApi.confirm(date),
    onSuccess: (result, date) => {
      queryClient.setQueryData(attendanceKeys.me(picked?.year, picked?.month), result)
      saved()
      void message.success(`Đã xác nhận công ngày ${formatDate(date)}.`)
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const cancel = useMutation({
    mutationFn: (id: string) => attendanceApi.cancelCorrection(id),
    onSuccess: () => {
      saved()
      void message.success('Đã hủy đề nghị sửa công.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })

  const pending = data?.days.filter((d) => d.needsConfirmation).length ?? 0
  // Điểm danh vào/ra (quyết định 81b): hiện khi đã dùng điểm danh hoặc trong kỳ có lượt điểm danh.
  const showPunch = data ? data.punchFromDate !== null || data.days.some((d) => d.punch !== null) : false
  const punchColumns: TableColumnsType<AttendanceMeDay> = [
    { title: 'Vào – ra', width: 110, render: (_, day) => (day.punch ? <PunchTimes day={day.punch} /> : null) },
    {
      title: 'Điểm danh',
      width: 300,
      render: (_, day) => {
        const punch = day.punch
        if (!punch || punch.status === 'NotRequired' || punch.status === 'Upcoming') {
          return null
        }
        // Ngày thiếu điểm danh đã có ký hiệu khác (nghỉ bù, trực, công tác…) hoặc đã sửa công: không báo thiếu.
        const missing = punch.status === 'NoPunch' || punch.status === 'MissingIn' || punch.status === 'MissingOut'
        return (
          <Space size={4} wrap>
            {missing && !day.punchMissing ? null : <PunchDayTag day={punch} />}
            <LateEarly day={punch} />
            {punch.lateBeyondGrace && !punch.lateExplanation ? (
              <Button size="small" onClick={() => setExplaining({ date: day.date, kind: 'Late', minutes: punch.lateMinutes })}>
                Giải trình trễ
              </Button>
            ) : null}
            {punch.earlyBeyondGrace && !punch.earlyExplanation ? (
              <Button size="small" onClick={() => setExplaining({ date: day.date, kind: 'Early', minutes: punch.earlyMinutes })}>
                Giải trình sớm
              </Button>
            ) : null}
          </Space>
        )
      },
    },
  ]
  const dayColumns: TableColumnsType<AttendanceMeDay> = [
    {
      title: 'Ngày',
      width: 150,
      render: (_, day) => (
        <Space size={6}>
          <Typography.Text type={day.kind === 'Weekday' ? undefined : 'secondary'}>
            {weekdayLabel(day.date)}, {dayjs(day.date).format('DD/MM')}
          </Typography.Text>
          {day.kind === 'Holiday' ? <Tag color="purple">Ngày lễ</Tag> : null}
        </Space>
      ),
    },
    { title: 'Sáng', width: 80, align: 'center', render: (_, day) => <CodeText code={day.morning} name={symbolName(names, day.morning)} /> },
    { title: 'Chiều', width: 80, align: 'center', render: (_, day) => <CodeText code={day.afternoon} name={symbolName(names, day.afternoon)} /> },
    ...(showPunch ? punchColumns : []),
    {
      title: 'Xác nhận',
      width: 260,
      render: (_, day) => {
        if (day.onLeave) {
          return <Tag>Nghỉ phép đã duyệt</Tag>
        }
        if (day.confirmedAtUtc) {
          return (
            <Space size={4} wrap>
              <Tag color={day.late ? 'orange' : 'green'}>{day.late ? 'Xác nhận muộn' : 'Đã xác nhận'}</Tag>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {formatDateTime(day.confirmedAtUtc)}
              </Typography.Text>
            </Space>
          )
        }
        if (day.needsConfirmation) {
          const overdue = today > day.deadline
          return (
            <Space size={4} wrap>
              <Tag color={overdue ? 'red' : 'blue'}>{overdue ? 'Quá hạn, chưa xác nhận' : 'Chưa xác nhận'}</Tag>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                Hạn {formatDate(day.deadline)}
              </Typography.Text>
            </Space>
          )
        }
        return <Typography.Text type="secondary">—</Typography.Text>
      },
    },
    {
      title: '',
      width: 250,
      fixed: 'right',
      render: (_, day) => (
        <Space size={4} wrap>
          {day.needsConfirmation ? (
            <Button
              size="small"
              type="primary"
              icon={<CheckOutlined />}
              loading={confirm.isPending && confirm.variables === day.date}
              onClick={() => confirm.mutate(day.date)}
            >
              Xác nhận
            </Button>
          ) : null}
          {day.date <= today && !day.onLeave && data?.departmentId ? (
            <Button size="small" icon={<EditOutlined />} onClick={() => setCorrecting(day)}>
              Đề nghị sửa
            </Button>
          ) : null}
        </Space>
      ),
    },
  ]

  const correctionColumns: TableColumnsType<AttendanceCorrection> = [
    { title: 'Ngày', width: 110, render: (_, c) => formatDate(c.date) },
    { title: 'Buổi', width: 100, render: (_, c) => ATTENDANCE_PART_LABELS[c.part] },
    {
      title: 'Hiện tại → đề nghị',
      width: 150,
      render: (_, c) => (
        <>
          {c.currentCodes} → <strong>{c.requestedCode}</strong>
        </>
      ),
    },
    { title: 'Lý do', dataIndex: 'reason', width: 240 },
    {
      title: 'Trạng thái',
      width: 260,
      render: (_, c) => (
        <Space size={4} wrap>
          <CorrectionStatusTag status={c.status} />
          {c.decidedByName ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {c.decidedByName}
              {c.decisionNote ? `: ${c.decisionNote}` : ''}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    {
      title: '',
      width: 90,
      render: (_, c) =>
        c.canCancel ? (
          <Popconfirm title="Hủy đề nghị sửa công này?" okText="Hủy đề nghị" cancelText="Không" onConfirm={() => cancel.mutate(c.id)}>
            <Button size="small" danger loading={cancel.isPending && cancel.variables === c.id}>
              Hủy
            </Button>
          </Popconfirm>
        ) : null,
    },
  ]

  return (
    <>
      <PageHeader
        title="Công của tôi"
        extra={
          data ? (
            <MonthPicker
              value={{ year: data.year, month: data.month }}
              onChange={(value) => setParams({ thang: monthParam(value) }, { replace: true })}
            />
          ) : null
        }
      />
      {me.isError ? <Alert type="error" showIcon title={errorMessage(me.error)} style={{ marginBottom: 16 }} /> : null}
      {data ? (
        <>
          {data.departmentId ? null : (
            <Alert
              type="warning"
              showIcon
              style={{ marginBottom: 16 }}
              title="Tài khoản chưa có khoa/phòng chính: nhờ quản trị hệ thống cập nhật để xem công theo bảng chấm công của khoa và đề nghị sửa công."
            />
          )}
          <Card size="small" style={{ marginBottom: 16 }}>
            <Space wrap size={[16, 4]}>
              <span>
                Tháng <strong>{formatPeriodMonth(data.year, data.month)}</strong>: từ {formatDate(data.fromDate)} đến {formatDate(data.toDate)}
              </span>
              {data.departmentName ? <span>Khoa/Phòng: {data.departmentName}</span> : null}
              <span>
                Bảng chấm công của khoa: <SheetStatusTag status={data.sheetStatus} />
              </span>
              {data.sheetStatus ? null : (
                <Typography.Text type="secondary">Khoa chưa tạo bảng: đang hiện công mặc định (ngày thường X, ngày lễ L, ngày phép P).</Typography.Text>
              )}
              {data.punchFromDate ? (
                <span>
                  Tính công theo điểm danh từ <strong>{formatDate(data.punchFromDate)}</strong>: quên điểm danh thì bấm “Đề nghị sửa”.
                </span>
              ) : null}
            </Space>
          </Card>
          <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
            <Col xs={12} md={6}>
              <StatTile label="Ngày công hưởng lương" value={formatWorkDays(data.totals.paid)}>
                Tổng các cột hưởng lương của mẫu
              </StatTile>
            </Col>
            <Col xs={12} md={6}>
              <StatTile label="Ngày công trực" value={formatWorkDays(data.totals.duty24 + data.totals.dutyShift)}>
                Trực 24/24, trực ca, trực hành chánh
              </StatTile>
            </Col>
            <Col xs={12} md={6}>
              <StatTile label="Nghỉ phép, việc riêng có lương" value={formatWorkDays(data.totals.paidPersonalLeave)}>
                P, Pdd, Pc, Ptg
              </StatTile>
            </Col>
            <Col xs={12} md={6}>
              <StatTile
                label="Ngày chưa xác nhận"
                value={<Typography.Text type={pending > 0 ? 'warning' : undefined}>{pending}</Typography.Text>}
              >
                Đến hôm nay; hạn là hết ngày làm việc tiếp theo
              </StatTile>
            </Col>
          </Row>
          <Card size="small" title="Công từng ngày" style={{ marginBottom: 16 }}>
            <Table
              rowKey="date"
              size="small"
              columns={dayColumns}
              dataSource={data.days}
              pagination={false}
              scroll={{ x: showPunch ? 1230 : 820 }}
              rowClassName={(day) => (day.kind === 'Weekday' ? '' : 'attendance-day-off')}
            />
          </Card>
          <Card size="small" title="Đề nghị sửa công của tôi">
            <Table
              rowKey="id"
              size="small"
              columns={correctionColumns}
              dataSource={data.corrections}
              pagination={false}
              scroll={{ x: 950 }}
              locale={{ emptyText: 'Chưa có đề nghị sửa công trong tháng.' }}
            />
          </Card>
          <MyOvertimeCard year={data.year} month={data.month} />
        </>
      ) : null}
      {explaining ? (
        <ExplanationModal date={explaining.date} kind={explaining.kind} minutes={explaining.minutes} onClose={() => setExplaining(null)} />
      ) : null}
      {correcting ? (
        <CorrectionModal
          date={correcting.date}
          current={`${correcting.morning ?? '—'}/${correcting.afternoon ?? '—'}`}
          symbols={symbols.data}
          onClose={() => setCorrecting(null)}
        />
      ) : null}
    </>
  )
}
