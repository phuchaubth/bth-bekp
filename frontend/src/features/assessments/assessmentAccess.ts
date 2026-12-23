import { Permissions } from '../../auth/permissions'

/** Phiếu nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137). */
export const ASSESSMENT_LIST_PATH = '/nhan-dinh-ngoai-tru'
export const ASSESSMENT_CREATE_PATH = `${ASSESSMENT_LIST_PATH}/lap-phieu`
export const assessmentDetailPath = (id: string) => `${ASSESSMENT_LIST_PATH}/${id}`

/** Điều dưỡng lập, ký (quyền lập gồm cả xem); bác sĩ, trưởng khoa xem và in. */
export const ASSESSMENT_PERMISSIONS = [Permissions.AssessmentsRecord, Permissions.AssessmentsRead] as const
