import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ATTENDANCE_DEVICE_HEADER } from './attendance'
import { apiGetFile, apiRequest } from './http'

/**
 * Phòng họp (quyết định 85a): mọi nhân viên tạo cuộc họp, đặt phòng (Phòng HCQT duyệt), mời từng người, cả khoa/phòng, nhóm đặt sẵn
 * hoặc vai trò; người được mời trả lời tham dự, vắng (ghi lý do) hoặc đề nghị cử người dự thay (chủ trì hoặc thư ký duyệt); họp mở
 * ai cũng đăng ký được; họp định kỳ lặp theo tuần, tháng; họp kín ẩn tên với người không có tên trong cuộc họp. Thông báo trong phần
 * mềm: số việc cần chú ý trên menu và dải nhắc ở trang Tổng quan. Điểm danh họp (quyết định 85b): mã QR của cuộc họp trên màn hình
 * phòng họp hoặc máy chiếu (đổi mỗi 30 giây, quét bằng điện thoại đã đăng ký trong mạng bệnh viện), mã cá nhân thư ký quét, thư ký
 * điểm danh trên danh sách; mở 15 phút trước giờ họp, đến sau giờ họp quá số phút cho phép là đi trễ. Sau họp (quyết định 85c):
 * thư ký chốt điểm danh (người chưa điểm danh thành vắng), mở lại phải ghi lý do; in, xuất danh sách dự họp; thư ký ghi biên bản, kết
 * luận, đính kèm file, chủ trì duyệt (người có tên chỉ xem bản đã duyệt); giao việc có hạn cho người trong hoặc ngoài cuộc họp, người
 * nhận ghi tiến độ, báo xong, người giao xác nhận hoặc trả lại.
 */
export type MeetingKind = 'Invited' | 'Open'
export type MeetingStatus = 'Scheduled' | 'Cancelled'
export type MeetingRoomStatus = 'None' | 'Pending' | 'Approved' | 'Rejected'
export type MeetingInviteSource = 'Lead' | 'Individual' | 'Department' | 'Group' | 'Role' | 'SelfRegistered' | 'Substitute' | 'WalkIn'
export type MeetingAttendance = 'NotChecked' | 'Present' | 'Absent'
export type MeetingCheckInMethod = 'None' | 'RoomCode' | 'PersonalCode' | 'Secretary'
export type MeetingResponse = 'Pending' | 'Accepted' | 'Declined' | 'Replaced'
export type MeetingSubstituteStatus = 'None' | 'Pending' | 'Approved' | 'Rejected'
export type MeetingRepeat = 'None' | 'Weekly' | 'Monthly'
export type MeetingMinutesStatus = 'Draft' | 'Submitted' | 'Approved'
export type MeetingTaskStatus = 'Assigned' | 'InProgress' | 'Reported' | 'Done' | 'Cancelled'
export type MeetingTaskEventKind = 'Assigned' | 'Edited' | 'Progress' | 'Reported' | 'Returned' | 'Confirmed' | 'Cancelled'

export const MEETING_KIND_LABELS: Record<MeetingKind, string> = {
  Invited: 'Họp mời',
  Open: 'Họp mở',
}

export const MEETING_KIND_HELP: Record<MeetingKind, string> = {
  Invited: 'Chỉ người được mời dự họp.',
  Open: 'Ai cũng thấy và tự đăng ký dự họp (có thể giới hạn số chỗ).',
}

export const MEETING_RESPONSE_LABELS: Record<MeetingResponse, string> = {
  Pending: 'Chưa trả lời',
  Accepted: 'Tham dự',
  Declined: 'Vắng',
  Replaced: 'Cử người thay',
}

export const MEETING_RESPONSE_COLORS: Record<MeetingResponse, string> = {
  Pending: 'gold',
  Accepted: 'success',
  Declined: 'default',
  Replaced: 'blue',
}

export const MEETING_ROOM_STATUS_LABELS: Record<MeetingRoomStatus, string> = {
  None: 'Không dùng phòng họp',
  Pending: 'Chờ duyệt phòng',
  Approved: 'Đã duyệt phòng',
  Rejected: 'Không được duyệt phòng',
}

export const MEETING_ROOM_STATUS_COLORS: Record<MeetingRoomStatus, string> = {
  None: 'default',
  Pending: 'gold',
  Approved: 'success',
  Rejected: 'error',
}

export const MEETING_SOURCE_LABELS: Record<MeetingInviteSource, string> = {
  Lead: 'Chủ trì, thư ký',
  Individual: 'Mời từng người',
  Department: 'Mời cả khoa/phòng',
  Group: 'Mời theo nhóm',
  Role: 'Mời theo vai trò',
  SelfRegistered: 'Tự đăng ký',
  Substitute: 'Dự thay',
  WalkIn: 'Có mặt, chưa mời trước',
}

export const MEETING_ATTENDANCE_LABELS: Record<MeetingAttendance, string> = {
  NotChecked: 'Chưa điểm danh',
  Present: 'Có mặt',
  Absent: 'Vắng',
}

