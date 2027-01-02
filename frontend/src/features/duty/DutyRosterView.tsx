import {
  CheckOutlined,
  DeleteOutlined,
  EditOutlined,
  FilePdfOutlined,
  RollbackOutlined,
  SendOutlined,
  SwapOutlined,
  SyncOutlined,
  UserAddOutlined,
} from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Checkbox, Collapse, Input, Popconfirm, Space, Tag, Typography } from 'antd'
import dayjs from 'dayjs'
import { useState } from 'react'
import type { AttendanceSymbol } from '../../api/attendance'
import { dutyApi, dutyKeys, type DutyEntryInput, type DutyRoster, type DutyRosterList, type DutyRosterRow } from '../../api/duty'
import { useAuth } from '../../auth/authContext'
import { saveBlob } from '../../utils/download'
import { formatDateTime } from '../../utils/format'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { DutyGrid, type DutyClick } from './DutyGrid'
import { dutyCellKey, dutySymbols, fillCells, formatMonth, parsePattern, rotationCells, sameCode, useDutySaved } from './dutyHelpers'
import { AddDutyMemberModal, HospitalRosterModal, ReturnRosterModal } from './DutyModals'
import { DutyCodeSelect, RosterStatusTag } from './DutyParts'

/** Số ô trùng liệt kê trong cảnh báo (còn lại xem viền đỏ trên lưới). */
const CONFLICTS_LISTED = 10

/**
 * Một lịch trực tháng (quyết định 81c): người lập lịch của khoa (hoặc Phòng KHTH với lịch toàn viện) chọn ô rồi ghi ký hiệu, điền ca xoay
 * vòng (N → Đ → B1), thêm bớt, sắp xếp người, gửi Phòng KHTH; Phòng KHTH duyệt (hết ô trùng với lịch khác đã duyệt) hoặc trả lại có lý
 * do; người có trên lịch đã duyệt đề nghị đổi trực; ai xem được lịch đều in PDF.
 */
