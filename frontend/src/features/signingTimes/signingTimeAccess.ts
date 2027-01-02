import { Permissions } from '../../auth/permissions'

/** Trang duyệt thời gian ký (quyết định 176): Trưởng khoa duyệt trước, Phòng KHTH duyệt sau. */
export const SIGNING_TIME_PATH = '/duyet-thoi-gian-ky'
export const SIGNING_TIME_PERMISSIONS = [Permissions.SigningTimeApproveDepartment, Permissions.SigningTimeApprovePlanning] as const