export const MEETING_CHECKIN_METHOD_LABELS: Record<MeetingCheckInMethod, string> = {
  None: '',
  RoomCode: 'Quét mã tại phòng',
  PersonalCode: 'Thư ký quét mã cá nhân',
  Secretary: 'Thư ký ghi',
}

export const MEETING_SUBSTITUTE_LABELS: Record<Exclude<MeetingSubstituteStatus, 'None'>, string> = {
  Pending: 'Chờ duyệt người thay',
  Approved: 'Đã đồng ý người thay',
  Rejected: 'Không đồng ý người thay',
}

export const MEETING_REPEAT_LABELS: Record<MeetingRepeat, string> = {
  None: 'Không lặp lại',
  Weekly: 'Hằng tuần',
  Monthly: 'Hằng tháng',
}

export const MEETING_MINUTES_STATUS_LABELS: Record<MeetingMinutesStatus, string> = {
  Draft: 'Bản nháp',
  Submitted: 'Chờ chủ trì duyệt',
  Approved: 'Đã duyệt',
}

export const MEETING_MINUTES_STATUS_COLORS: Record<MeetingMinutesStatus, string> = {
  Draft: 'default',
  Submitted: 'gold',
  Approved: 'success',
}

export const MEETING_TASK_STATUS_LABELS: Record<MeetingTaskStatus, string> = {
  Assigned: 'Mới giao',
  InProgress: 'Đang làm',
  Reported: 'Đã báo xong, chờ xác nhận',
  Done: 'Đã hoàn thành',
  Cancelled: 'Đã hủy',
}

export const MEETING_TASK_STATUS_COLORS: Record<MeetingTaskStatus, string> = {
  Assigned: 'blue',
  InProgress: 'processing',
  Reported: 'gold',
  Done: 'success',
  Cancelled: 'default',
}

export const MEETING_TASK_EVENT_LABELS: Record<MeetingTaskEventKind, string> = {
  Assigned: 'Giao việc',
  Edited: 'Sửa việc',
  Progress: 'Ghi tiến độ',
  Reported: 'Báo xong',
  Returned: 'Trả lại',
  Confirmed: 'Xác nhận hoàn thành',
  Cancelled: 'Hủy việc',
}

/** Giới hạn của máy chủ (Meeting, MeetingRoom, MeetingGroup, MeetingSchedule; sau họp: MeetingMinutes, MeetingTask, MeetingFile). */
export const MEETING_LIMITS = {
  title: 200,
  content: 4000,
  location: 200,
  note: 500,
  capacity: 5000,
  maxHours: 12,
  repeatInterval: 4,
  repeatDays: 366,
  roomName: 100,
  roomLocation: 200,
  roomEquipment: 500,
  roomCapacity: 2000,
  groupName: 100,
  groupMembers: 500,
  /** Đến sau giờ họp quá số phút này là đi trễ (0–60, mặc định 10). */
  lateAfterMinutes: 60,
  defaultLateAfterMinutes: 10,
  /** Điểm danh mở trước giờ họp (phút). */
  checkInOpensBefore: 15,
  minutesBody: 20000,
  minutesConclusion: 4000,
  minutesNote: 500,
  taskTitle: 500,
  taskDetail: 2000,
  taskNote: 1000,
  /** Hạn hoàn thành tối đa (ngày kể từ hôm nay). */
  taskMaxDueDays: 730,
  /** Một file tối đa 10 MB; biên bản tối đa 20 file, mỗi việc tối đa 10 file. */
  fileBytes: 10 * 1024 * 1024,
  minutesFiles: 20,
  signSerial: 64,
  signPin: 32,
  taskFiles: 10,
  fileName: 200,
} as const

/** Loại file đính kèm được nhận (máy chủ kiểm tra cả đuôi và nội dung đầu file). */
export const MEETING_FILE_EXTENSIONS = ['.pdf', '.doc', '.docx', '.xls', '.xlsx', '.ppt', '.pptx', '.jpg', '.jpeg', '.png'] as const
export const MEETING_FILE_ACCEPTED_TEXT = 'PDF, Word, Excel, PowerPoint, ảnh JPG, PNG'

export interface MeetingMyRole {
  organizer: boolean
  chair: boolean
  secretary: boolean
  invited: boolean
  response: MeetingResponse | null
  substituteStatus: MeetingSubstituteStatus | null
  substituteName: string | null
  selfRegistered: boolean
  /** Điểm danh của chính người xem (quyết định 85b). */
  attendance: MeetingAttendance | null
  checkedInAtUtc: string | null
  lateMinutes: number
}

