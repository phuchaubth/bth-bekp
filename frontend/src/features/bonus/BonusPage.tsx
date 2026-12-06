import { Alert, Spin, Tabs, Typography } from 'antd'
import { useSearchParams } from 'react-router'
import { useBonusOptions } from '../../api/bonus'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { monthParam, parseMonth, type PeriodMonth } from '../attendance/attendanceHelpers'
import { MonthPicker } from '../attendance/AttendanceParts'
import { BonusGroupsTab } from './BonusGroupsTab'
import { BonusMonthTab } from './BonusMonthTab'
import { BonusStaffTab } from './BonusStaffTab'
import type { BonusTab } from './bonusHelpers'

/**
 * Thu nhập tăng thêm, trang TH1 và TH2 (quyết định 81e), theo địa chỉ: <c>thang</c> (kỳ chấm công YYYY-MM), <c>tab</c> (bang, nhan-vien,
 * nhom). Phòng TCCB lập bảng của tháng từ bảng chấm công đã duyệt, sửa, chốt, xuất Excel, in PDF; quản lý nhóm và phần thu nhập tăng
 * thêm của hồ sơ nhân viên. Ban Giám đốc chỉ xem và xuất file.
 */
export function BonusPage() {
  const [params, setParams] = useSearchParams()
  const options = useBonusOptions()
  const data = options.data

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
  const month: PeriodMonth | null = parseMonth(params.get('thang')) ?? (data ? { year: data.year, month: data.month } : null)
  const requested = params.get('tab')
  const tab: BonusTab = requested === 'nhan-vien' || requested === 'nhom' ? requested : 'bang'
  const header = (
    <PageHeader
      title="Thu nhập tăng thêm"
      extra={month && tab === 'bang' ? <MonthPicker value={month} onChange={(value) => update({ thang: monthParam(value) })} /> : null}
    />
  )
  if (!data || !month) {
    return (
      <>
        {header}
        {options.isError ? <Alert type="error" showIcon title={errorMessage(options.error)} /> : <Spin />}
      </>
    )
  }

  return (
    <>
      {header}
      <Typography.Paragraph type="secondary">
        {data.canManage
          ? 'Phòng TCCB lập bảng của tháng sau khi đã duyệt bảng chấm công của mọi khoa/phòng, xem lại mức hưởng và số ngày không tính, rồi chốt.'
          : 'Ban Giám đốc xem và xuất file; Phòng TCCB lập, sửa và chốt bảng.'}
      </Typography.Paragraph>
      <Tabs
        activeKey={tab}
        destroyOnHidden
        onChange={(key) => update({ tab: key === 'bang' ? null : key })}
        items={[
          { key: 'bang', label: 'Bảng tháng (TH1, TH2)', children: <BonusMonthTab month={month} /> },
          { key: 'nhan-vien', label: 'Nhân viên', children: <BonusStaffTab canManage={data.canManage} /> },
          { key: 'nhom', label: 'Nhóm', children: <BonusGroupsTab canManage={data.canManage} /> },
        ]}
      />
    </>
  )
}