export function DutyRosterView({
  roster,
  symbols,
  onRequestSwap,
  onDeleted,
}: {
  roster: DutyRoster
  symbols: AttendanceSymbol[] | undefined
  onRequestSwap: (rosterId: string) => void
  onDeleted: () => void
}) {
  const { user } = useAuth()
  const { message } = App.useApp()
  const saved = useDutySaved()
  const queryClient = useQueryClient()
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [anchor, setAnchor] = useState<{ row: number; day: number } | null>(null)
  const [code, setCode] = useState<string | null>(null)
  const [pattern, setPattern] = useState('')
  const [stagger, setStagger] = useState(true)
  const [modal, setModal] = useState<'add' | 'return' | 'rename' | null>(null)
  const hospital = roster.kind === 'Hospital'
  const onError = (error: unknown) => void message.error(errorMessageWithDetails(error))
  const keep =
    (text?: string, timesheet = false) =>
    (result: DutyRoster) => {
      saved({ roster: result, timesheet })
      if (text) {
        void message.success(text)
      }
    }

  const entries = useMutation({
    mutationFn: (cells: DutyEntryInput[]) => dutyApi.setEntries(roster.id, cells),
    onSuccess: (result) => {
      setSelected(new Set())
      keep()(result)
    },
    onError,
  })
  const members = useMutation({ mutationFn: (action: () => Promise<DutyRoster>) => action(), onSuccess: keep(), onError })
  const submit = useMutation({ mutationFn: () => dutyApi.submit(roster.id), onSuccess: keep('Đã gửi lịch trực cho Phòng KHTH.'), onError })
  const approve = useMutation({
    mutationFn: () => dutyApi.approve(roster.id),
    onSuccess: keep('Đã duyệt lịch trực: bảng chấm công tự điền theo lịch (ô chưa ghi tay).', true),
    onError,
  })
  const remove = useMutation({
    mutationFn: () => dutyApi.remove(roster.id),
    onSuccess: () => {
      // Bỏ lịch đã xóa khỏi danh sách đang giữ rồi tải lại các danh sách. Không tải lại lịch đã xóa và không bỏ dữ liệu của lịch đó
      // ngay: địa chỉ trang (lịch đang mở) đổi sau một nhịp, bỏ dữ liệu ngay thì trang tải lại lịch đã xóa và báo lỗi không tìm thấy.
      queryClient.setQueryData<DutyRosterList>(dutyKeys.rosters(roster.year, roster.month), (list) =>
        list
          ? {
              ...list,
              departments: list.departments.map((d) =>
                d.rosterId === roster.id
                  ? { ...d, rosterId: null, status: null, memberCount: 0, entryCount: 0, submittedAtUtc: null, approvedAtUtc: null, returnReason: null }
                  : d,
              ),
              hospital: list.hospital.filter((h) => h.rosterId !== roster.id),
            }
          : list,
      )
      saved({ deletedId: roster.id })
      void message.success('Đã xóa lịch trực.')
      onDeleted()
    },
    onError,
  })
  const pdf = useMutation({ mutationFn: () => dutyApi.rosterPdf(roster.id), onSuccess: (file) => saveBlob(file.blob, file.fileName), onError })

  const click = (rowIndex: number, dayIndex: number, how: DutyClick) => {
    const key = dutyCellKey(roster.rows[rowIndex].userId, dayIndex)
    if (how.range && anchor && anchor.row < roster.rows.length) {
      // Giữ Shift: chọn thêm cả vùng từ ô bấm trước đến ô này.
      const next = new Set(selected)
      for (let r = Math.min(anchor.row, rowIndex); r <= Math.max(anchor.row, rowIndex); r++) {
        for (let d = Math.min(anchor.day, dayIndex); d <= Math.max(anchor.day, dayIndex); d++) {
          next.add(dutyCellKey(roster.rows[r].userId, d))
        }
      }
      setSelected(next)
      return
    }
    // Giữ Ctrl: chọn thêm hoặc bỏ ô này; bấm thường: chỉ chọn ô này (bấm lại ô đang chọn duy nhất thì bỏ chọn).
    const next = new Set(how.toggle ? selected : [])
    if (how.toggle ? selected.has(key) : selected.has(key) && selected.size === 1) {
      next.delete(key)
    } else {
      next.add(key)
    }
    setSelected(next)
    setAnchor({ row: rowIndex, day: dayIndex })
  }

  const move = (rowIndex: number, offset: -1 | 1) => {
    const ids = roster.rows.map((r) => r.userId)
    ;[ids[rowIndex], ids[rowIndex + offset]] = [ids[rowIndex + offset], ids[rowIndex]]
    members.mutate(() => dutyApi.reorderMembers(roster.id, ids))
  }
  const removeMember = (row: DutyRosterRow) => members.mutate(() => dutyApi.removeMember(roster.id, row.userId))

  const parsed = parsePattern(pattern)
  const usable = dutySymbols(symbols)
  const unknown = (parsed ?? []).filter((c): c is string => c !== null && !usable.some((s) => sameCode(s.code, c)))
  const filled = roster.rows.reduce((sum, row) => sum + row.codes.filter((c) => c !== null).length, 0)

  return (
    <>
      <Card size="small" style={{ marginBottom: 12 }}>
        <Space wrap size={[16, 8]} style={{ width: '100%', justifyContent: 'space-between' }}>
          <Space wrap size={[16, 4]}>
            <Typography.Text strong>{roster.name}</Typography.Text>
            <span>Tháng {formatMonth(roster)}</span>
            <RosterStatusTag kind={roster.kind} status={roster.status} />
            <Typography.Text type="secondary">
              {roster.rows.length} người, {filled} ô đã xếp
            </Typography.Text>
            {roster.submittedAtUtc && roster.status !== 'Draft' && !hospital ? (
              <Typography.Text type="secondary">
                Gửi: {roster.submittedByName}, {formatDateTime(roster.submittedAtUtc)}
              </Typography.Text>
            ) : null}
            {roster.approvedAtUtc && roster.status === 'Approved' ? (
              <Typography.Text type="secondary">
                Duyệt: {roster.approvedByName}, {formatDateTime(roster.approvedAtUtc)}
              </Typography.Text>
            ) : null}
          </Space>
          <Space wrap>
            {roster.canRequestSwap ? (
              <Button icon={<SwapOutlined />} onClick={() => onRequestSwap(roster.id)}>
                Đề nghị đổi trực
              </Button>
            ) : null}
            <Button icon={<FilePdfOutlined />} loading={pdf.isPending} onClick={() => pdf.mutate()}>
              In lịch trực
            </Button>
            {roster.canRename ? (
              <Button icon={<EditOutlined />} onClick={() => setModal('rename')}>
                Đổi tên
              </Button>
            ) : null}
            {roster.canDelete ? (
              <Popconfirm
                title="Xóa lịch trực này?"
                description="Xóa cả các ô đã xếp của tháng; lập lại được."
                okText="Xóa"
                okButtonProps={{ danger: true }}
                cancelText="Không"
                onConfirm={() => remove.mutate()}
              >
                <Button danger icon={<DeleteOutlined />} loading={remove.isPending}>
                  Xóa lịch
                </Button>
              </Popconfirm>
            ) : null}
            {roster.canSubmit ? (
              <Popconfirm
                title="Gửi lịch trực cho Phòng KHTH?"
                description="Sau khi gửi, khoa không sửa được nữa (Phòng KHTH trả lại thì sửa tiếp)."
                okText="Gửi"
                cancelText="Không"
                onConfirm={() => submit.mutate()}
              >
                <Button type="primary" icon={<SendOutlined />} loading={submit.isPending}>
                  Gửi Phòng KHTH
                </Button>
              </Popconfirm>
            ) : null}
            {roster.canApprove ? (
              <Popconfirm
                title="Duyệt lịch trực này?"
                description="Lịch đã duyệt tự điền vào bảng chấm công (ô chưa ghi tay) và hiện ở lịch trực toàn viện."
                okText="Duyệt"
                cancelText="Không"
                disabled={roster.conflicts.length > 0}
                onConfirm={() => approve.mutate()}
              >
                <Button type="primary" icon={<CheckOutlined />} loading={approve.isPending} disabled={roster.conflicts.length > 0}>
                  Duyệt
                </Button>
              </Popconfirm>
            ) : null}
            {roster.canReturn ? (
              <Button danger icon={<RollbackOutlined />} onClick={() => setModal('return')}>
                {hospital ? 'Mở lại để sửa' : 'Trả lại khoa'}
              </Button>
            ) : null}
          </Space>
        </Space>
      </Card>
      {roster.status === 'Draft' && roster.returnReason ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`${hospital ? 'Phòng KHTH mở lại để sửa' : 'Phòng KHTH trả lại'}: ${roster.returnReason}`}
          description={roster.returnedByName ? `${roster.returnedByName}, ${formatDateTime(roster.returnedAtUtc)}` : undefined}
        />
      ) : null}
      {roster.conflicts.length > 0 ? (
        <Alert
          type="error"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Có ${roster.conflicts.length} ô trùng ngày với lịch trực khác đã duyệt (ô tô đỏ): Phòng KHTH chỉ duyệt được khi hết trùng.`}
          description={
            <>
              {roster.conflicts.slice(0, CONFLICTS_LISTED).map((c) => (
                <div key={`${c.userId}:${c.date}`}>
                  {c.fullName}, {dayjs(c.date).format('DD/MM')}: {c.code} trùng {c.otherCode} ở {c.otherRosterName}
                </div>
              ))}
              {roster.conflicts.length > CONFLICTS_LISTED ? <div>… và {roster.conflicts.length - CONFLICTS_LISTED} ô khác.</div> : null}
            </>
          }
        />
      ) : null}
      {roster.canEdit ? (
        <Card size="small" style={{ marginBottom: 12 }}>
          <Space wrap>
            <Typography.Text>Đã chọn {selected.size} ô.</Typography.Text>
            <DutyCodeSelect symbols={symbols} value={code} onChange={setCode} style={{ minWidth: 280 }} />
            <Button
              type="primary"
              disabled={selected.size === 0 || !code}
              loading={entries.isPending}
              onClick={() => entries.mutate(fillCells(roster, selected, code))}
            >
              Ghi ký hiệu
            </Button>
            <Button disabled={selected.size === 0} onClick={() => entries.mutate(fillCells(roster, selected, null))}>
              Xóa ô
            </Button>
            <Button type="link" disabled={selected.size === 0} onClick={() => setSelected(new Set())}>
              Bỏ chọn
            </Button>
          </Space>
          <Space wrap style={{ marginTop: 8 }}>
            <Input
              aria-label="Mẫu ca xoay vòng"
              placeholder="Ví dụ: N, Đ, B1"
              style={{ width: 200 }}
              value={pattern}
              onChange={(event) => setPattern(event.target.value)}
            />
            <Checkbox checked={stagger} onChange={(event) => setStagger(event.target.checked)}>
              Người sau lệch một ngày
            </Checkbox>
            <Button
              disabled={selected.size === 0 || parsed === null || unknown.length > 0}
              loading={entries.isPending}
              onClick={() => parsed && entries.mutate(rotationCells(roster, selected, parsed, stagger))}
            >
              Điền xoay vòng
            </Button>
            {unknown.length > 0 ? (
              <Typography.Text type="danger">Không có ký hiệu trực, nghỉ bù: {[...new Set(unknown)].join(', ')}</Typography.Text>
            ) : null}
          </Space>
          <Typography.Paragraph type="secondary" style={{ margin: '8px 0 0' }}>
            Bấm ô để chọn; giữ Shift rồi bấm ô khác để chọn cả vùng; giữ Ctrl (máy Mac: Cmd) rồi bấm để chọn thêm hoặc bỏ từng ô. Ký hiệu
            trực tự đổi theo ngày như bảng chấm công (T ghi vào thứ Bảy, Chủ nhật thành T1, ngày lễ thành T2). Điền xoay vòng: gõ mẫu ca (dấu
            - là ngày trống), mỗi người bắt đầu mẫu từ ô chọn đầu tiên của mình; chọn “Người sau lệch một ngày” để ngày nào cũng đủ các ca.
          </Typography.Paragraph>
        </Card>
      ) : null}
      <Card size="small" style={{ marginBottom: 12 }}>
        {roster.rows.length === 0 ? (
          <Typography.Paragraph type="secondary">
            Lịch chưa có người.{' '}
            {roster.canEdit ? (hospital ? 'Bấm “Thêm người” để thêm từng người.' : 'Bấm “Cập nhật nhân viên của khoa” hoặc “Thêm người”.') : null}
          </Typography.Paragraph>
        ) : (
          <DutyGrid
            roster={roster}
            symbols={symbols}
            meId={user?.id}
            editable={roster.canEdit}
            selected={selected}
            onCellClick={click}
            onMove={move}
            onRemove={removeMember}
          />
        )}
        {roster.canEdit ? (
          <Space wrap style={{ marginTop: 12 }}>
            {hospital ? null : (
              <Button icon={<SyncOutlined />} loading={members.isPending} onClick={() => members.mutate(() => dutyApi.refreshMembers(roster.id))}>
                Cập nhật nhân viên của khoa
              </Button>
            )}
            <Button icon={<UserAddOutlined />} onClick={() => setModal('add')}>
              Thêm người
            </Button>
          </Space>
        ) : null}
        <Collapse
          ghost
          size="small"
          style={{ marginTop: 8 }}
          items={[
            {
              key: 'legend',
              label: 'Ký hiệu lịch trực',
              children: (
                <Space wrap size={[8, 4]}>
                  {usable.map((s) => (
                    <Tag key={s.id}>
                      <strong>{s.code}</strong> {s.name}
                    </Tag>
                  ))}
                </Space>
              ),
            },
          ]}
        />
      </Card>
      {modal === 'add' ? <AddDutyMemberModal roster={roster} onClose={() => setModal(null)} /> : null}
      {modal === 'return' ? <ReturnRosterModal roster={roster} onClose={() => setModal(null)} /> : null}
      {modal === 'rename' ? <HospitalRosterModal month={roster} roster={roster} onClose={() => setModal(null)} /> : null}
    </>
  )
}