export interface MeetingListItem {
  id: string
  /** Họp kín với người không có tên trong cuộc họp: "Họp kín" (`hidden`). */
  title: string
  hidden: boolean
  kind: MeetingKind
  isConfidential: boolean
  startsAtUtc: string
  endsAtUtc: string
  roomId: string | null
  roomName: string | null
  location: string | null
  roomStatus: MeetingRoomStatus
  status: MeetingStatus
  ended: boolean
  organizerName: string
  departmentId: string | null
  departmentName: string | null
  chairName: string
  secretaryName: string
  seriesId: string | null
  seriesRule: string | null
  attendingCount: number
  inviteeCount: number
  capacity: number | null
  me: MeetingMyRole
  /** Cuộc họp đổi giờ, phòng, địa điểm hoặc bị hủy sau lần xem trước của người có tên trong cuộc họp. */
  changed: boolean
  /** Đề nghị cử người thay chờ người xem (chủ trì, thư ký) duyệt. */
  pendingSubstitutes: number
  /** Đã chốt điểm danh (quyết định 85c). */
  attendanceLocked: boolean
  /**
   * Trạng thái biên bản ở danh sách Cuộc họp của tôi: người tổ chức, chủ trì, thư ký thấy mọi trạng thái; người có tên khác chỉ thấy khi
   * đã duyệt; chưa có biên bản (hoặc chưa được xem) thì null.
   */
  minutesStatus: MeetingMinutesStatus | null
  /** Lúc thư ký bấm Bắt đầu (quyết định 95); null: chưa bắt đầu ("Chờ bắt đầu"). */
  startedAtUtc: string | null
}

export interface MeetingInvitee {
  id: string
  userId: string
  fullName: string
  departmentId: string | null
  departmentName: string | null
  source: MeetingInviteSource
  sourceName: string | null
  isChair: boolean
  isSecretary: boolean
  response: MeetingResponse
  responseNote: string | null
  respondedAtUtc: string | null
  substituteStatus: MeetingSubstituteStatus
  substituteUserId: string | null
  substituteName: string | null
  substituteDecidedByName: string | null
  substituteDecisionNote: string | null
  substituteForInviteeId: string | null
  /** Người tổ chức, chủ trì, thư ký thấy điểm danh của mọi người; người khác chỉ thấy của mình (null với người khác). */
  attendance: MeetingInviteeAttendance | null
}

export interface MeetingInviteeAttendance {
  status: MeetingAttendance
  checkedInAtUtc: string | null
  method: MeetingCheckInMethod
  /** Số phút đi trễ (0 khi đúng giờ). */
  lateMinutes: number
  byName: string | null
  note: string | null
}

/** Giờ điểm danh; số người chỉ có với người tổ chức, chủ trì, thư ký. */
export interface MeetingCheckInInfo {
  lateAfterMinutes: number
  opensAtUtc: string
  open: boolean
  expected: number | null
  present: number | null
  late: number | null
  absent: number | null
  /** Thư ký (người tổ chức) đã chốt điểm danh (quyết định 85c): người chưa điểm danh thành vắng, không sửa điểm danh được nữa. */
  locked: boolean
  lockedAtUtc: string | null
  lockedByName: string | null
  /** Lý do mở lại điểm danh lần gần nhất (chỉ người tổ chức, chủ trì, thư ký thấy). */
  reopenNote: string | null
  reopenedByName: string | null
  reopenedAtUtc: string | null
}

/** Thao tác người xem làm được (máy chủ quyết định). */
export interface MeetingActions {
  edit: boolean
  cancel: boolean
  invite: boolean
  respond: boolean
  register: boolean
  unregister: boolean
  decideSubstitutes: boolean
  decideRoom: boolean
  revokeRoom: boolean
  /** Mở mã điểm danh trên máy chiếu (người tổ chức, thư ký). */
  checkInCode: boolean
  /** Điểm danh trên danh sách, quét mã cá nhân (người tổ chức, thư ký, từ lúc mở điểm danh, chưa chốt). */
  markAttendance: boolean
  /** Sau họp (quyết định 85c): chốt điểm danh (người tổ chức, thư ký, sau giờ kết thúc); mở lại (thêm chủ trì). */
  lockAttendance: boolean
  reopenAttendance: boolean
  /** In danh sách dự họp (PDF có cột ký tên), xuất Excel (người tổ chức, chủ trì, thư ký). */
  exportAttendance: boolean
  /** Ghi biên bản, đính kèm file (người tổ chức, thư ký; từ giờ họp; biên bản chưa gửi duyệt). */
  writeMinutes: boolean
  /** Duyệt hoặc trả lại biên bản chờ duyệt; mở lại biên bản đã duyệt (chủ trì). */
  decideMinutes: boolean
  reopenMinutes: boolean
  /** In biên bản (người tổ chức, chủ trì, thư ký; người có tên khi đã duyệt). */
  printMinutes: boolean
  /** Giao việc (người tổ chức, chủ trì, thư ký; từ giờ họp). */
  assignTasks: boolean
  /** Quyết định 95: bấm Bắt đầu (từ lúc mở điểm danh, chưa bắt đầu), Kết thúc họp (đã bắt đầu), đổi giờ họp (trước khi kết thúc). */
  start: boolean
  end: boolean
  reschedule: boolean
  /** Quyết định 96: biên bản được ký số (thư ký ký khi gửi duyệt, chủ trì ký khi duyệt; nhập serial và mã PIN chứng thư số). */
  minutesSigning: boolean
}

