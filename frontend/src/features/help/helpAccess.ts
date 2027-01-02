import { DOCUMENT_PERMISSIONS, LEAVE_PERMISSIONS, MEETING_PARTICIPANT_PERMISSIONS, MEETING_PERMISSIONS, OVERTIME_PERMISSIONS } from '../../app/navigation'
import { Permissions as P, STAFF_ACCESS, hasAnyPermission } from '../../auth/permissions'
import { ASSESSMENT_PERMISSIONS } from '../assessments/assessmentAccess'
import { DEPRECIATION_PERMISSIONS, EQUIPMENT_PERMISSIONS, EQUIPMENT_STAFF_PERMISSIONS } from '../equipment/equipmentAccess'
import { SAMPLE_HOSPITAL_PERMISSIONS, SAMPLE_PERMISSIONS } from '../samples/sampleAccess'
import { INTRO_SECTION_ID, locate, type Guide, type GuideBlock, type GuideInline, type GuideSection } from './guideParser'

/**
 * Quyền đọc hướng dẫn (quyết định 122): trang Hỗ trợ chỉ hiện phần, mục hướng dẫn của tính năng tài khoản được cấp quyền. Cần một
 * trong các quyền của danh sách; `STAFF_ACCESS` là mọi nhân viên (như menu), `HOSPITAL_ACCOUNT_ACCESS` là mọi tài khoản của bệnh viện.
 * Quyền giống quyền mở trang trên menu: ai mở được trang nào thì đọc được mục hướng dẫn của trang đó (helpAccess.test.ts kiểm tra với
 * quyền của từng trang trong routes.tsx, kể cả trang không ghi quyền).
 */
export type HelpRule = readonly string[]

/**
 * "Quyền" giả của mọi tài khoản của bệnh viện: nhân viên, kể cả tài khoản chưa được gán vai trò công việc nào (chỉ có vai trò Truy cập
 * từ ngoài bệnh viện, vai trò chưa có quyền). Tài khoản này vẫn mở được trang Tổng quan, Tài khoản của tôi nên đọc được phần chung.
 * Không gồm tài khoản đơn vị gửi mẫu (người ngoài bệnh viện, quyết định 118): chỉ đọc phần Gửi mẫu cận lâm sàng.
 */
export const HOSPITAL_ACCOUNT_ACCESS = '@hospital-account'

const STAFF: HelpRule = [STAFF_ACCESS]
const HOSPITAL_ACCOUNT: HelpRule = [HOSPITAL_ACCOUNT_ACCESS]

/** Phần giới thiệu, mục lục: mọi tài khoản của bệnh viện. */
export const HELP_INTRO_ACCESS: HelpRule = HOSPITAL_ACCOUNT

/** Quyền đọc từng phần (số phần trong docs/huong-dan-su-dung.md). Phần mới chưa có ở đây thì không ai thấy (test bắt thêm). */
export const HELP_SECTION_ACCESS: Readonly<Record<string, HelpRule>> = {
  // Phần chung: đăng nhập, menu, Tổng quan, tài khoản, Hỗ trợ, cài lên điện thoại, thông báo, dùng từ ngoài bệnh viện.
  '1': HOSPITAL_ACCOUNT,
  '2': [P.PatientsRead, P.PatientsManage, P.PatientsDeactivate, P.ConsentsRead, P.ConsentsCreate, P.ConsentsSign],
  // Người bệnh ký trên điện thoại, tự làm phiếu tại kiosk: nhân viên lập phiếu, trình ký đọc để hướng dẫn người bệnh.
  '3': [P.ConsentsCreate, P.ConsentsSign],
  // Người lập phiếu bấm Lập phiếu thay thế được (mục 4.2).
  '4': [P.ConsentsRevoke, P.ConsentsCreate, P.ReportsRead, P.ExportsRun],
  '5': [P.TemplatesRead, P.TemplatesManage],
  '6': [P.ReportsRead, P.ExportsRun, P.EmrSend],
  '7': [P.AuditRead],
  '8': [P.UsersRead, P.UsersManage, P.RolesManage, P.DepartmentsManage, P.SettingsManage, P.SystemMaintenance, P.AnnouncementsManage, P.HisAccountsRead],
  '9': [P.NursingReportsSubmit, P.NursingReportsRead, P.NursingReportsManage],
  // Người được phân công kiểm thử là nhân viên bất kỳ (trang Kiểm thử của tôi mở cho mọi nhân viên).
  '10': STAFF,
  '11': [P.QcRecord, P.QcReview, P.QcManage, P.QcMonitor],
  '12': [P.CriticalRecord, P.CriticalReceive, P.CriticalTreat, P.CriticalMonitor, P.CriticalManage],
  '13': EQUIPMENT_PERMISSIONS,
  '14': LEAVE_PERMISSIONS,
  '15': [P.AttendanceSelf, P.AttendanceDepartment, P.AttendanceManage, P.AttendanceOverview, P.DutyPlan, P.DutyApprove, ...OVERTIME_PERMISSIONS],
  // Mọi nhân viên là người được mời họp (quyết định 95).
  '16': MEETING_PARTICIPANT_PERMISSIONS,
  '17': DOCUMENT_PERMISSIONS,
  // Quản trị người dùng tạo tài khoản cho đơn vị gửi mẫu (mục 8.1 dẫn tới mục 18.8).
  '18': [...SAMPLE_PERMISSIONS, P.UsersManage],
  // Câu hỏi thường gặp: chung cho mọi tính năng, nhiều câu trả lời vì sao không thấy một menu.
  // Phiếu nhận định ban đầu ngoại trú (quyết định 137): điều dưỡng lập, bác sĩ và trưởng khoa xem.
  '19': ASSESSMENT_PERMISSIONS,
  '20': HOSPITAL_ACCOUNT,
}

