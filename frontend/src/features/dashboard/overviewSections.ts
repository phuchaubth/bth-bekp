import type { ComponentType } from 'react'
import { DOCUMENT_PERMISSIONS, LEAVE_PERMISSIONS, MEETING_PARTICIPANT_PERMISSIONS, type NavFeature } from '../../app/navigation'
import { Permissions } from '../../auth/permissions'
import { ASSESSMENT_LIST_PATH, ASSESSMENT_PERMISSIONS } from '../assessments/assessmentAccess'
import { INPATIENT_FORMS_PATH, OUTPATIENT_FORMS_PATH } from '../consents/formPaths'
import { EMR_FILING_PATH } from '../emr/emrAccess'
import { EQUIPMENT_PERMISSIONS } from '../equipment/equipmentAccess'
import { SAMPLE_HOSPITAL_PERMISSIONS, SAMPLE_LIST_PATH } from '../samples/sampleAccess'
import { SIGNING_TIME_PATH, SIGNING_TIME_PERMISSIONS } from '../signingTimes/signingTimeAccess'
import { DUTY_PERMISSIONS, OVERTIME_APPROVAL_PERMISSIONS, PRESENCE_PERMISSIONS } from './attendanceOverviewAccess'
import {
  AssessmentFigures,
  AttendanceFigures,
  ConsentFigures,
  CriticalFigures,
  DocumentFigures,
  EmrFigures,
  EquipmentFigures,
  InpatientFormFigures,
  MeetingFigures,
  NursingFigures,
  QcFigures,
  SampleFigures,
  SigningTimeFigures,
} from './moduleFigures'

/**
 * Các chức năng có số liệu trên trang Tổng quan (quyết định 143), theo thứ tự menu.
 *
 * Thêm chức năng mới: viết một component số liệu ở moduleFigures.tsx rồi thêm một dòng vào `OVERVIEW_SECTIONS`. Tên và biểu
 * tượng lấy từ nhóm menu, hoặc từ mục trong nhóm. Tài khoản không có quyền thì component không được dựng nên không có yêu cầu nào gửi tới máy chủ; máy chủ vẫn
 * tự kiểm tra quyền và phạm vi khoa như ở trang của chức năng.
 */
export interface OverviewSection {
  /** Khóa nhóm (hoặc mục) ở app/navigation.tsx. */
  navPath: string
  /** Quyền xem số liệu: có một trong các quyền. */
  permission: string | readonly string[]
  /** Chỉ có thẻ khi máy chủ đã có tính năng này (như mục menu). */
  feature?: NavFeature
  /** Trang mở từ thẻ, theo thứ tự ưu tiên: lấy trang đầu tiên tài khoản mở được. */
  links: readonly string[]
  Figures: ComponentType
}

export const OVERVIEW_SECTIONS: readonly OverviewSection[] = [
  { navPath: OUTPATIENT_FORMS_PATH, permission: Permissions.ConsentsRead, links: [OUTPATIENT_FORMS_PATH], Figures: ConsentFigures },
  // Quyết định 202: giấy cam kết nhập viện có thẻ riêng, thẻ trên không đếm loại giấy này.
  {
    navPath: INPATIENT_FORMS_PATH,
    permission: Permissions.ConsentsRead,
    feature: 'inpatientForms',
    links: [INPATIENT_FORMS_PATH],
    Figures: InpatientFormFigures,
  },
  { navPath: ASSESSMENT_LIST_PATH, permission: ASSESSMENT_PERMISSIONS, links: [ASSESSMENT_LIST_PATH], Figures: AssessmentFigures },
  { navPath: SIGNING_TIME_PATH, permission: SIGNING_TIME_PERMISSIONS, links: [SIGNING_TIME_PATH], Figures: SigningTimeFigures },
  // Quyết định 206: phiếu ký hôm nay đã lên HIS chưa.
  { navPath: EMR_FILING_PATH, permission: Permissions.EmrSend, feature: 'emrFiling', links: [EMR_FILING_PATH], Figures: EmrFigures },
  { navPath: '/gui-mau-cls', permission: SAMPLE_HOSPITAL_PERMISSIONS, links: [SAMPLE_LIST_PATH], Figures: SampleFigures },
  {
    navPath: '/dieu-duong',
    permission: [Permissions.NursingReportsRead, Permissions.NursingReportsSubmit],
    links: ['/dieu-duong/dashboard', '/dieu-duong/bao-cao-khoa'],
    Figures: NursingFigures,
  },
  {
    navPath: '/noi-kiem',
    permission: [Permissions.QcRecord, Permissions.QcReview, Permissions.QcMonitor],
    links: ['/noi-kiem/dashboard'],
    Figures: QcFigures,
  },
  {
    navPath: '/ket-qua-nguy-cap',
    permission: [Permissions.CriticalRecord, Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.CriticalMonitor],
    links: ['/ket-qua-nguy-cap/dashboard'],
    Figures: CriticalFigures,
  },
  { navPath: '/thiet-bi', permission: EQUIPMENT_PERMISSIONS, links: ['/thiet-bi/dashboard'], Figures: EquipmentFigures },
  {
    navPath: '/cham-cong',
    permission: [...PRESENCE_PERMISSIONS, ...DUTY_PERMISSIONS, ...LEAVE_PERMISSIONS, ...OVERTIME_APPROVAL_PERMISSIONS],
    links: [
      '/cham-cong/theo-doi-diem-danh',
      '/nghi-phep/duyet',
      '/cham-cong/lam-them-gio',
      '/cham-cong/cua-toi',
      '/cham-cong/lich-truc',
      '/nghi-phep/don-cua-toi',
    ],
    Figures: AttendanceFigures,
  },
  { navPath: '/phong-hop', permission: MEETING_PARTICIPANT_PERMISSIONS, links: ['/phong-hop/cua-toi'], Figures: MeetingFigures },
  { navPath: '/trinh-ky', permission: DOCUMENT_PERMISSIONS, links: ['/trinh-ky'], Figures: DocumentFigures },
]