/** Quyết định 95: ai bấm Bắt đầu, Kết thúc họp; lần đổi giờ gần nhất và lý do. */
export interface MeetingProgress {
  startedAtUtc: string | null
  startedByName: string | null
  endedAtUtc: string | null
  endedByName: string | null
  rescheduleNote: string | null
  rescheduledByName: string | null
  rescheduledAtUtc: string | null
}

export interface RescheduleMeetingInput {
  startsAt: string
  endsAt: string
  reason: string
}

/** Biên bản cuộc họp: thư ký ghi, chủ trì duyệt. Lý do trả lại hoặc mở lại lần gần nhất ở `returnNote`. */
export interface MeetingMinutes {
  status: MeetingMinutesStatus
  body: string | null
  conclusion: string | null
  writtenByName: string
  updatedAtUtc: string
  submittedByName: string | null
  submittedAtUtc: string | null
  returnNote: string | null
  returnedByName: string | null
  returnedAtUtc: string | null
  approvedByName: string | null
  approvedAtUtc: string | null
  /** Quyết định 96: biên bản được ký số; người ký, giờ ký của thư ký (khi gửi duyệt) và chủ trì (khi duyệt). */
  signingEnabled: boolean
  secretarySignedByName: string | null
  secretarySignedAtUtc: string | null
  chairSignedByName: string | null
  chairSignedAtUtc: string | null
}

/** Serial và mã PIN chứng thư số để ký biên bản (quyết định 96). Mã PIN chỉ gửi một lần khi ký, không lưu ở đâu. */
export interface MeetingSignInput {
  serial: string
  pin: string
}

/** File đính kèm: kèm biên bản (`taskId` trống) hoặc của một việc. */
export interface MeetingFile {
  id: string
  taskId: string | null
  fileName: string
  contentType: string
  sizeBytes: number
  uploadedByName: string
  uploadedAtUtc: string
  /** Người xem bỏ được file. */
  canDelete: boolean
}

export interface MeetingTaskEvent {
  kind: MeetingTaskEventKind
  note: string | null
  byName: string
  atUtc: string
}

/** Thao tác người xem làm được với một việc (máy chủ quyết định). */
export interface MeetingTaskActions {
  edit: boolean
  cancel: boolean
  confirm: boolean
  return: boolean
  progress: boolean
  report: boolean
  attach: boolean
}

/**
 * Một việc giao sau họp. Họp kín mà người xem không có tên trong cuộc họp (người nhận ngoài cuộc họp): tên cuộc họp là "Họp kín"
 * (`meetingHidden`). Danh sách việc không kèm lịch sử, file; xem một việc thì có đủ.
 */
export interface MeetingTask {
  id: string
  meetingId: string
  meetingTitle: string
  meetingHidden: boolean
  meetingStartsAtUtc: string
  title: string
  detail: string | null
  assigneeUserId: string
  assigneeName: string
  assigneeDepartmentName: string | null
  /** Hạn hoàn thành (yyyy-MM-dd, giờ Việt Nam). */
  dueDate: string
  status: MeetingTaskStatus
  overdue: boolean
  /** Còn phải làm, hạn trong 2 ngày tới (kể cả hôm nay). */
  dueSoon: boolean
  /** Người nhận chưa mở việc. */
  unseen: boolean
  assignedByName: string
  assignedAtUtc: string
  lastNote: string | null
  reportedAtUtc: string | null
  confirmedByName: string | null
  completedAtUtc: string | null
  actions: MeetingTaskActions
  events: MeetingTaskEvent[]
  files: MeetingFile[]
}

/** Lượt tải file: gửi lần lượt `chunkCount` phần, mỗi phần `chunkBytes` byte (phần cuối ít hơn). */
export interface MeetingUpload {
  uploadId: string
  chunkBytes: number
  chunkCount: number
}

export interface AssignMeetingTasksInput {
  title: string
  detail: string | null
  assigneeUserIds: string[]
  /** yyyy-MM-dd */
  dueDate: string
}

export interface UpdateMeetingTaskInput {
  title: string
  detail: string | null
  dueDate: string
}

export interface Meeting {
  summary: MeetingListItem
  content: string | null
  organizerUserId: string
  chairUserId: string
  secretaryUserId: string
  cancelReason: string | null
  cancelledByName: string | null
  cancelledAtUtc: string | null
  roomDecidedByName: string | null
  roomDecisionNote: string | null
  roomDecidedAtUtc: string | null
  /** Buổi thứ mấy / tổng số buổi của cuộc họp định kỳ. */
  seriesIndex: number | null
  seriesTotal: number | null
  invitees: MeetingInvitee[]
  actions: MeetingActions
  checkIn: MeetingCheckInInfo
  /** Biên bản (người tổ chức, chủ trì, thư ký luôn thấy; người có tên khác chỉ khi đã duyệt). */
  minutes: MeetingMinutes | null
  /** File kèm biên bản (cùng điều kiện xem như biên bản). */
  files: MeetingFile[] | null
  /** Việc giao sau họp (người có tên trong cuộc họp). */
  tasks: MeetingTask[] | null
  /** Bắt đầu, kết thúc, đổi giờ (null với người không được xem nội dung họp kín). */
  progress: MeetingProgress | null
}