/**
 * Mục dành cho nhóm hẹp hơn cả phần (trang quản lý, danh mục, cấu hình, trang chỉ một nhóm vai trò mở được). Đọc mục cần quyền đọc
 * phần chứa mục và quyền của mục; mục không có ở đây thì ai đọc được phần cũng đọc được mục.
 */
export const HELP_TOPIC_ACCESS: Readonly<Record<string, HelpRule>> = {
  '2.1': [P.PatientsRead, P.PatientsManage, P.PatientsDeactivate],
  '2.2': [P.PatientsManage],
  '2.3': [P.PatientsRead, P.PatientsManage, P.PatientsDeactivate],
  '2.4': [P.ConsentsCreate],
  '2.5': [P.ConsentsCreate],
  '2.7': [P.ConsentsCreate],
  // Khung Chép thông tin nằm trên danh sách phiếu, trang này cần quyền xem phiếu (quyết định 198).
  '2.16': [P.ConsentsRead],
  // Giấy cam kết nhập viện nội trú (quyết định 202): người xem, người lập, như phiếu đăng ký khám bệnh.
  '2.17': [P.ConsentsRead, P.ConsentsCreate],
  '4.1': [P.ConsentsRevoke],
  '4.2': [P.ConsentsRevoke, P.ConsentsCreate],
  '4.3': [P.ReportsRead, P.ExportsRun],
  '5.3': [P.TemplatesManage],
  '5.4': [P.TemplatesManage],
  '5.5': [P.TemplatesManage],
  '5.6': [P.TemplatesManage],
  '5.7': [P.TemplatesManage],
  '5.8': [P.TemplatesManage],
  '6.1': [P.ReportsRead],
  '6.2': [P.ExportsRun],
  '6.3': [P.ExportsRun],
  '6.4': [P.ExportsRun],
  '6.5': [P.EmrSend],
  '8.1': [P.UsersRead, P.UsersManage],
  '8.2': [P.UsersManage],
  '8.3': [P.RolesManage],
  '8.4': [P.DepartmentsManage],
  '8.5': [P.SettingsManage],
  '8.7': [P.SystemMaintenance],
  '8.8': [P.SettingsManage],
  '8.9': [P.AnnouncementsManage],
  '8.10': [P.HisAccountsRead],
  '9.1': [P.NursingReportsSubmit],
  '9.2': [P.NursingReportsRead, P.NursingReportsManage],
  '9.3': [P.NursingReportsRead, P.NursingReportsManage],
  '9.4': [P.NursingReportsManage],
  '9.6': [P.NursingReportsRead, P.NursingReportsManage],
  '9.7': [P.NursingReportsSubmit, P.NursingReportsRead],
  '10.1': [P.TestingManage],
  '10.3': [P.TestingManage],
  '11.1': [P.QcManage],
  '11.2': [P.QcRecord, P.QcReview],
  '11.3': [P.QcRecord, P.QcReview],
  '11.4': [P.QcRecord, P.QcReview],
  '11.5': [P.QcRecord, P.QcReview],
  '11.6': [P.QcRecord, P.QcReview],
  '11.7': [P.QcRecord, P.QcReview],
  '11.8': [P.QcRecord, P.QcReview, P.QcMonitor],
  '12.1': [P.CriticalRecord, P.CriticalMonitor],
  '12.2': [P.CriticalRecord],
  '12.3': [P.CriticalReceive, P.CriticalTreat, P.CriticalMonitor],
  '12.6': [P.CriticalRecord],
  '12.10': [P.CriticalManage],
  '13.4': EQUIPMENT_STAFF_PERMISSIONS,
  '13.6': EQUIPMENT_STAFF_PERMISSIONS,
  '13.7': [P.EquipmentManage],
  '13.11': DEPRECIATION_PERMISSIONS,
  '14.1': [P.LeaveRequest],
  '14.3': [P.LeaveManage, P.LeaveDirector],
  '15.1': [P.AttendanceSelf],
  '15.2': [P.AttendanceDepartment, P.AttendanceManage],
  '15.3': [P.AttendanceManage],
  '15.4': [P.AttendanceManage],
  '15.5': [P.AttendanceSelf],
  '15.7': [P.AttendanceDepartment, P.AttendanceManage, P.AttendanceOverview],
  '15.8': [P.AttendanceManage],
  '15.9': [P.AttendanceSelf, P.DutyPlan, P.DutyApprove],
  // Mọi nhân viên xem làm thêm giờ của mình (thẻ Làm thêm giờ của tôi ở trang Công của tôi).
  '15.10': [P.AttendanceSelf, ...OVERTIME_PERMISSIONS],
  '15.11': [P.AttendanceManage, P.AttendanceOverview],
  // Người tổ chức, thư ký (mọi nhân viên, quyết định 95) sửa, mời thêm như khi tạo (mục 16.3 dẫn tới mục này).
  '16.2': MEETING_PARTICIPANT_PERMISSIONS,
  '16.4': MEETING_PERMISSIONS,
  '16.5': [P.MeetingsManage],
  '16.6': [P.MeetingsManage],
  '17.5': [P.DocumentsIssue],
  // Quản trị người dùng chỉ đọc phần đầu (ai làm gì) và mục 18.8 (tạo tài khoản cho đơn vị), không đọc mục của tính năng gửi mẫu.
  '18.1': SAMPLE_PERMISSIONS,
  // Đơn vị gửi mẫu lập phiếu; bộ phận nhận mẫu (quản lý danh mục đơn vị gửi mẫu, hạn nhận mẫu) đọc để giải đáp cho đơn vị.
  '18.2': [P.SamplesRegister, P.SamplesManage],
  '18.3': SAMPLE_PERMISSIONS,
  '18.4': SAMPLE_PERMISSIONS,
  '18.5': SAMPLE_PERMISSIONS,
  '18.6': SAMPLE_HOSPITAL_PERMISSIONS,
  '18.7': [P.SamplesReceive, P.SamplesManage],
  '18.8': [...SAMPLE_HOSPITAL_PERMISSIONS, P.UsersManage],
}

