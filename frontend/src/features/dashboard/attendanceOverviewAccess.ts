import { LEAVE_PERMISSIONS } from '../../app/navigation'
import { Permissions } from '../../auth/permissions'

/** Quyền của từng số liệu chấm công, nghỉ phép trên trang Tổng quan (quyết định 143). */
export const PRESENCE_PERMISSIONS = [Permissions.AttendanceDepartment, Permissions.AttendanceManage, Permissions.AttendanceOverview] as const
export const DUTY_PERMISSIONS = [Permissions.AttendanceSelf, Permissions.DutyPlan, Permissions.DutyApprove] as const
export const LEAVE_APPROVAL_PERMISSIONS = LEAVE_PERMISSIONS.filter((p) => p !== Permissions.LeaveRequest)
export const OVERTIME_APPROVAL_PERMISSIONS = [Permissions.OvertimeApprove, Permissions.OvertimeDirector] as const