export interface MeetingPerson {
  userId: string
  fullName: string
  userName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
}

export interface MeetingRole {
  id: string
  name: string
  memberCount: number
}

export interface MeetingRoom {
  id: string
  name: string
  location: string | null
  capacity: number | null
  equipment: string | null
  note: string | null
  isActive: boolean
  /** Tài khoản màn hình đặt tại phòng (quyết định 85b). */
  screenUserId: string | null
}

export interface MeetingGroup {
  id: string
  name: string
  note: string | null
  isActive: boolean
  members: MeetingPerson[]
}

export interface MeetingRoomBooking {
  meetingId: string
  roomId: string
  startsAtUtc: string
  endsAtUtc: string
  title: string
  hidden: boolean
  departmentName: string | null
  organizerName: string | null
  roomStatus: MeetingRoomStatus
  mine: boolean
}

export interface MeetingRoomSchedule {
  rooms: MeetingRoom[]
  bookings: MeetingRoomBooking[]
}

export interface MeetingRoomRequest {
  meeting: MeetingListItem
  /** Số buổi đang chờ duyệt của cùng cuộc họp định kỳ (gồm buổi này). */
  seriesPending: number
}

export interface MeetingCounts {
  pendingInvitations: number
  today: number
  changed: number
  substitutesToDecide: number
  roomsRejected: number
  roomRequests: number
  /** Sau họp (quyết định 85c): việc của tôi mới giao chưa xem, sắp đến hạn, quá hạn. */
  tasksToDo: number
  /** Việc đã báo xong chờ tôi xác nhận (người tổ chức, chủ trì, thư ký). */
  tasksToConfirm: number
  /** Biên bản chờ tôi duyệt (chủ trì). */
  minutesToApprove: number
  /** Cuộc họp đã kết thúc trong 14 ngày qua chưa chốt điểm danh (người tổ chức, thư ký). */
  attendanceToLock: number
}

export interface MeetingInviteeSelection {
  userIds: string[]
  departmentIds: string[]
  groupIds: string[]
  roleIds: string[]
}

export interface MeetingDetailsInput {
  title: string
  content: string | null
  kind: MeetingKind
  isConfidential: boolean
  capacity: number | null
  /** Thời gian ISO (UTC). */
  startsAt: string
  endsAt: string
  roomId: string | null
  location: string | null
  chairUserId: string
  secretaryUserId: string
  /** Đến sau giờ họp quá số phút này là đi trễ. */
  lateAfterMinutes: number
}

export interface CreateMeetingInput extends MeetingDetailsInput {
  departmentId: string | null
  repeat: MeetingRepeat
  repeatInterval: number
  /** Ngày cuối cùng lặp lại (yyyy-MM-dd). */
  repeatUntil: string | null
  invitees: MeetingInviteeSelection
}

export interface MeetingRoomInput {
  name: string
  location: string | null
  capacity: number | null
  equipment: string | null
  note: string | null
  isActive: boolean
  screenUserId: string | null
}

/** Tài khoản màn hình phòng họp và phòng đang gán. */
export interface MeetingScreenAccount {
  userId: string
  fullName: string
  userName: string
  roomId: string | null
  roomName: string | null
}

/** Mã điểm danh của cuộc họp (màn hình phòng họp, máy chiếu); chưa mở điểm danh thì chưa có mã. */
export interface MeetingCode {
  meetingId: string
  title: string
  hidden: boolean
  departmentName: string | null
  startsAtUtc: string
  endsAtUtc: string
  roomName: string | null
  location: string | null
  lateAfterMinutes: number
  opensAtUtc: string
  open: boolean
  step: number | null
  code: string | null
  expiresAtUtc: string | null
  serverTimeUtc: string
  stepSeconds: number
  present: number
  expected: number
  /** Số thứ tự mã trong bước khi đang mở điểm danh (mã dùng một lần, quyết định 94). */
  seq: number | null
  /** Lúc thư ký bấm Bắt đầu (quyết định 95); null: chưa bắt đầu, chưa ai bị tính đi trễ. */
  startedAtUtc: string | null
}

export interface MeetingPersonalCode {
  userId: string
  fullName: string
  step: number
  code: string
  expiresAtUtc: string
  serverTimeUtc: string
  stepSeconds: number
  /** Số thứ tự mã trong bước (mã dùng một lần, quyết định 94). */
  seq: number
}

/** Mã QR của cuộc họp vừa quét. */
export interface MeetingQrInput {
  meetingId: string
  step: number
  code: string
  seq: number
}

/** Mã cá nhân thư ký vừa quét. */
export interface MeetingPersonalQrInput {
  userId: string
  step: number
  code: string
  seq: number
}

export interface MeetingCheckInResult {
  meeting: MeetingListItem
  checkedInAtUtc: string
  lateMinutes: number
  duplicate: boolean
  registered: boolean
}

export interface MeetingScanResult {
  meeting: Meeting
  fullName: string
  checkedInAtUtc: string
  lateMinutes: number
  duplicate: boolean
  added: boolean
}

export interface MeetingAttendanceInput {
  attendance: MeetingAttendance
  /** Giờ đến (ISO) khi có mặt. */
  arrivedAt: string | null
  note: string | null
}