type Can = (rule: HelpRule | undefined) => boolean

/** Bỏ các mục (tiêu đề cấp 3 có số) không được đọc cùng nội dung của mục, tới tiêu đề cấp 3 hoặc cấp 2 kế tiếp. */
function withoutHiddenTopics(blocks: GuideBlock[], can: Can): GuideBlock[] {
  const kept: GuideBlock[] = []
  let hiding = false
  for (const block of blocks) {
    if (block.kind === 'heading' && block.level <= 3) {
      const rule = block.level === 3 && block.number ? HELP_TOPIC_ACCESS[block.number] : undefined
      hiding = rule !== undefined && !can(rule)
    }
    if (!hiding) {
      kept.push(block)
    }
  }
  return kept
}

type Resolves = (anchor: string) => boolean

/** Liên kết tới phần, mục không được đọc thành chữ thường (không bấm được). */
function unlinkInlines(inlines: GuideInline[], resolves: Resolves): GuideInline[] {
  return inlines.map((inline) => {
    switch (inline.kind) {
      case 'strong':
      case 'em':
        return { ...inline, children: unlinkInlines(inline.children, resolves) }
      case 'link':
        return {
          ...inline,
          target: inline.target.kind === 'section' && !resolves(inline.target.anchor) ? { kind: 'none' } : inline.target,
          children: unlinkInlines(inline.children, resolves),
        }
      default:
        return inline
    }
  })
}

