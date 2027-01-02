import type { AssessmentKind } from '../../api/outpatientAssessments'
import { Permissions } from '../../auth/permissions'

/** Phiếu nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137), của bác sĩ (quyết định 165). */
export const ASSESSMENT_LIST_PATH = '/nhan-dinh-ngoai-tru'
export const ASSESSMENT_CREATE_PATH = `${ASSESSMENT_LIST_PATH}/lap-phieu`
/** Trang Xuất PDF mở sẵn ở loại phiếu nhận định (quyết định 142). */
export const ASSESSMENT_EXPORT_PATH = '/xuat-pdf?loai=nhan-dinh'
export const assessmentDetailPath = (id: string) => `${ASSESSMENT_LIST_PATH}/${id}`

/** Trang lập phiếu mở sẵn loại phiếu (và người bệnh). */
const DOCTOR_KIND = 'bac-si'
export const assessmentCreatePath = (kind: AssessmentKind, patientId?: string) => {
  const params = new URLSearchParams()
  if (kind === 'Doctor') params.set('loai', DOCTOR_KIND)
  if (patientId) params.set('patientId', patientId)
  const query = params.toString()
  return query ? `${ASSESSMENT_CREATE_PATH}?${query}` : ASSESSMENT_CREATE_PATH
}

/** Loại phiếu lập trên trang: theo địa chỉ trang, nhưng tài khoản chỉ lập được một loại thì luôn là loại đó (máy chủ kiểm tra lại). */
export const createKindOf = (params: URLSearchParams, canNurse: boolean, canDoctor: boolean): AssessmentKind =>
  canDoctor && (!canNurse || params.get('loai') === DOCTOR_KIND) ? 'Doctor' : 'Nurse'

/** Điều dưỡng, bác sĩ lập và ký phiếu của mình (quyền lập gồm cả xem); trưởng khoa xem và in. */
export const ASSESSMENT_RECORD_PERMISSIONS = [Permissions.AssessmentsRecord, Permissions.AssessmentsRecordDoctor] as const
export const ASSESSMENT_PERMISSIONS = [...ASSESSMENT_RECORD_PERMISSIONS, Permissions.AssessmentsRead] as const
