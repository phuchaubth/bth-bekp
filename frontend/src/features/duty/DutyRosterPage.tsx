import { PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Badge, Button, Card, Empty, Select, Space, Spin, Tabs } from 'antd'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { useAttendanceSymbols, type AttendanceSymbol } from '../../api/attendance'
import { accountDepartments } from '../../api/auth'
import { dutyApi, useDutyCounts, useDutyRoster, useDutyRosters, type DutyRosterList, type DutyRosterListItem } from '../../api/duty'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { monthParam, parseMonth } from '../attendance/attendanceHelpers'
import { formatMonth, thisMonth, useDutySaved, type DutyMonth } from './dutyHelpers'
import { DutyHospitalTab } from './DutyHospitalTab'
import { HospitalRosterModal, SwapCreateModal } from './DutyModals'
import { DutyMyTab } from './DutyMyTab'
import { DutyMonthPicker } from './DutyParts'
import { DutyRosterView } from './DutyRosterView'
import { DutySwapsTab } from './DutySwapsTab'

type DutyTab = 'lich' | 'cua-toi' | 'doi-truc' | 'toan-vien'

/**
 * Lịch trực (quyết định 81c), tháng dương lịch, theo địa chỉ: <c>thang</c> (YYYY-MM), <c>tab</c> (lich, cua-toi, doi-truc, toan-vien),
 * <c>khoa</c> (khoa/phòng đang xem), <c>lich</c> (mở thẳng một lịch: lịch toàn viện, lịch có tôi).
 */
export function DutyRosterPage() {
  const [params, setParams] = useSearchParams()
  const { hasPermission } = useAuth()
  const month = parseMonth(params.get('thang')) ?? thisMonth()
  const approver = hasPermission(Permissions.DutyApprove)
  const requested = params.get('tab')
  const tab: DutyTab = requested === 'cua-toi' || requested === 'doi-truc' || (requested === 'toan-vien' && approver) ? requested : 'lich'
  const counts = useDutyCounts(true).data
  const symbols = useAttendanceSymbols()
  const [swapFor, setSwapFor] = useState<{ rosterId: string | null } | null>(null)
  const [creatingHospital, setCreatingHospital] = useState(false)

  const update = (changes: Record<string, string | null>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value === null) {
        next.delete(key)
      } else {
        next.set(key, value)
      }
    }
    setParams(next, { replace: true })
  }
  const openRoster = (rosterId: string) => update({ tab: null, lich: rosterId })
  const swapsWaiting = (counts?.swapsToAnswer ?? 0) + (counts?.swapsToApprove ?? 0)

  return (
    <>
      <PageHeader title="Lịch trực" extra={<DutyMonthPicker value={month} onChange={(value) => update({ thang: monthParam(value), lich: null })} />} />
      <Tabs
        activeKey={tab}
        destroyOnHidden
        onChange={(key) => update({ tab: key === 'lich' ? null : key })}
        items={[
          {
            key: 'lich',
            label: 'Lịch trực',
            children: (
              <RosterTab
                month={month}
                symbols={symbols.data}
                params={params}
                update={update}
                onRequestSwap={(rosterId) => setSwapFor({ rosterId })}
                onCreateHospital={() => setCreatingHospital(true)}
              />
            ),
          },
          {
            key: 'cua-toi',
            label: 'Lịch của tôi',
            children: <DutyMyTab month={month} symbols={symbols.data} onOpen={openRoster} onRequestSwap={() => setSwapFor({ rosterId: null })} />,
          },
          {
            key: 'doi-truc',
            label: (
              <Badge count={swapsWaiting} size="small" offset={[8, -2]}>
                Đổi trực
              </Badge>
            ),
            children: <DutySwapsTab month={month} onCreate={() => setSwapFor({ rosterId: null })} />,
          },
          ...(approver
            ? [
                {
                  key: 'toan-vien',
                  label: (
                    <Badge count={counts?.rostersToApprove ?? 0} size="small" offset={[8, -2]}>
                      Toàn viện
                    </Badge>
                  ),
                  children: (
                    <DutyHospitalTab
                      month={month}
                      onOpen={(item) =>
                        item.kind === 'Department' && item.departmentId
                          ? update({ tab: null, khoa: item.departmentId, lich: null })
                          : item.rosterId && openRoster(item.rosterId)
                      }
                      onCreateHospital={() => setCreatingHospital(true)}
                    />
                  ),
                },
              ]
            : []),
        ]}
      />
      {swapFor ? <SwapCreateModal month={month} rosterId={swapFor.rosterId} onClose={() => setSwapFor(null)} /> : null}
      {creatingHospital ? (
        <HospitalRosterModal month={month} onClose={() => setCreatingHospital(false)} onCreated={(roster) => openRoster(roster.id)} />
      ) : null}
    </>
  )
}

/** Lịch đang xem: lịch của một khoa/phòng (có thể chưa lập) hoặc một lịch theo mã (lịch toàn viện, lịch khoa khác có tôi). */
type Selection = { kind: 'department'; item: DutyRosterListItem } | { kind: 'roster'; rosterId: string } | null