/** Mục danh sách mở đầu bằng liên kết tới phần, mục không được đọc (dòng của mục lục ở phần giới thiệu). */
function leadsToHidden(item: GuideBlock[], resolves: Resolves): boolean {
  const first = item[0]
  const lead = first?.kind === 'paragraph' ? first.inlines.find((inline) => inline.kind !== 'text' || inline.text.trim() !== '') : undefined
  return lead?.kind === 'link' && lead.target.kind === 'section' && !resolves(lead.target.anchor)
}

function relinkBlocks(blocks: GuideBlock[], resolves: Resolves, pruneToc: boolean): GuideBlock[] {
  return blocks.map((block): GuideBlock => {
    switch (block.kind) {
      case 'heading':
      case 'paragraph':
        return { ...block, inlines: unlinkInlines(block.inlines, resolves) }
      case 'list': {
        const items = block.items.map((item, index) => ({ item, number: (block.numbers?.[index] ?? block.start + index) }))
        // Mục lục ở phần giới thiệu: bỏ dòng của phần không được đọc, các dòng còn lại giữ đúng số phần.
        const kept = pruneToc ? items.filter(({ item }) => !leadsToHidden(item, resolves)) : items
        return {
          ...block,
          items: kept.map(({ item }) => relinkBlocks(item, resolves, false)),
          ...(block.ordered && kept.length !== items.length ? { numbers: kept.map(({ number }) => number) } : {}),
        }
      }
      case 'table':
        return {
          ...block,
          header: block.header.map((cell) => unlinkInlines(cell, resolves)),
          rows: block.rows.map((row) => row.map((cell) => unlinkInlines(cell, resolves))),
        }
      case 'quote':
        return { ...block, blocks: relinkBlocks(block.blocks, resolves, false) }
      default:
        return block
    }
  })
}

/**
 * Hướng dẫn tài khoản được đọc (quyết định 122): chỉ các phần, mục của tính năng được cấp quyền. Mục lục, tìm kiếm, nút sang phần
 * trước/sau và địa chỉ `?muc=` dùng hướng dẫn này nên không mở được phần, mục khác; liên kết tới phần, mục không được đọc thành chữ
 * thường; mục lục ở phần giới thiệu bỏ dòng của phần không được đọc. Ảnh vẫn là file tĩnh đi kèm giao diện: hướng dẫn không có dữ
 * liệu thật (ảnh chụp dữ liệu giả lập) và đã công khai cùng mã nguồn, nên lọc ở giao diện là đủ.
 */
export function permittedGuide(guide: Guide, hasPermission: (permission: string) => boolean): Guide {
  const hospitalAccount = hasPermission(STAFF_ACCESS) || !hasPermission(P.SamplesRegister)
  const has = (permission: string) => (permission === HOSPITAL_ACCOUNT_ACCESS ? hospitalAccount : hasPermission(permission))
  const can: Can = (rule) => rule !== undefined && hasAnyPermission(rule, has)
  const sections: GuideSection[] = guide.sections
    .filter((section) => can(section.id === INTRO_SECTION_ID ? HELP_INTRO_ACCESS : section.number ? HELP_SECTION_ACCESS[section.number] : undefined))
    .map((section) => ({ ...section, blocks: withoutHiddenTopics(section.blocks, can) }))
  const kept = new Set(sections.flatMap((section) => section.blocks.flatMap((block) => (block.kind === 'heading' ? [block.id] : []))))
  const filtered: Guide = {
    ...guide,
    sections,
    headings: guide.headings.filter((heading) => kept.has(heading.id)),
    anchors: Object.fromEntries(Object.entries(guide.anchors).filter(([, id]) => kept.has(id))),
  }
  const resolves: Resolves = (anchor) => locate(filtered, anchor) !== null
  return {
    ...filtered,
    sections: sections.map((section) => ({ ...section, blocks: relinkBlocks(section.blocks, resolves, section.id === INTRO_SECTION_ID) })),
  }
}
