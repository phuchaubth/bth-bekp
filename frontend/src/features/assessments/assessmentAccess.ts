import { Permissions } from '../../auth/permissions'

/** Phiếu nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137). */
export const ASSESSMENT_LIST_PATH = '/nhan-dinh-ngoai-tru'
export const ASSESSMENT_CREATE_PATH = `${ASSESSMENT_LIST_PATH}/lap-phieu`
/** Trang Xuất PDF mở sẵn ở loại phiếu nhận định (quyết định 142). */
export const ASSESSMENT_EXPORT_PATH = '/xuat-pdf?loai=nhan-dinh'
export const assessmentDetailPath = (id: string) => `${ASSESSMENT_LIST_PATH}/${id}`

/** Điều dưỡng lập, ký (quyền lập gồm cả xem); bác sĩ, trưởng khoa xem và in. */
export const ASSESSMENT_PERMISSIONS = [Permissions.AssessmentsRecord, Permissions.AssessmentsRead] as const
