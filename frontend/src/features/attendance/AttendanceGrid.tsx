import { ArrowDownOutlined, ArrowUpOutlined, DeleteOutlined, LockOutlined } from '@ant-design/icons'
import { Button, Popconfirm, Space, Tooltip, Typography } from 'antd'
import dayjs from 'dayjs'
import { formatWorkDays, type AttendanceRow, type AttendanceSheet } from '../../api/attendance'
import { cellKey, symbolName, weekdayLabel } from './attendanceHelpers'

/** Các cột tổng hiện trên màn hình (đủ 14 cột của mẫu có trong file Excel). */
const TOTALS: { title: string; value: (row: AttendanceRow) => number }[] = [
  { title: 'Công hưởng lương', value: (row) => row.totals.paid },
  { title: 'Trực', value: (row) => row.totals.duty24 + row.totals.dutyShift },
  { title: 'Nghỉ bù', value: (row) => row.totals.compensatoryRest },
  { title: 'Phép', value: (row) => row.totals.paidPersonalLeave },
  { title: 'Không lương, BHXH', value: (row) => row.totals.unpaid },
]

const HALF_NAMES = ['sáng', 'chiều']

/**
 * Lưới bảng chấm công như mẫu: mỗi ngày hai ô Sáng, Chiều; cuối tuần, ngày lễ tô nền; ô ngày nghỉ phép đã duyệt khóa; ô người chấm công
 * đã ghi in đậm. Bảng còn ở khoa: bấm ô để chọn, giữ Shift để chọn cả vùng; cột cuối đổi thứ tự, bỏ nhân viên khỏi bảng.
 */
export function AttendanceGrid({
  sheet,
  names,
  editable,
  selected,
  onCellClick,
  onMove,
  onRemove,
}: {
  sheet: AttendanceSheet
  names: Map<string, string>
  editable: boolean
  selected: Set<string>
  onCellClick: (rowIndex: number, cellIndex: number, extend: boolean) => void
  onMove: (rowIndex: number, offset: -1 | 1) => void
  onRemove: (row: AttendanceRow) => void
}) {
  const confirmations = new Map(sheet.confirmations.map((c) => [c.userId, c]))
  return (
    <div className="attendance-grid-wrap">
      <table className="attendance-grid" aria-label={`Bảng chấm công ${sheet.departmentName}`}>
        <thead>
          <tr>
            <th rowSpan={3} className="attendance-sticky-1">
              Stt
            </th>
            <th rowSpan={3} className="attendance-sticky-2 attendance-name">
              Họ tên
            </th>
            {sheet.days.map((day) => (
              <th key={day.date} colSpan={2} className={day.kind === 'Weekday' ? undefined : 'attendance-off'}>
                {dayjs(day.date).format('DD/MM')}
              </th>
            ))}
            {TOTALS.map((t) => (
              <th key={t.title} rowSpan={3} className="attendance-total">
                {t.title}
              </th>
            ))}
            <th rowSpan={3} className="attendance-total">
              Xác nhận công
            </th>
            {editable ? <th rowSpan={3} aria-label="Thao tác" /> : null}
          </tr>
          <tr>
            {sheet.days.map((day) => (
              <th key={day.date} colSpan={2} className={day.kind === 'Weekday' ? undefined : 'attendance-off'}>
                {day.kind === 'Holiday' ? 'Lễ' : weekdayLabel(day.date)}
              </th>
            ))}
          </tr>
          <tr>
            {sheet.days.flatMap((day) =>
              ['S', 'C'].map((half) => (
                <th key={`${day.date}${half}`} className={day.kind === 'Weekday' ? 'attendance-half' : 'attendance-half attendance-off'}>
                  {half}
                </th>
              )),
            )}
          </tr>
        </thead>
        <tbody>
          {sheet.rows.map((row, rowIndex) => {
            const confirmation = confirmations.get(row.userId)
            return (
              <tr key={row.userId}>
                <td className="attendance-sticky-1">{rowIndex + 1}</td>
                <td className="attendance-sticky-2 attendance-name">
                  <div>{row.fullName}</div>
                  {row.title ? (
                    <Typography.Text type="secondary" style={{ fontSize: 11 }}>
                      {row.title}
                    </Typography.Text>
                  ) : null}
                </td>
                {row.cells.map((cell, index) => {
                  const day = sheet.days[Math.floor(index / 2)]
                  const label = `${row.fullName}, ${dayjs(day.date).format('DD/MM')} ${HALF_NAMES[index % 2]}`
                  const classes = [
                    day.kind === 'Weekday' ? '' : 'attendance-off',
                    cell.locked ? 'attendance-locked' : '',
                    cell.source === 'Manual' ? 'attendance-manual' : '',
                    selected.has(cellKey(row.userId, index)) ? 'attendance-selected' : '',
                  ]
                    .filter(Boolean)
                    .join(' ')
                  const title = cell.locked ? 'Ngày nghỉ phép đã duyệt: không chấm công được' : symbolName(names, cell.code)
                  return (
                    <td key={index} className={classes || undefined}>
                      {editable && !cell.locked ? (
                        <button
                          type="button"
                          className="attendance-cell"
                          aria-label={label}
                          aria-pressed={selected.has(cellKey(row.userId, index))}
                          title={title}
                          onClick={(event) => onCellClick(rowIndex, index, event.shiftKey)}
                        >
                          {cell.code ?? ''}
                        </button>
                      ) : (
                        <span className="attendance-cell" aria-label={label} title={title}>
                          {cell.locked ? <LockOutlined className="attendance-lock" /> : null}
                          {cell.code ?? ''}
                        </span>
                      )}
                    </td>
                  )
                })}
                {TOTALS.map((t) => (
                  <td key={t.title} className="attendance-total">
                    {formatWorkDays(t.value(row))}
                  </td>
                ))}
                <td className="attendance-total attendance-confirmations">
                  {confirmation ? (
                    <Tooltip
                      title={`Đến hôm nay: ${confirmation.confirmed} ngày xác nhận đúng hạn, ${confirmation.late} ngày xác nhận muộn, ${confirmation.missing} ngày chưa xác nhận.`}
                    >
                      <span>
                        {confirmation.confirmed + confirmation.late}
                        {confirmation.late > 0 ? <Typography.Text type="warning"> ({confirmation.late} muộn)</Typography.Text> : null}
                        {confirmation.missing > 0 ? <Typography.Text type="danger"> · chưa {confirmation.missing}</Typography.Text> : null}
                      </span>
                    </Tooltip>
                  ) : (
                    '—'
                  )}
                </td>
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
                        disabled={rowIndex === sheet.rows.length - 1}
                        onClick={() => onMove(rowIndex, 1)}
                      />
                      <Popconfirm
                        title={`Bỏ ${row.fullName} khỏi bảng chấm công?`}
                        description="Ô đã ghi của người này vẫn giữ nếu thêm lại."
                        okText="Bỏ khỏi bảng"
                        cancelText="Không"
                        onConfirm={() => onRemove(row)}
                      >
                        <Button size="small" type="text" danger icon={<DeleteOutlined />} aria-label={`Bỏ ${row.fullName} khỏi bảng`} />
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
