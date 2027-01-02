import { Select, Tabs, Typography } from 'antd'
import dayjs from 'dayjs'
import { useSearchParams } from 'react-router'
import { useDepreciationPeriods, useDepreciationRegulations } from '../../api/equipmentDepreciation'
import { PageHeader } from '../../components/PageHeader'
import { DepreciationAlertsTab } from './DepreciationAlertsTab'
import { DepreciationBalancesTab } from './DepreciationBalancesTab'
import type { DepreciationTab } from './depreciationHelpers'
import { DepreciationRegulationsTab } from './DepreciationRegulationsTab'
import { DepreciationYearTab } from './DepreciationYearTab'
import { useEquipmentAccess } from './equipmentAccess'

const TABS: DepreciationTab[] = ['nam', 'so-du', 'canh-bao', 'quy-dinh']

/**
 * Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91), theo địa chỉ: <c>nam</c> (năm tài chính), <c>tab</c> (so-du,
 * canh-bao, quy-dinh), <c>bo</c> (bộ quy định đang mở). Phòng TCKT nhập số dư, tính và chốt hao mòn từng năm, quản lý bộ quy định; phòng
 * quản lý thiết bị và lãnh đạo xem và xuất file.
 */
export function DepreciationPage() {
  const [params, setParams] = useSearchParams()
  const access = useEquipmentAccess()
  const regulations = useDepreciationRegulations()
  const periods = useDepreciationPeriods()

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
  const thisYear = dayjs().year()
  const requestedYear = Number(params.get('nam'))
  const year = Number.isInteger(requestedYear) && requestedYear >= 1950 && requestedYear <= thisYear ? requestedYear : thisYear
  // Các năm chọn được: từ năm áp dụng đầu tiên của bộ quy định (hoặc kỳ đã tính sớm nhất) đến năm nay.
  const firstYear = Math.min(
    year,
    thisYear,
    ...(regulations.data ?? []).map((r) => r.appliesFromYear),
    ...(periods.data ?? []).map((p) => p.year),
  )
  const status = new Map((periods.data ?? []).map((p) => [p.year, p.status]))
  const yearOptions = Array.from({ length: thisYear - firstYear + 1 }, (_, i) => thisYear - i).map((y) => ({
    value: y,
    label: `Năm ${y}${status.get(y) === 'Closed' ? ' (đã chốt)' : status.get(y) === 'Draft' ? ' (đã tính)' : ''}`,
  }))
  const requested = params.get('tab') as DepreciationTab | null
  const tab: DepreciationTab = requested && TABS.includes(requested) ? requested : 'nam'

  return (
    <>
      <PageHeader
        title="Hao mòn tài sản cố định"
        extra={
          tab === 'nam' ? (
            <Select
              aria-label="Năm tài chính"
              style={{ width: 190 }}
              options={yearOptions}
              value={year}
              onChange={(value) => update({ nam: value === thisYear ? null : String(value) })}
            />
          ) : null
        }
      />
      <Typography.Paragraph type="secondary">
        {access.finance
          ? 'Phòng TCKT nhập nguyên giá và số dư đầu kỳ, gắn loại tài sản, mỗi năm bấm Tính hao mòn, xem lại rồi Chốt.'
          : 'Phòng TCKT nhập số liệu, tính và chốt hao mòn; phòng quản lý thiết bị và lãnh đạo xem và xuất file.'}
      </Typography.Paragraph>
      <Tabs
        activeKey={tab}
        destroyOnHidden
        onChange={(key) => update({ tab: key === 'nam' ? null : key })}
        items={[
          { key: 'nam', label: 'Hao mòn năm', children: <DepreciationYearTab key={year} year={year} /> },
          { key: 'so-du', label: 'Nguyên giá, số dư đầu kỳ', children: <DepreciationBalancesTab canManage={access.finance} /> },
          { key: 'canh-bao', label: 'Hết hao mòn, sắp hết thời gian sử dụng', children: <DepreciationAlertsTab /> },
          {
            key: 'quy-dinh',
            label: 'Bộ quy định',
            children: <DepreciationRegulationsTab canManage={access.finance} selectedId={params.get('bo')} onSelect={(id) => update({ bo: id })} />,
          },
        ]}
      />
    </>
  )
}