export interface MeetingScreenItem {
  meetingId: string
  title: string
  hidden: boolean
  departmentName: string | null
  startsAtUtc: string
  endsAtUtc: string
}

/** Màn hình phòng họp: phòng, cuộc họp đang mở điểm danh (kèm mã), cuộc họp trong ngày. */
export interface MeetingScreen {
  roomId: string
  roomName: string
  roomLocation: string | null
  serverTimeUtc: string
  current: MeetingCode | null
  today: MeetingScreenItem[]
}

export interface MeetingGroupInput {
  name: string
  note: string | null
  memberIds: string[]
  isActive: boolean
}

const base = '/api/v1/meetings'

function params(values: Record<string, string | boolean | undefined>): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== '' && value !== false) search.set(key, String(value))
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

export const meetingsApi = {
  rooms: (includeInactive: boolean, signal?: AbortSignal) =>
    apiRequest<MeetingRoom[]>(`${base}/rooms${params({ includeInactive })}`, { signal }),
  createRoom: (input: MeetingRoomInput) => apiRequest<MeetingRoom>(`${base}/rooms`, { method: 'POST', body: input }),
  updateRoom: (id: string, input: MeetingRoomInput) => apiRequest<MeetingRoom>(`${base}/rooms/${id}`, { method: 'PUT', body: input }),
  schedule: (from: string, to: string, signal?: AbortSignal) =>
    apiRequest<MeetingRoomSchedule>(`${base}/rooms/schedule${params({ from, to })}`, { signal }),
  groups: (includeInactive: boolean, signal?: AbortSignal) =>
    apiRequest<MeetingGroup[]>(`${base}/groups${params({ includeInactive })}`, { signal }),
  createGroup: (input: MeetingGroupInput) => apiRequest<MeetingGroup>(`${base}/groups`, { method: 'POST', body: input }),
  updateGroup: (id: string, input: MeetingGroupInput) => apiRequest<MeetingGroup>(`${base}/groups/${id}`, { method: 'PUT', body: input }),
  people: (search: string, signal?: AbortSignal) => apiRequest<MeetingPerson[]>(`${base}/people${params({ search })}`, { signal }),
  roles: (signal?: AbortSignal) => apiRequest<MeetingRole[]>(`${base}/roles`, { signal }),
  mine: (from: string, to: string, signal?: AbortSignal) => apiRequest<MeetingListItem[]>(`${base}/mine${params({ from, to })}`, { signal }),
  open: (signal?: AbortSignal) => apiRequest<MeetingListItem[]>(`${base}/open`, { signal }),
  counts: (signal?: AbortSignal) => apiRequest<MeetingCounts>(`${base}/counts`, { signal }),
  roomRequests: (signal?: AbortSignal) => apiRequest<MeetingRoomRequest[]>(`${base}/room-requests`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<Meeting>(`${base}/${id}`, { signal }),
  create: (input: CreateMeetingInput) => apiRequest<Meeting>(base, { method: 'POST', body: input }),
  update: (id: string, input: MeetingDetailsInput) => apiRequest<Meeting>(`${base}/${id}`, { method: 'PUT', body: input }),
  cancel: (id: string, reason: string) => apiRequest<Meeting>(`${base}/${id}/cancel`, { method: 'POST', body: { reason } }),
  cancelSeries: (seriesId: string, fromMeetingId: string, reason: string) =>
    apiRequest<Meeting>(`${base}/series/${seriesId}/cancel`, { method: 'POST', body: { fromMeetingId, reason } }),
  invite: (id: string, selection: MeetingInviteeSelection) =>
    apiRequest<Meeting>(`${base}/${id}/invitees`, { method: 'POST', body: selection }),
  removeInvitee: (id: string, inviteeId: string) => apiRequest<Meeting>(`${base}/${id}/invitees/${inviteeId}`, { method: 'DELETE' }),
  answer: (id: string, response: 'Accepted' | 'Declined', note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/answer`, { method: 'POST', body: { response, note } }),
  substitute: (id: string, substituteUserId: string, note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/substitute`, { method: 'POST', body: { substituteUserId, note } }),
  decideSubstitute: (id: string, inviteeId: string, approve: boolean, note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/invitees/${inviteeId}/substitute-decision`, { method: 'POST', body: { approve, note } }),
  register: (id: string) => apiRequest<Meeting>(`${base}/${id}/registration`, { method: 'POST' }),
  unregister: (id: string) => apiRequest<Meeting>(`${base}/${id}/registration`, { method: 'DELETE' }),
  seen: (id: string) => apiRequest<void>(`${base}/${id}/seen`, { method: 'POST' }),
  decideRoom: (id: string, approve: boolean, note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/room-decision`, { method: 'POST', body: { approve, note } }),
  decideSeriesRoom: (seriesId: string, approve: boolean, note: string | null) =>
    apiRequest<{ count: number }>(`${base}/series/${seriesId}/room-decision`, { method: 'POST', body: { approve, note } }),
  revokeRoom: (id: string, reason: string) => apiRequest<Meeting>(`${base}/${id}/room-revoke`, { method: 'POST', body: { reason } }),
  screenAccounts: (signal?: AbortSignal) => apiRequest<MeetingScreenAccount[]>(`${base}/screen-accounts`, { signal }),
  myCode: (signal?: AbortSignal) => apiRequest<MeetingPersonalCode>(`${base}/my-code`, { signal }),
  /** Người dự quét mã của cuộc họp; điện thoại gửi khóa điểm danh đã đăng ký. */
  checkIn: (deviceToken: string | null, input: MeetingQrInput) =>
    apiRequest<MeetingCheckInResult>(`${base}/checkin`, {
      method: 'POST',
      body: input,
      headers: deviceToken ? { [ATTENDANCE_DEVICE_HEADER]: deviceToken } : undefined,
    }),
  screen: (signal?: AbortSignal) => apiRequest<MeetingScreen>(`${base}/screen`, { signal }),
  checkInCode: (id: string, signal?: AbortSignal) => apiRequest<MeetingCode>(`${base}/${id}/checkin-code`, { signal }),
  scanPersonal: (id: string, input: MeetingPersonalQrInput) =>
    apiRequest<MeetingScanResult>(`${base}/${id}/attendance/scan`, { method: 'POST', body: input }),
  markAttendance: (id: string, inviteeId: string, input: MeetingAttendanceInput) =>
    apiRequest<Meeting>(`${base}/${id}/invitees/${inviteeId}/attendance`, { method: 'PUT', body: input }),
  // ----- Sau họp (quyết định 85c) -----
  start: (id: string) => apiRequest<Meeting>(`${base}/${id}/start`, { method: 'POST' }),
  end: (id: string) => apiRequest<Meeting>(`${base}/${id}/end`, { method: 'POST' }),
  reschedule: (id: string, input: RescheduleMeetingInput) =>
    apiRequest<Meeting>(`${base}/${id}/reschedule`, { method: 'POST', body: input }),
  lockAttendance: (id: string) => apiRequest<Meeting>(`${base}/${id}/attendance/lock`, { method: 'POST' }),
  reopenAttendance: (id: string, note: string | null) => apiRequest<Meeting>(`${base}/${id}/attendance/reopen`, { method: 'POST', body: { note } }),
  attendancePdf: (id: string) => apiGetFile(`${base}/${id}/attendance/pdf`),
  attendanceExcel: (id: string) => apiGetFile(`${base}/${id}/attendance/excel`),
  saveMinutes: (id: string, body: string | null, conclusion: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/minutes`, { method: 'PUT', body: { body, conclusion } }),
  submitMinutes: (id: string, sign?: MeetingSignInput) =>
    apiRequest<Meeting>(`${base}/${id}/minutes/submit`, sign ? { method: 'POST', body: sign } : { method: 'POST' }),
  approveMinutes: (id: string, sign?: MeetingSignInput) =>
    apiRequest<Meeting>(`${base}/${id}/minutes/approve`, sign ? { method: 'POST', body: sign } : { method: 'POST' }),
  returnMinutes: (id: string, note: string | null) => apiRequest<Meeting>(`${base}/${id}/minutes/return`, { method: 'POST', body: { note } }),
  reopenMinutes: (id: string, note: string | null) => apiRequest<Meeting>(`${base}/${id}/minutes/reopen`, { method: 'POST', body: { note } }),
  minutesPdf: (id: string) => apiGetFile(`${base}/${id}/minutes/pdf`),
  startUpload: (id: string, fileName: string, size: number, taskId: string | null) =>
    apiRequest<MeetingUpload>(`${base}/${id}/uploads`, { method: 'POST', body: { fileName, size, taskId } }),
  /** Một phần của file, mã hóa Base64 (mỗi phần dưới 1 MB: IIS, Kestrel giới hạn 2 MB mỗi yêu cầu). */
  uploadChunk: (uploadId: string, index: number, content: string) =>
    apiRequest<MeetingUpload>(`${base}/uploads/${uploadId}/chunks/${index}`, { method: 'PUT', body: { content } }),
  completeUpload: (uploadId: string) => apiRequest<MeetingFile>(`${base}/uploads/${uploadId}/complete`, { method: 'POST' }),
  downloadFile: (fileId: string) => apiGetFile(`${base}/files/${fileId}`),
  deleteFile: (fileId: string) => apiRequest<void>(`${base}/files/${fileId}`, { method: 'DELETE' }),
  assignTasks: (id: string, input: AssignMeetingTasksInput) => apiRequest<MeetingTask[]>(`${base}/${id}/tasks`, { method: 'POST', body: input }),
  /** Việc của tôi (`assigned` sai) hoặc việc tôi giao, theo dõi (`assigned` đúng). */
  tasks: (assigned: boolean, signal?: AbortSignal) => apiRequest<MeetingTask[]>(`${base}/tasks?assigned=${assigned}`, { signal }),
  task: (taskId: string, signal?: AbortSignal) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}`, { signal }),
  updateTask: (taskId: string, input: UpdateMeetingTaskInput) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}`, { method: 'PUT', body: input }),
  seeTask: (taskId: string) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}/seen`, { method: 'POST' }),
  progressTask: (taskId: string, note: string | null) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}/progress`, { method: 'POST', body: { note } }),
  reportTask: (taskId: string, note: string | null) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}/report`, { method: 'POST', body: { note } }),
  confirmTask: (taskId: string, note: string | null) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}/confirm`, { method: 'POST', body: { note } }),
  returnTask: (taskId: string, note: string | null) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}/return`, { method: 'POST', body: { note } }),
  cancelTask: (taskId: string, note: string | null) => apiRequest<MeetingTask>(`${base}/tasks/${taskId}/cancel`, { method: 'POST', body: { note } }),
}