function select(list: DutyRosterList, lich: string | null, khoa: string | null, mine: string[]): Selection {
  const departmentOf = (id: string | null) => list.departments.find((d) => d.departmentId === id)
  if (lich) {
    const department = list.departments.find((d) => d.rosterId === lich)
    return department ? { kind: 'department', item: department } : { kind: 'roster', rosterId: lich }
  }
  const chosen = departmentOf(khoa)
  if (chosen) {
    return { kind: 'department', item: chosen }
  }
  // Mặc định khoa/phòng chính của tài khoản (đứng đầu danh sách khoa của tài khoản), rồi khoa đầu danh sách, rồi lịch toàn viện đầu tiên.
  const fallback = mine.map(departmentOf).find((d) => d !== undefined) ?? list.departments[0]
  if (fallback) {
    return { kind: 'department', item: fallback }
  }
  return list.hospital[0]?.rosterId ? { kind: 'roster', rosterId: list.hospital[0].rosterId } : null
}

function RosterTab({
  month,
  symbols,
  params,
  update,
  onRequestSwap,
  onCreateHospital,
}: {
  month: DutyMonth
  symbols: AttendanceSymbol[] | undefined
  params: URLSearchParams
  update: (changes: Record<string, string | null>) => void
  onRequestSwap: (rosterId: string) => void
  onCreateHospital: () => void
}) {
  const { user, hasPermission } = useAuth()
  const list = useDutyRosters(month.year, month.month)
  const data = list.data && list.data.year === month.year && list.data.month === month.month ? list.data : undefined
  const mine = accountDepartments(user).map((d) => d.id)
  const selection = data ? select(data, params.get('lich'), params.get('khoa'), mine) : null
  const rosterId = selection?.kind === 'roster' ? selection.rosterId : (selection?.item.rosterId ?? null)
  const roster = useDutyRoster(rosterId)
  const saved = useDutySaved()
  const { message } = App.useApp()
  const create = useMutation({
    mutationFn: (departmentId: string) => dutyApi.createDepartment(departmentId, month.year, month.month),
    onSuccess: (result) => {
      saved({ roster: result })
      void message.success('Đã lập lịch trực của tháng: chọn ô rồi ghi ký hiệu.')
      update({ lich: result.id })
    },
    onError: (error) => void message.error(errorMessageWithDetails(error)),
  })

  if (!data) {
    return list.isError ? <Alert type="error" showIcon title={errorMessage(list.error)} /> : <Spin />
  }

  const shown = roster.data && roster.data.id === rosterId ? roster.data : undefined
  const value = selection?.kind === 'department' ? `d:${selection.item.departmentId}` : selection ? `r:${selection.rosterId}` : undefined
  const extra =
    selection?.kind === 'roster' && !data.hospital.some((h) => h.rosterId === selection.rosterId)
      ? [{ value: `r:${selection.rosterId}`, label: shown?.name ?? 'Lịch trực' }]
      : []
  const options = [
    ...(data.departments.length > 0
      ? [{ label: 'Khoa/phòng', options: data.departments.map((d) => ({ value: `d:${d.departmentId}`, label: d.name })) }]
      : []),
    ...(data.hospital.length > 0 || extra.length > 0
      ? [
          {
            label: 'Lịch trực toàn viện, lịch khác',
            options: [...data.hospital.map((h) => ({ value: `r:${h.rosterId}`, label: h.name })), ...extra],
          },
        ]
      : []),
  ]
  const item = selection?.kind === 'department' ? selection.item : null
  const planner = hasPermission(Permissions.DutyPlan)

  return (
    <>
      <Space wrap style={{ marginBottom: 12 }}>
        <Select
          aria-label="Lịch trực"
          style={{ minWidth: 280 }}
          showSearch
          optionFilterProp="label"
          placeholder="Chọn khoa/phòng hoặc lịch trực"
          value={value}
          options={options}
          onChange={(picked: string) =>
            picked.startsWith('d:') ? update({ khoa: picked.slice(2), lich: null }) : update({ lich: picked.slice(2) })
          }
        />
        {data.canCreateHospital ? (
          <Button icon={<PlusOutlined />} onClick={onCreateHospital}>
            Lập lịch toàn viện
          </Button>
        ) : null}
      </Space>
      {roster.isError ? <Alert type="error" showIcon title={errorMessage(roster.error)} style={{ marginBottom: 12 }} /> : null}
      {selection === null ? (
        <Card>
          <Empty description={`Chưa có lịch trực tháng ${formatMonth(month)}.`} />
        </Card>
      ) : null}
      {item && item.rosterId === null ? (
        <Card>
          <Empty
            description={
              item.canCreate || hasPermission(Permissions.DutyApprove) || (planner && mine.includes(item.departmentId ?? ''))
                ? `${item.name} chưa lập lịch trực tháng ${formatMonth(month)}.`
                : `Chưa có lịch trực đã duyệt của ${item.name} tháng ${formatMonth(month)}.`
            }
          >
            {item.canCreate && item.departmentId ? (
              <Button type="primary" icon={<PlusOutlined />} loading={create.isPending} onClick={() => create.mutate(item.departmentId!)}>
                Lập lịch trực
              </Button>
            ) : null}
          </Empty>
        </Card>
      ) : null}
      {rosterId && !shown && roster.isLoading ? <Spin /> : null}
      {shown ? (
        <DutyRosterView key={shown.id} roster={shown} symbols={symbols} onRequestSwap={onRequestSwap} onDeleted={() => update({ lich: null })} />
      ) : null}
    </>
  )
}
