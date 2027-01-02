import type { FormInstance } from 'antd'
import { ApiError } from '../../api/http'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { errorMessage } from '../../utils/formErrors'

/** Mọi quyền của phân hệ trang thiết bị (quyết định 70; Phòng TCKT: quyết định 91): có một trong các quyền là mở được phân hệ. */
export const EQUIPMENT_PERMISSIONS = [
  Permissions.EquipmentReport,
  Permissions.EquipmentApprove,
  Permissions.EquipmentRepair,
  Permissions.EquipmentManage,
  Permissions.EquipmentDirector,
  Permissions.EquipmentFinance,
] as const

/** Kiểm kê, kế hoạch: Phòng CNTT, kỹ thuật viên, lãnh đạo (khoa không tham gia trên phần mềm). */
export const EQUIPMENT_STAFF_PERMISSIONS = [Permissions.EquipmentRepair, Permissions.EquipmentManage, Permissions.EquipmentDirector] as const

/** Hao mòn tài sản cố định (quyết định 91): Phòng TCKT thao tác; phòng quản lý thiết bị và lãnh đạo chỉ xem. */
export const DEPRECIATION_PERMISSIONS = [Permissions.EquipmentFinance, Permissions.EquipmentManage, Permissions.EquipmentDirector] as const

export interface EquipmentAccess {
  /** Phòng CNTT: lập, sửa hồ sơ, danh mục, tham số, in tem. */
  manage: boolean
  /** Kỹ thuật viên CNTT. */
  repair: boolean
  /** Lãnh đạo. */
  director: boolean
  /** Phòng TCKT: nguyên giá, hao mòn. */
  finance: boolean
  /** Xem được số liệu hao mòn (Phòng TCKT, phòng quản lý thiết bị, lãnh đạo). */
  depreciation: boolean
  /** Xem mọi khoa và kho Phòng CNTT (như máy chủ: Phòng CNTT, kỹ thuật viên, lãnh đạo, người có quyền xem toàn viện). */
  seesAll: boolean
}

export function useEquipmentAccess(): EquipmentAccess {
  const { hasPermission } = useAuth()
  const manage = hasPermission(Permissions.EquipmentManage)
  const repair = hasPermission(Permissions.EquipmentRepair)
  const director = hasPermission(Permissions.EquipmentDirector)
  const finance = hasPermission(Permissions.EquipmentFinance)
  const any = EQUIPMENT_PERMISSIONS.some((p) => hasPermission(p))
  return {
    manage,
    repair,
    director,
    finance,
    depreciation: finance || manage || director,
    seesAll: manage || repair || director || finance || (any && hasPermission(Permissions.ScopeAllDepartments)),
  }
}

/**
 * Gắn lỗi từng trường máy chủ trả vào các ô đang hiện trên form (kể cả ô còn trống); trả về các lỗi không có ô tương ứng để hiện
 * thành thông báo chung, không lỗi nào bị mất.
 */
export function applyFieldErrors(form: FormInstance, error: unknown): string[] {
  if (!(error instanceof ApiError) || !error.fieldErrors) {
    return [errorMessage(error)]
  }
  const names = new Set(Object.keys((form.getFieldsValue() as Record<string, unknown> | undefined) ?? {}))
  const fields: { name: string; errors: string[] }[] = []
  const unmapped: string[] = []
  for (const [name, errors] of Object.entries(error.fieldErrors)) {
    if (names.has(name)) {
      fields.push({ name, errors })
    } else {
      unmapped.push(...errors)
    }
  }
  form.setFields(fields)
  return unmapped
}

const NUMBER_TOKEN = /\{STT:(\d+)\}/g

/** Xem trước mã tự sinh theo mẫu (như máy chủ): {LOAI}, {KHOA}, {NAM}, {NAM2}, {STT:n}. */
export function previewAssetCode(pattern: string, typeCode: string, departmentToken: string, year: number, number: number): string {
  return pattern
    .replace(NUMBER_TOKEN, (_, width: string) => String(number).padStart(Number(width), '0'))
    .replaceAll('{LOAI}', typeCode)
    .replaceAll('{KHOA}', departmentToken)
    .replaceAll('{NAM2}', String(year % 100).padStart(2, '0'))
    .replaceAll('{NAM}', String(year).padStart(4, '0'))
}
