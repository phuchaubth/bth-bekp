import { CheckOutlined, FileExcelOutlined, PlusOutlined, SendOutlined, SyncOutlined, UserAddOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Collapse, Empty, Popconfirm, Select, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import {
  ATTENDANCE_OWN_REQUEST_HINT,
  ATTENDANCE_PART_LABELS,
  attendanceApi,
  attendanceKeys,
  formatPeriodMonth,
  useAttendanceCorrections,
  useAttendanceSettings,
  useAttendanceSheet,
  useAttendanceSheets,
  useAttendanceSymbols,
  type AttendanceCorrection,
  type AttendanceMarkInput,
  type AttendanceRow,
  type AttendanceSheet,
} from '../../api/attendance'
import { accountDepartments } from '../../api/auth'
import { ApiError } from '../../api/http'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { saveBlob } from '../../utils/download'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { activeSymbols, cellKey, currentPeriodMonth, monthParam, parseMonth, symbolNames, useAttendanceSaved } from './attendanceHelpers'
import { AttendanceGrid } from './AttendanceGrid'
import { AddMemberModal, CorrectionDecisionModal, ReturnSheetModal } from './AttendanceModals'
import { MonthPicker, SheetStatusTag, SymbolSelect } from './AttendanceParts'

/**
 * Bảng chấm công của khoa/phòng theo tháng (quyết định 81a): người chấm công tạo bảng (nhân viên có khoa/phòng chính là khoa này), ghi ô
 * (chọn nhiều ô rồi ghi một ký hiệu; ký hiệu trực tự đổi biến thể theo ngày), sắp xếp, thêm bớt nhân viên, duyệt đề nghị sửa công, gửi
 * Phòng TCCB; Phòng TCCB xem mọi khoa, duyệt hoặc trả lại. Ngày nghỉ phép đã duyệt là P và khóa.
 */
export function AttendanceSheetPage() {
  const [params, setParams] = useSearchParams()
  const { user, hasPermission } = useAuth()
  const settings = useAttendanceSettings()
  const period = parseMonth(params.get('thang')) ?? (settings.data ? currentPeriodMonth(settings.data.periodStartDay) : null)
  const list = useAttendanceSheets(period?.year ?? 0, period?.month ?? 0, period !== null)
  const items = list.data?.items ?? []
  const mine = accountDepartments(user).map((d) => d.id)
  // Mặc định khoa/phòng chính của tài khoản (đứng đầu danh sách khoa của tài khoản), rồi khoa khác của tài khoản, rồi khoa đầu danh sách.
  const departmentId =
    params.get('khoa') ?? mine.find((id) => items.some((i) => i.departmentId === id)) ?? items[0]?.departmentId ?? null
  const sheet = useAttendanceSheet(period ? departmentId : null, period?.year ?? 0, period?.month ?? 0)
  const symbols = useAttendanceSymbols()
  const keeps = hasPermission(Permissions.AttendanceDepartment) && departmentId !== null && mine.includes(departmentId)
  const notCreated = sheet.error instanceof ApiError && sheet.error.status === 404
  const saved = useAttendanceSaved()
  const queryClient = useQueryClient()
  const { message } = App.useApp()

  const setParam = (key: string, value: string) => {
    const next = new URLSearchParams(params)
    next.set(key, value)
    setParams(next, { replace: true })
  }

  /** Lưu bảng nhận về từ máy chủ rồi tải lại các danh sách liên quan. */
  const keep = (result: AttendanceSheet) => {
    queryClient.setQueryData(attendanceKeys.sheet(result.departmentId, result.year, result.month), result)
    saved()
  }
  const onError = (error: unknown) => void message.error(errorMessageWithDetails(error))

  const create = useMutation({
    mutationFn: () => attendanceApi.createSheet(departmentId!, period!.year, period!.month),
    onSuccess: (result) => {
      keep(result)
      void message.success('Đã tạo bảng chấm công của tháng.')
    },
    onError,
  })
  const exportSheet = useMutation({
    mutationFn: () => attendanceApi.exportSheet(departmentId!, period!.year, period!.month),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError,
  })

  return (
    <>
      <PageHeader
        title="Bảng chấm công"
        extra={
          <Space wrap>
            {period ? <MonthPicker value={period} onChange={(value) => setParam('thang', monthParam(value))} /> : null}
            <Select
              aria-label="Khoa/phòng"
              style={{ minWidth: 240 }}
              showSearch
              optionFilterProp="label"
              loading={list.isLoading}
              value={departmentId ?? undefined}
              placeholder="Chọn khoa/phòng"
              onChange={(value: string) => setParam('khoa', value)}
              options={items.map((i) => ({ value: i.departmentId, label: i.departmentName }))}
            />
            <Button
              icon={<FileExcelOutlined />}
              disabled={!sheet.data}
              loading={exportSheet.isPending}
              onClick={() => exportSheet.mutate()}
            >
              Xuất Excel
            </Button>
          </Space>
        }
      />
      {list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} style={{ marginBottom: 16 }} /> : null}
      {sheet.isError && !notCreated ? <Alert type="error" showIcon title={errorMessage(sheet.error)} style={{ marginBottom: 16 }} /> : null}
      {notCreated && period ? (
        <Card>
          <Empty description={`Khoa/phòng chưa tạo bảng chấm công tháng ${formatPeriodMonth(period.year, period.month)}.`}>
            {keeps ? (
              <Button type="primary" icon={<PlusOutlined />} loading={create.isPending} onClick={() => create.mutate()}>
                Tạo bảng chấm công
              </Button>
            ) : null}
          </Empty>
        </Card>
      ) : null}
      {sheet.data ? (
        <SheetView key={`${sheet.data.id}`} sheet={sheet.data} symbols={symbols.data} keeps={keeps} onSaved={keep} onError={onError} />
      ) : null}
    </>
  )
}

