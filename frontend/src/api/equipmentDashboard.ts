import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { AssetStatus, EquipmentGroup, RepairCount } from './equipment'
import type { InspectionListItem, InspectionSummary } from './equipmentInspections'
import { apiRequest } from './http'

/** Số phiếu sửa chữa báo và hoàn thành trong một tháng (`month` dạng yyyy-MM, giờ Việt Nam). */
export interface DashboardMonth {
  month: string
  reported: number
  completed: number
}

/**
 * Dashboard trang thiết bị (quyết định 75), theo phạm vi khoa của người xem, lọc nhóm CNTT, y tế hoặc HCQT: thiết bị (không tính đã thanh
 * lý) theo trạng thái, nhóm, loại, khoa (khóa "kho" là kho thiết bị); nguyên giá; sắp hết bảo hành, quá tuổi thọ; kiểm định cần xử
 * lý; phiếu sửa chữa đang mở, quá hạn, chờ nghiệm thu, 12 tháng gần nhất; bảo trì chưa làm, quá hạn.
 */
export interface EquipmentDashboard {
  group: EquipmentGroup | null
  assets: number
  totalCost: number
  /** Khóa là trạng thái tài sản, theo thứ tự đang sử dụng, trong kho, hỏng, đang sửa chữa, chờ thanh lý. */
  byStatus: (RepairCount & { key: AssetStatus })[]
  /** Rỗng khi đã lọc một nhóm. */
  byGroup: (RepairCount & { key: EquipmentGroup })[]
  /** Khóa là mã loại thiết bị; nhiều nhất trước, tối đa 10 dòng. */
  byType: RepairCount[]
  /** Khóa là mã khoa hoặc "kho"; nhiều nhất trước, tối đa 10 dòng. */
  byDepartment: RepairCount[]
  warrantyExpiringSoon: number
  warrantyWarnDays: number
  overLifespan: number
  inspections: InspectionSummary
  /** Tối đa 8 lịch quá hạn, không đạt, sắp đến hạn; hạn sớm nhất trước. */
  inspectionAttention: InspectionListItem[]
  repairsOpen: number
  repairsOverdue: number
  repairsAwaitingAcceptance: number
  /** 12 tháng, tháng này cuối cùng. */
  repairsByMonth: DashboardMonth[]
  maintenanceOpen: number
  maintenanceOverdue: number
}

export const equipmentDashboardApi = {
  get: (group: EquipmentGroup | undefined, signal?: AbortSignal) =>
    apiRequest<EquipmentDashboard>(`/api/v1/equipment/dashboard${group ? `?group=${group}` : ''}`, { signal }),
}

/** Cùng tiền tố "equipment": đổi dữ liệu thiết bị (tải lại cả phân hệ) thì dashboard cũng tải lại. */
export const equipmentDashboardKeys = {
  all: ['equipment', 'dashboard'] as const,
  group: (group?: EquipmentGroup) => ['equipment', 'dashboard', group ?? 'all'] as const,
}

export function useEquipmentDashboard(group?: EquipmentGroup) {
  return useQuery({
    queryKey: equipmentDashboardKeys.group(group),
    queryFn: ({ signal }) => equipmentDashboardApi.get(group, signal),
    placeholderData: keepPreviousData,
  })
}
