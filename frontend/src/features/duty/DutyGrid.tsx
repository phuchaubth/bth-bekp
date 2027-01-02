import { ArrowDownOutlined, ArrowUpOutlined, DeleteOutlined } from '@ant-design/icons'
import { Button, Popconfirm, Space, Typography } from 'antd'
import dayjs from 'dayjs'
import type { AttendanceSymbol } from '../../api/attendance'
import type { DutyRoster, DutyRosterRow } from '../../api/duty'
import { countDays, dutyCellKey, dutySymbolName, weekday } from './dutyHelpers'

/** Cách bấm ô: Shift chọn cả vùng từ ô bấm trước; Ctrl (Cmd trên máy Mac) chọn thêm hoặc bỏ từng ô. */
export interface DutyClick {
  range: boolean
  toggle: boolean
}

/**
 * Lưới lịch trực tháng (quyết định 81c): mỗi người một dòng, mỗi ngày một ô (ký hiệu trực hoặc nghỉ bù cả ngày); cuối tuần, ngày lễ tô
 * nền; ô trùng ngày với lịch trực khác đã duyệt viền đỏ; cột Ngày trực, Nghỉ bù đếm theo dòng. Lịch còn nháp: bấm ô để chọn; cột cuối đổi
 * thứ tự, bỏ người khỏi lịch.
 */
export function DutyGrid({
  roster,
  symbols,
  meId,
  editable,
  selected,
  onCellClick,
  onMove,
  onRemove,
}: {
  roster: DutyRoster
  symbols: AttendanceSymbol[] | undefined
  meId: string | undefined
  editable: boolean
  selected: Set<string>
  onCellClick: (rowIndex: number, dayIndex: number, click: DutyClick) => void
  onMove: (rowIndex: number, offset: -1 | 1) => void
  onRemove: (row: DutyRosterRow) => void
}) {
  const conflicts = new Map(roster.conflicts.map((c) => [`${c.userId}:${c.date}`, c]))
  const off = (kind: string) => (kind === 'Weekday' ? undefined : 'attendance-off')
  return (
    <div className="attendance-grid-wrap">
      <table className="attendance-grid duty-grid" aria-label={`Lịch trực ${roster.name}`}>
        <thead>
          <tr>
            <th rowSpan={2} className="attendance-sticky-1">
              Stt
            </th>
            <th rowSpan={2} className="attendance-sticky-2 attendance-name">
              Họ tên
            </th>
            {roster.days.map((day) => (
              <th key={day.date} className={off(day.kind)}>
                {dayjs(day.date).format('DD')}
              </th>
            ))}
            <th rowSpan={2} className="attendance-total">
              Ngày trực
            </th>
            <th rowSpan={2} className="attendance-total">
              Nghỉ bù
            </th>
            {editable ? <th rowSpan={2} aria-label="Thao tác" /> : null}
          </tr>
          <tr>
            {roster.days.map((day) => (
              <th key={day.date} className={['attendance-half', off(day.kind)].filter(Boolean).join(' ')}>
                {day.kind === 'Holiday' ? 'Lễ' : weekday(day.date)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {roster.rows.map((row, rowIndex) => {
            const days = countDays(symbols, row.codes)
            // Lịch toàn viện có người nhiều khoa; lịch khoa có thể có người khoa khác trực cùng.
            const department = row.departmentName && row.departmentName !== roster.name ? row.departmentName : null
            return (
              <tr key={row.userId} className={row.userId === meId ? 'duty-me' : undefined}>
                <td className="attendance-sticky-1">{rowIndex + 1}</td>
                <td className="attendance-sticky-2 attendance-name">
                  <div>
                    {row.fullName}
                    {row.userId === meId ? <Typography.Text type="secondary"> (tôi)</Typography.Text> : null}
                  </div>
                  {row.title || department ? (
                    <Typography.Text type="secondary" style={{ fontSize: 11 }}>
                      {[row.title, department].filter(Boolean).join(' · ')}
                    </Typography.Text>
                  ) : null}
                </td>
                {row.codes.map((code, dayIndex) => {
                  const day = roster.days[dayIndex]
                  const conflict = conflicts.get(`${row.userId}:${day.date}`)
                  const key = dutyCellKey(row.userId, dayIndex)
                  const classes = [off(day.kind), conflict ? 'duty-conflict' : '', selected.has(key) ? 'attendance-selected' : '']
                    .filter(Boolean)
                    .join(' ')
                  const label = `${row.fullName}, ${dayjs(day.date).format('DD/MM')}`
                  const name = dutySymbolName(symbols, code)
                  const title = conflict
                    ? `${name ?? conflict.code}: trùng ngày với ${conflict.otherCode} ở lịch ${conflict.otherRosterName}`
                    : name
                  return (
                    <td key={day.date} className={classes || undefined}>
                      {editable ? (
                        <button
                          type="button"
                          className="attendance-cell"
                          aria-label={label}
                          aria-pressed={selected.has(key)}
                          title={title}
                          onClick={(event) =>
                            onCellClick(rowIndex, dayIndex, { range: event.shiftKey, toggle: event.ctrlKey || event.metaKey })
                          }
                        >
                          {code ?? ''}
                        </button>
                      ) : (
                        <span className="attendance-cell" aria-label={label} title={title}>
                          {code ?? ''}
                        </span>
                      )}
                    </td>
                  )
                })}
                <td className="attendance-total">{days.duty}</td>
                <td className="attendance-total">{days.rest}</td>
                {editable ? (
                  <td>
                    <Space size={0}>
                      <Button
                        size="small"
                        type="text"
                        icon={<ArrowUpOutlined />}
                        aria-label={`Đưa ${row.fullName} lên`}
                        disabled={rowIndex === 0}
                        onClick={() => onMove(rowIndex, -1)}
                      />
                      <Button
                        size="small"
                        type="text"
                        icon={<ArrowDownOutlined />}
                        aria-label={`Đưa ${row.fullName} xuống`}
                        disabled={rowIndex === roster.rows.length - 1}
                        onClick={() => onMove(rowIndex, 1)}
                      />
                      <Popconfirm
                        title={`Bỏ ${row.fullName} khỏi lịch trực?`}
                        description="Ô đã ghi của người này bị xóa khỏi lịch."
                        okText="Bỏ khỏi lịch"
                        cancelText="Không"
                        onConfirm={() => onRemove(row)}
                      >
                        <Button size="small" type="text" danger icon={<DeleteOutlined />} aria-label={`Bỏ ${row.fullName} khỏi lịch`} />
                      </Popconfirm>
                    </Space>
                  </td>
                ) : null}
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