export const meetingKeys = {
  all: ['meetings'] as const,
  rooms: (includeInactive: boolean) => ['meetings', 'rooms', includeInactive] as const,
  schedule: (from: string, to: string) => ['meetings', 'schedule', from, to] as const,
  groups: (includeInactive: boolean) => ['meetings', 'groups', includeInactive] as const,
  people: (search: string) => ['meetings', 'people', search] as const,
  roles: ['meetings', 'roles'] as const,
  mine: (from: string, to: string) => ['meetings', 'mine', from, to] as const,
  open: ['meetings', 'open'] as const,
  counts: ['meetings', 'counts'] as const,
  roomRequests: ['meetings', 'room-requests'] as const,
  detail: (id: string) => ['meetings', 'detail', id] as const,
  screenAccounts: ['meetings', 'screen-accounts'] as const,
  myCode: ['meetings', 'my-code'] as const,
  screen: ['meetings', 'screen'] as const,
  checkInCode: (id: string) => ['meetings', 'checkin-code', id] as const,
  tasks: (assigned: boolean) => ['meetings', 'tasks', assigned] as const,
  task: (taskId: string) => ['meetings', 'task', taskId] as const,
}

/** Số việc cần chú ý: cập nhật mỗi phút để số trên menu và dải nhắc ở trang Tổng quan theo kịp lời mời mới. */
export const MEETING_COUNTS_REFRESH_MS = 60_000

