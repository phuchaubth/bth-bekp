import { EditOutlined, FileExcelOutlined, FilePdfOutlined, LockOutlined, ReloadOutlined, UnlockOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Descriptions, Empty, Flex, Popconfirm, Segmented, Space, Spin, Table, Tag, Tooltip, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { ATTENDANCE_SHEET_STATUS_LABELS, formatPeriodMonth } from '../../api/attendance'
import {
  BONUS_PAGES,
  BONUS_PAGE_LABELS,
  BONUS_STATUS_COLORS,
  BONUS_STATUS_LABELS,
  bonusApi,
  formatBonusDays,
  formatBonusRate,
  useBonusMonth,
  type BonusDepartmentState,
  type BonusExportFormat,
  type BonusPageCode,
  type BonusRow,
  type BonusSheetPage,
} from '../../api/bonus'
import { saveBlob } from '../../utils/download'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import type { PeriodMonth } from '../attendance/attendanceHelpers'
import { useBonusSaved } from './bonusHelpers'
import { BonusRowModal, BonusUnlockModal } from './BonusModals'

const departmentList = (departments: BonusDepartmentState[]) =>
  departments.map((d) => `${d.departmentName} (${d.status ? ATTENDANCE_SHEET_STATUS_LABELS[d.status].toLocaleLowerCase('vi') : 'chưa tạo bảng'})`).join('; ')

/**
 * Bảng thu nhập tăng thêm của tháng: lập từ bảng chấm công đã duyệt (lập lại giữ chỗ đã sửa tay), sửa từng dòng, chốt, mở chốt (ghi lý
 * do), xuất Excel (trang TH1, TH2), in PDF có chỗ ký. Ban Giám đốc chỉ xem và xuất file.
 */
export function BonusMonthTab({ month }: { month: PeriodMonth }) {
  const query = useBonusMonth(month.year, month.month)
  const saved = useBonusSaved()
  const { message } = App.useApp()
  const [page, setPage] = useState<BonusPageCode>('Th1')
  const [editing, setEditing] = useState<BonusRow | null>(null)
  const [unlocking, setUnlocking] = useState(false)
  const label = formatPeriodMonth(month.year, month.month)
  const build = useMutation({
    mutationFn: () => bonusApi.build(month.year, month.month),
    onSuccess: () => {
      saved()
      void message.success(`Đã lập bảng thu nhập tăng thêm tháng ${label}.`)
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const lock = useMutation({
    mutationFn: () => bonusApi.lock(month.year, month.month),
    onSuccess: () => {
      saved()
      void message.success(`Đã chốt bảng thu nhập tăng thêm tháng ${label}.`)
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const download = useMutation({
    mutationFn: (format: BonusExportFormat) => bonusApi.exportFile(month.year, month.month, format),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (e) => void message.error(errorMessage(e)),
  })

  const data = query.data
  if (!data) {
    return query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />
  }
  const sheet = data.sheet
  const locked = sheet?.status === 'Locked'
  const canEdit = data.canManage && sheet !== null && !locked
  const pending = data.pending.length > 0
  const changed = data.changed.length > 0
  const current = sheet?.pages.find((p) => p.page === page) ?? null

  return (
    <>
      {query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} style={{ marginBottom: 12 }} /> : null}
      <Typography.Paragraph type="secondary">
        <Space wrap size={[4, 4]}>
          <span>
            Kỳ chấm công tháng {label}: từ {formatDate(data.fromDate)} đến {formatDate(data.toDate)}. Bảng thu nhập tăng thêm:
          </span>
          {sheet ? <Tag color={BONUS_STATUS_COLORS[sheet.status]}>{BONUS_STATUS_LABELS[sheet.status]}</Tag> : <Tag>Chưa lập</Tag>}
          {sheet ? (
            <span>
              Lập gần nhất: {sheet.builtByName ?? '—'}, {formatDateTime(sheet.builtAtUtc)}.
            </span>
          ) : null}
          {sheet && locked ? (
            <span>
              Chốt: {sheet.lockedByName ?? '—'}, {formatDateTime(sheet.lockedAtUtc)}.
            </span>
          ) : null}
        </Space>
      </Typography.Paragraph>
      {sheet && !locked && sheet.unlockReason ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Bảng đã được mở chốt (${sheet.unlockedByName ?? '—'}, ${formatDateTime(sheet.unlockedAtUtc)}). Lý do: ${sheet.unlockReason}`}
        />
      ) : null}
      {pending ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`Còn ${data.pending.length} khoa/phòng chưa có bảng chấm công được Phòng TCCB duyệt: chưa lập, chưa chốt được.`}
          description={departmentList(data.pending)}
        />
      ) : null}
      {changed ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={
            locked
              ? `Bảng chấm công của ${data.changed.length} khoa/phòng được duyệt sau lần lập gần nhất: mở chốt, bấm Lập lại rồi chốt lại.`
              : `Bảng chấm công của ${data.changed.length} khoa/phòng được duyệt sau lần lập gần nhất: bấm Lập lại rồi mới chốt được.`
          }
          description={data.changed.map((d) => d.departmentName).join('; ')}
        />
      ) : null}
      <Flex gap={8} wrap align="center" style={{ marginBottom: 12 }}>
        {data.canManage && !sheet ? (
          <Button type="primary" icon={<ReloadOutlined />} disabled={pending} loading={build.isPending} onClick={() => build.mutate()}>
            Lập bảng
          </Button>
        ) : null}
        {canEdit ? (
          <Popconfirm
            title={`Lập lại bảng tháng ${label}?`}
            description="Lấy lại từ bảng chấm công đã duyệt và hồ sơ hiện tại; mức hưởng, số ngày, ghi chú đã sửa tay được giữ."
            okText="Lập lại"
            cancelText="Không"
            disabled={pending}
            onConfirm={() => build.mutate()}
          >
            <Button icon={<ReloadOutlined />} disabled={pending} loading={build.isPending}>
              Lập lại
            </Button>
          </Popconfirm>
        ) : null}
        {canEdit ? (
          <Popconfirm
            title={`Chốt bảng tháng ${label}?`}
            description="Chốt rồi không sửa, không lập lại được (muốn sửa phải mở chốt, ghi lý do)."
            okText="Chốt"
            cancelText="Không"
            disabled={pending || changed}
            onConfirm={() => lock.mutate()}
          >
            <Button type="primary" icon={<LockOutlined />} disabled={pending || changed} loading={lock.isPending}>
              Chốt bảng
            </Button>
          </Popconfirm>
        ) : null}
        {data.canManage && locked ? (
          <Button icon={<UnlockOutlined />} onClick={() => setUnlocking(true)}>
            Mở chốt
          </Button>
        ) : null}
        {sheet ? (
          <>
            <Button
              icon={<FileExcelOutlined />}
              loading={download.isPending && download.variables === 'xlsx'}
              onClick={() => download.mutate('xlsx')}
            >
              Xuất Excel
            </Button>
            <Button icon={<FilePdfOutlined />} loading={download.isPending && download.variables === 'pdf'} onClick={() => download.mutate('pdf')}>
              In PDF
            </Button>
            {locked ? null : <Typography.Text type="secondary">File xuất khi chưa chốt có ghi rõ "bản chưa chốt".</Typography.Text>}
          </>
        ) : null}
      </Flex>
      {sheet ? (
        <>
          <Segmented<BonusPageCode>
            aria-label="Trang của bảng"
            value={page}
            onChange={setPage}
            style={{ marginBottom: 12 }}
            options={BONUS_PAGES.map((p) => ({
              value: p,
              label: `${BONUS_PAGE_LABELS[p]} (${sheet.pages.find((x) => x.page === p)?.summary.people ?? 0} người)`,
            }))}
          />
          {current && current.groups.length > 0 ? (
            <PageView page={current} canEdit={canEdit} loading={query.isFetching} onEdit={setEditing} />
          ) : (
            <Empty description={`Trang ${BONUS_PAGE_LABELS[page]} chưa có ai.`} />
          )}
        </>
      ) : (
        <Empty
          description={
            data.canManage
              ? 'Tháng này chưa lập bảng thu nhập tăng thêm. Duyệt xong bảng chấm công của mọi khoa/phòng rồi bấm Lập bảng.'
              : 'Phòng TCCB chưa lập bảng thu nhập tăng thêm của tháng này.'
          }
        />
      )}
      {editing ? <BonusRowModal month={month} row={editing} onClose={() => setEditing(null)} /> : null}
      {unlocking ? <BonusUnlockModal month={month} onClose={() => setUnlocking(false)} /> : null}
    </>
  )
}

/** Một trang (TH1 hoặc TH2): từng nhóm một bảng, số thứ tự đếm lại từ 1 theo nhóm; cuối trang là các dòng tổng hợp. */
function PageView({
  page,
  canEdit,
  loading,
  onEdit,
}: {
  page: BonusSheetPage
  canEdit: boolean
  loading: boolean
  onEdit: (row: BonusRow) => void
}) {
  const columns: TableColumnsType<BonusRow> = [
    { title: 'STT', dataIndex: 'number', width: 60, align: 'right' },
    { title: 'Họ và tên', dataIndex: 'fullName', width: 220 },
    { title: 'Khoa/phòng', width: 220, render: (_, r) => r.departmentName ?? '—' },
    { title: 'Mã TCKT', width: 110, render: (_, r) => r.financeCode ?? <Typography.Text type="warning">Chưa có</Typography.Text> },
    {
      title: 'Mức hưởng',
      width: 120,
      align: 'right',
      render: (_, r) => (
        <Edited changed={r.rate !== r.autoRate} hint={`Tự tính ${formatBonusRate(r.autoRate)}. Lý do: ${r.rateNote ?? '—'}`}>
          {formatBonusRate(r.rate)}
        </Edited>
      ),
    },
    {
      title: 'Số ngày không tính',
      width: 150,
      align: 'right',
      render: (_, r) => (
        <Edited
          changed={r.excludedDays !== r.autoExcludedDays}
          hint={`Tự tính ${formatBonusDays(r.autoExcludedDays)} ngày. Lý do: ${r.excludedReason ?? '—'}`}
        >
          {r.excludedDays === 0 ? '—' : formatBonusDays(r.excludedDays)}
        </Edited>
      ),
    },
    {
      title: 'Ghi chú',
      render: (_, r) => (
        <Edited changed={r.noteEdited} hint={`Phần mềm tự ghi: ${r.autoNote ?? '(không có)'}`}>
          {r.note ?? ''}
        </Edited>
      ),
    },
    ...(canEdit
      ? [
          {
            title: '',
            width: 90,
            fixed: 'right' as const,
            render: (_: unknown, r: BonusRow) => (
              <Button size="small" icon={<EditOutlined />} aria-label={`Sửa dòng ${r.fullName}`} onClick={() => onEdit(r)}>
                Sửa
              </Button>
            ),
          },
        ]
      : []),
  ]
  const s = page.summary
  return (
    <>
      {page.groups.map((group) => (
        <section key={group.groupId ?? group.groupName} aria-label={group.groupName} style={{ marginBottom: 16 }}>
          <Typography.Title level={5} style={{ marginBottom: 8 }}>
            {group.groupName} ({group.rows.length} người)
          </Typography.Title>
          <Table rowKey="id" size="small" columns={columns} dataSource={group.rows} loading={loading} pagination={false} scroll={{ x: 1000 }} />
        </section>
      ))}
      <Descriptions
        size="small"
        bordered
        column={{ xs: 1, sm: 2, lg: 3 }}
        title={`Tổng hợp trang ${BONUS_PAGE_LABELS[page.page]}`}
        items={[
          { key: 'people', label: 'Tổng số người', children: <strong>{s.people}</strong> },
          ...s.rates.map((r) => ({ key: `rate-${r.rate}`, label: `Hưởng mức ${formatBonusRate(r.rate)}`, children: `${r.people} người` })),
          { key: 'excluded-people', label: 'Có ngày không tính', children: `${s.peopleWithExcludedDays} người` },
          { key: 'excluded-days', label: 'Tổng số ngày không tính', children: formatBonusDays(s.excludedDays) },
          { key: 'hired', label: 'Mới vào làm trong kỳ', children: `${s.hired} người` },
          { key: 'left', label: 'Nghỉ việc trong kỳ', children: `${s.left} người` },
        ]}
      />
    </>
  )
}

/** Giá trị Phòng TCCB đã sửa tay: có thẻ "đã sửa", rê chuột xem số tự tính và lý do. */
function Edited({ changed, hint, children }: { changed: boolean; hint: string; children: React.ReactNode }) {
  return changed ? (
    <Tooltip title={hint}>
      <span>
        {children} <Tag color="blue">đã sửa</Tag>
      </span>
    </Tooltip>
  ) : (
    <>{children}</>
  )
}