function SheetView({
  sheet,
  symbols,
  keeps,
  onSaved,
  onError,
}: {
  sheet: AttendanceSheet
  symbols: ReturnType<typeof useAttendanceSymbols>['data']
  keeps: boolean
  onSaved: (sheet: AttendanceSheet) => void
  onError: (error: unknown) => void
}) {
  const { user, hasPermission } = useAuth()
  const { message } = App.useApp()
  const names = symbolNames(symbols)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [anchor, setAnchor] = useState<{ row: number; cell: number } | null>(null)
  const [code, setCode] = useState<string | null>(null)
  const [adding, setAdding] = useState(false)
  const [returning, setReturning] = useState(false)
  const [deciding, setDeciding] = useState<{ correction: AttendanceCorrection; approve: boolean } | null>(null)
  const seesCorrections = hasPermission(Permissions.AttendanceDepartment) || hasPermission(Permissions.AttendanceManage)
  const corrections = useAttendanceCorrections('Pending', seesCorrections)
  const pending = (corrections.data ?? []).filter((c) => c.departmentId === sheet.departmentId)

  const done = (text: string) => (result: AttendanceSheet) => {
    onSaved(result)
    void message.success(text)
  }
  const marks = useMutation({
    mutationFn: (cells: AttendanceMarkInput[]) => attendanceApi.setMarks(sheet.id, cells),
    onSuccess: (result) => {
      setSelected(new Set())
      onSaved(result)
    },
    onError,
  })
  const members = useMutation({
    mutationFn: (action: () => Promise<AttendanceSheet>) => action(),
    onSuccess: onSaved,
    onError,
  })
  const submit = useMutation({ mutationFn: () => attendanceApi.submit(sheet.id), onSuccess: done('Đã gửi bảng chấm công cho Phòng TCCB.'), onError })
  const approve = useMutation({ mutationFn: () => attendanceApi.approve(sheet.id), onSuccess: done('Đã duyệt bảng chấm công.'), onError })

  const toggle = (rowIndex: number, index: number, extend: boolean) => {
    const next = new Set(extend ? selected : [])
    if (extend && anchor) {
      // Giữ Shift: chọn cả vùng từ ô bấm trước đến ô này (bỏ qua ô khóa).
      for (let r = Math.min(anchor.row, rowIndex); r <= Math.max(anchor.row, rowIndex); r++) {
        const row = sheet.rows[r]
        for (let c = Math.min(anchor.cell, index); c <= Math.max(anchor.cell, index); c++) {
          if (!row.cells[c].locked) {
            next.add(cellKey(row.userId, c))
          }
        }
      }
    } else {
      const key = cellKey(sheet.rows[rowIndex].userId, index)
      if (selected.has(key) && selected.size === 1) {
        next.delete(key)
      } else {
        next.add(key)
      }
      setAnchor({ row: rowIndex, cell: index })
    }
    setSelected(next)
  }

  const write = (value: string | null, clear = false) =>
    marks.mutate(
      [...selected].map((key) => {
        const [userId, index] = key.split(':')
        const position = Number(index)
        return {
          userId,
          date: sheet.days[Math.floor(position / 2)].date,
          half: position % 2 === 0 ? 'Morning' : 'Afternoon',
          code: value,
          clear,
        }
      }),
    )

  const move = (rowIndex: number, offset: -1 | 1) => {
    const ids = sheet.rows.map((r) => r.userId)
    ;[ids[rowIndex], ids[rowIndex + offset]] = [ids[rowIndex + offset], ids[rowIndex]]
    members.mutate(() => attendanceApi.reorderMembers(sheet.id, ids))
  }
  const remove = (row: AttendanceRow) => members.mutate(() => attendanceApi.removeMember(sheet.id, row.userId))

  const correctionColumns: TableColumnsType<AttendanceCorrection> = [
    { title: 'Nhân viên', dataIndex: 'requestedByName', width: 180 },
    { title: 'Ngày', width: 100, render: (_, c) => formatDate(c.date) },
    { title: 'Buổi', width: 100, render: (_, c) => ATTENDANCE_PART_LABELS[c.part] },
    {
      title: 'Hiện tại → đề nghị',
      width: 140,
      render: (_, c) => (
        <>
          {c.currentCodes} → <strong>{c.requestedCode}</strong>
        </>
      ),
    },
    { title: 'Lý do', dataIndex: 'reason', width: 240 },
    { title: 'Gửi lúc', width: 140, render: (_, c) => formatDateTime(c.createdAtUtc) },
    {
      title: '',
      width: 190,
      render: (_, c) =>
        c.canDecide ? (
          <Space size={4}>
            <Button size="small" type="primary" onClick={() => setDeciding({ correction: c, approve: true })}>
              Duyệt
            </Button>
            <Button size="small" danger onClick={() => setDeciding({ correction: c, approve: false })}>
              Không duyệt
            </Button>
          </Space>
        ) : c.userId === user?.id ? (
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {ATTENDANCE_OWN_REQUEST_HINT}
          </Typography.Text>
        ) : null,
    },
  ]

  return (
    <>
      <Card size="small" style={{ marginBottom: 12 }}>
        <Space wrap size={[16, 8]} style={{ width: '100%', justifyContent: 'space-between' }}>
          <Space wrap size={[16, 4]}>
            <Typography.Text strong>{sheet.departmentName}</Typography.Text>
            <span>
              Tháng {formatPeriodMonth(sheet.year, sheet.month)}: {formatDate(sheet.fromDate)} – {formatDate(sheet.toDate)}
            </span>
            <SheetStatusTag status={sheet.status} />
            {sheet.submittedAtUtc && sheet.status !== 'Draft' ? (
              <Typography.Text type="secondary">
                Gửi: {sheet.submittedByName}, {formatDateTime(sheet.submittedAtUtc)}
              </Typography.Text>
            ) : null}
            {sheet.approvedAtUtc && sheet.status === 'Approved' ? (
              <Typography.Text type="secondary">
                Duyệt: {sheet.approvedByName}, {formatDateTime(sheet.approvedAtUtc)}
              </Typography.Text>
            ) : null}
          </Space>
          <Space wrap>
            {sheet.canSubmit ? (
              <Popconfirm
                title="Gửi bảng chấm công cho Phòng TCCB?"
                description="Sau khi gửi, khoa không sửa được nữa (Phòng TCCB trả lại thì sửa tiếp)."
                okText="Gửi"
                cancelText="Không"
                onConfirm={() => submit.mutate()}
              >
                <Button type="primary" icon={<SendOutlined />} loading={submit.isPending}>
                  Gửi Phòng TCCB
                </Button>
              </Popconfirm>
            ) : null}
            {sheet.canApprove ? (
              <Popconfirm title="Duyệt bảng chấm công này?" okText="Duyệt" cancelText="Không" onConfirm={() => approve.mutate()}>
                <Button type="primary" icon={<CheckOutlined />} loading={approve.isPending}>
                  Duyệt
                </Button>
              </Popconfirm>
            ) : null}
            {sheet.canReturn ? (
              <Button danger onClick={() => setReturning(true)}>
                Trả lại khoa
              </Button>
            ) : null}
          </Space>
        </Space>
      </Card>
      {sheet.status === 'Draft' && sheet.returnReason ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Phòng TCCB trả lại: ${sheet.returnReason}`}
          description={sheet.returnedByName ? `${sheet.returnedByName}, ${formatDateTime(sheet.returnedAtUtc)}` : undefined}
        />
      ) : null}
      {sheet.canEdit ? (
        <Card size="small" style={{ marginBottom: 12 }}>
          <Space wrap>
            <Typography.Text>Đã chọn {selected.size} ô.</Typography.Text>
            <SymbolSelect symbols={symbols} value={code} onChange={setCode} ariaLabel="Ký hiệu ghi vào ô đã chọn" style={{ minWidth: 300 }} />
            <Button type="primary" disabled={selected.size === 0 || !code} loading={marks.isPending} onClick={() => write(code)}>
              Ghi ký hiệu
            </Button>
            <Button disabled={selected.size === 0} onClick={() => write(null)}>
              Để trống
            </Button>
            <Button disabled={selected.size === 0} onClick={() => write(null, true)}>
              Về mặc định
            </Button>
            <Button type="link" disabled={selected.size === 0} onClick={() => setSelected(new Set())}>
              Bỏ chọn
            </Button>
          </Space>
          <Typography.Paragraph type="secondary" style={{ margin: '8px 0 0' }}>
            Bấm ô để chọn, giữ Shift rồi bấm ô khác để chọn cả vùng. Ký hiệu trực tự đổi theo ngày (T ghi vào thứ Bảy, Chủ nhật thành T1, ngày
            lễ thành T2). “Về mặc định” bỏ ô đã ghi (ngày thường X, ngày lễ L, cuối tuần trống). Ô có ổ khóa là ngày nghỉ phép đã duyệt.
          </Typography.Paragraph>
        </Card>
      ) : null}
      <Card size="small" style={{ marginBottom: 12 }}>
        <AttendanceGrid
          sheet={sheet}
          names={names}
          editable={sheet.canEdit}
          selected={selected}
          onCellClick={toggle}
          onMove={move}
          onRemove={remove}
        />
        {sheet.canEdit ? (
          <Space wrap style={{ marginTop: 12 }}>
            <Button icon={<SyncOutlined />} loading={members.isPending} onClick={() => members.mutate(() => attendanceApi.refreshMembers(sheet.id))}>
              Cập nhật nhân viên của khoa
            </Button>
            <Button icon={<UserAddOutlined />} onClick={() => setAdding(true)}>
              Thêm nhân viên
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
              label: 'Bảng ký hiệu',
              children: (
                <Space wrap size={[8, 4]}>
                  {activeSymbols(symbols).map((s) => (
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
      {seesCorrections ? (
        <Card size="small" title={`Đề nghị sửa công chờ duyệt (${pending.length})`}>
          {keeps || pending.length === 0 ? null : (
            <Typography.Paragraph type="secondary">Người chấm công của khoa duyệt đề nghị (ghi vào bảng khi bảng còn ở khoa).</Typography.Paragraph>
          )}
          <Table
            rowKey="id"
            size="small"
            columns={correctionColumns}
            dataSource={pending}
            pagination={false}
            scroll={{ x: 1000 }}
            locale={{ emptyText: 'Không có đề nghị sửa công chờ duyệt.' }}
          />
        </Card>
      ) : null}
      {adding ? <AddMemberModal sheetId={sheet.id} memberIds={sheet.rows.map((r) => r.userId)} onClose={() => setAdding(false)} /> : null}
      {returning ? <ReturnSheetModal sheetId={sheet.id} onClose={() => setReturning(false)} /> : null}
      {deciding ? <CorrectionDecisionModal correction={deciding.correction} approve={deciding.approve} onClose={() => setDeciding(null)} /> : null}
    </>
  )
}