export function useMeetingCounts(enabled: boolean) {
  return useQuery({
    queryKey: meetingKeys.counts,
    queryFn: ({ signal }) => meetingsApi.counts(signal),
    enabled,
    refetchInterval: MEETING_COUNTS_REFRESH_MS,
  })
}

export function useMeetingRooms(includeInactive = false, enabled = true) {
  return useQuery({ queryKey: meetingKeys.rooms(includeInactive), queryFn: ({ signal }) => meetingsApi.rooms(includeInactive, signal), enabled })
}

export function useMeetingGroups(includeInactive = false, enabled = true) {
  return useQuery({ queryKey: meetingKeys.groups(includeInactive), queryFn: ({ signal }) => meetingsApi.groups(includeInactive, signal), enabled })
}

export function useMeetingRoles(enabled = true) {
  return useQuery({ queryKey: meetingKeys.roles, queryFn: ({ signal }) => meetingsApi.roles(signal), enabled })
}

export function useMeetingPeople(search: string, enabled = true) {
  return useQuery({
    queryKey: meetingKeys.people(search),
    queryFn: ({ signal }) => meetingsApi.people(search, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useMyMeetings(from: string, to: string) {
  return useQuery({ queryKey: meetingKeys.mine(from, to), queryFn: ({ signal }) => meetingsApi.mine(from, to, signal), placeholderData: keepPreviousData })
}

export function useOpenMeetings(enabled = true) {
  return useQuery({ queryKey: meetingKeys.open, queryFn: ({ signal }) => meetingsApi.open(signal), enabled })
}

export function useRoomSchedule(from: string, to: string) {
  return useQuery({
    queryKey: meetingKeys.schedule(from, to),
    queryFn: ({ signal }) => meetingsApi.schedule(from, to, signal),
    placeholderData: keepPreviousData,
  })
}

export function useRoomRequests(enabled = true) {
  return useQuery({ queryKey: meetingKeys.roomRequests, queryFn: ({ signal }) => meetingsApi.roomRequests(signal), enabled })
}

export function useMeeting(id: string) {
  return useQuery({ queryKey: meetingKeys.detail(id), queryFn: ({ signal }) => meetingsApi.get(id, signal) })
}

export function useMeetingScreenAccounts(enabled = true) {
  return useQuery({ queryKey: meetingKeys.screenAccounts, queryFn: ({ signal }) => meetingsApi.screenAccounts(signal), enabled })
}

/** Việc của tôi hoặc việc tôi giao (trang Việc sau họp). */
export function useMeetingTasks(assigned: boolean) {
  return useQuery({ queryKey: meetingKeys.tasks(assigned), queryFn: ({ signal }) => meetingsApi.tasks(assigned, signal) })
}

/** Một việc kèm lịch sử, file (ngăn chi tiết việc). */
export function useMeetingTask(taskId: string) {
  return useQuery({ queryKey: meetingKeys.task(taskId), queryFn: ({ signal }) => meetingsApi.task(taskId, signal) })
}
