import { useQueries, useQuery, type QueryKey, type UseQueryResult } from '@tanstack/react-query'
import { Alert } from 'antd'
import dayjs from 'dayjs'
import { attendanceApi, attendanceKeys, formatPresenceRate } from '../../api/attendance'
import { accountDepartments } from '../../api/auth'
import { criticalApi, criticalKeys } from '../../api/critical'
import { documentKeys, documentsApi } from '../../api/documents'
import { dutyApi, dutyKeys } from '../../api/duty'
import { emrApi, emrKeys, type EmrSummary } from '../../api/emr'
import { equipmentDashboardApi, equipmentDashboardKeys } from '../../api/equipmentDashboard'
import { formatDays, leaveApi, leaveKeys } from '../../api/leave'
import { meetingKeys, meetingsApi } from '../../api/meetings'
import { nursingKeys, nursingReportsApi, type NursingReport } from '../../api/nursingReports'
import { assessmentKeys, assessmentsApi, type AssessmentQuery } from '../../api/outpatientAssessments'
import { overtimeApi, overtimeKeys } from '../../api/overtime'
import { qcApi, qcKeys } from '../../api/qc'
import { useDashboard, useInpatientDashboard, type DashboardFormCounts } from '../../api/reports'
import { sampleApi, sampleKeys, type SampleRegistrationFilter } from '../../api/sampleRegistrations'
import { signingTimeKeys, signingTimesApi } from '../../api/signingTimes'
import { useAuth } from '../../auth/authContext'
import { Permissions, hasAnyPermission } from '../../auth/permissions'
import { formatNumber } from '../../components/chartUtils'
import { EMR_FILING_PATH } from '../emr/emrAccess'
import { countDays, type EmrView } from '../emr/emrStates'
import { DUTY_PERMISSIONS, LEAVE_APPROVAL_PERMISSIONS, OVERTIME_APPROVAL_PERMISSIONS } from './attendanceOverviewAccess'
import { figure, type Figure } from './figures'
import { OverviewFigures } from './OverviewFigures'

/** Số liệu tự làm mới mỗi phút (như số phiếu đồng thuận trên trang này). */
const REFRESH_MS = 60_000
const today = () => dayjs().format('YYYY-MM-DD')
const thisMonth = () => dayjs().format('YYYY-MM')

function useFigure<T>(queryKey: QueryKey, load: (signal: AbortSignal) => Promise<T>, enabled = true) {
  return useQuery({ queryKey, queryFn: ({ signal }) => load(signal), enabled, refetchInterval: REFRESH_MS })
}

function FormCountFigures({ query }: { query: UseQueryResult<DashboardFormCounts> }) {
  return (
    <OverviewFigures
      items={[
        figure('Phiếu nháp', query, (d) => d.drafts),
        figure('Chờ ký', query, (d) => d.pendingSignature, true),
        figure('Hoàn tất hôm nay', query, (d) => d.completedToday),
        figure('Thu hồi 30 ngày qua', query, (d) => d.revokedLast30Days),
      ]}
    />
  )
}

export function ConsentFigures() {
  return <FormCountFigures query={useDashboard(true)} />
}

export function InpatientFormFigures() {
  return <FormCountFigures query={useInpatientDashboard()} />
}

/** Danh sách chỉ dùng để lấy tổng số nên mỗi lần chỉ xin một dòng. */
function useAssessmentTotal(filter: Omit<AssessmentQuery, 'page' | 'pageSize'>) {
  const query = { ...filter, page: 1, pageSize: 1 }
  return useFigure(assessmentKeys.list(query), (signal) => assessmentsApi.search(query, signal))
}

export function AssessmentFigures() {
  const date = today()
  const drafts = useAssessmentTotal({ status: 'Draft' })
  const created = useAssessmentTotal({ from: date, to: date })
  const completed = useAssessmentTotal({ status: 'Completed', from: date, to: date })
  return (
    <OverviewFigures
      items={[
        figure('Phiếu nháp', drafts, (d) => d.totalCount, true),
        figure('Lập hôm nay', created, (d) => d.totalCount),
        figure('Lập hôm nay, đã hoàn tất', completed, (d) => d.totalCount),
      ]}
    />
  )
}

export function SigningTimeFigures() {
  const query = useFigure(signingTimeKeys.list(true), (signal) => signingTimesApi.list(true, signal))
  return (
    <OverviewFigures
      items={[
        figure('Chờ tôi duyệt', query, (d) => d.filter((item) => item.canDecide).length, true),
        figure('Đang chờ duyệt', query, (d) => d.length),
      ]}
    />
  )
}

/** Vì sao phiếu đang không tự lên HIS; không có gì phải báo thì `null`. */
function emrProblem({ enabled, auto }: EmrSummary): string | null {
  if (!enabled) {
    return 'Việc đẩy PDF lên HIS đang tắt.'
  }
  if (!auto?.stopped) {
    return null
  }
  const { needsFix, nextTryAtUtc } = auto.stopped
  return needsFix
    ? 'Tạm ngừng tự gửi lên HIS. Báo Phòng CNTT kiểm tra.'
    : `HIS chưa nhận phiếu, phần mềm tự thử lại ${nextTryAtUtc ? `từ ${dayjs(nextTryAtUtc).format('HH:mm')}` : 'khi có phiếu tới lượt'}.`
}

/** Phiếu ký xong hôm nay (máy chủ tự lấy hôm nay khi không chọn ngày); bản cần gỡ thì tính mọi ngày. */
export function EmrFigures() {
  const query = useFigure([...emrKeys.summary, {}], (signal) => emrApi.summary({}, signal))
  const problem = query.data && emrProblem(query.data)
  // Đếm như nhãn các mục trên trang Đẩy PDF lên HIS: bấm vào số thì thấy đúng bấy nhiêu phiếu.
  const { sent = 0, waiting = 0, failed = 0, notReady = 0 } = countDays(query.data?.days ?? [])
  const view = (name: EmrView) => `${EMR_FILING_PATH}?tab=phieu&xem=${name}`
  return (
    <>
      <OverviewFigures
        items={[
          { ...figure('Đã lên HIS', query, () => sent), to: view('sent') },
          { ...figure('Đang chờ', query, () => waiting), to: view('waiting') },
          { ...figure('Lỗi', query, () => failed, true), to: view('failed') },
          // Không tô màu: gồm cả phiếu của mẫu bệnh viện chưa dùng với HIS.
          { ...figure('Chưa đủ điều kiện', query, () => notReady), to: view('notReady') },
          { ...figure('Cần gỡ', query, (d) => d.removals, true), to: `${EMR_FILING_PATH}?tab=can-go` },
        ]}
        note="Phiếu ký xong hôm nay. Cần gỡ là bản cũ còn trên HIS, tính mọi ngày."
      />
      {problem && <Alert type="warning" showIcon title={problem} style={{ marginTop: 12 }} />}
    </>
  )
}

function useSampleTotal(filter: SampleRegistrationFilter) {
  const query = { ...filter, page: 1, pageSize: 1 }
  return useFigure(sampleKeys.list(query), (signal) => sampleApi.search(query, signal))
}

export function SampleFigures() {
  const date = today()
  const pending = useSampleTotal({ state: 'Pending' })
  const expired = useSampleTotal({ state: 'Expired' })
  const created = useSampleTotal({ from: date, to: date })
  return (
    <OverviewFigures
      items={[
        figure('Chờ nhận mẫu', pending, (d) => d.totalCount, true),
        figure('Quá hạn nhận mẫu', expired, (d) => d.totalCount, true),
        figure('Phiếu lập hôm nay', created, (d) => d.totalCount),
      ]}
    />
  )
}

/** Phòng Điều dưỡng xem toàn viện; khoa xem báo cáo hôm nay của khoa mình đã gửi chưa. */
export function NursingFigures() {
  const { hasPermission } = useAuth()
  return hasPermission(Permissions.NursingReportsRead) ? <NursingHospitalFigures /> : <NursingDepartmentFigures />
}

function NursingHospitalFigures() {
  const date = today()
  const query = useFigure(nursingKeys.dashboard(date, 1), (signal) => nursingReportsApi.dashboard(date, 1, signal))
  return (
    <OverviewFigures
      items={[
        figure('Khoa đã gửi hôm nay', query, (d) => `${formatNumber(d.days.at(-1)?.submitted ?? 0)}/${formatNumber(d.reportingCount)}`),
        figure('Số NB hiện tại', query, (d) => d.days.at(-1)?.values.currentPatients ?? '—'),
        figure('Khoa có nội dung không ổn', query, (d) => d.days.at(-1)?.issueDepartments ?? 0, true),
      ]}
    />
  )
}

const reportState = (report: NursingReport) =>
  report.status === 'Submitted' ? 'Đã gửi' : !report.isReportingDepartment ? 'Không phải gửi' : report.status === 'Draft' ? 'Đang nháp' : 'Chưa gửi'

function NursingDepartmentFigures() {
  const { user } = useAuth()
  const date = today()
  const departments = accountDepartments(user)
  const reports = useQueries({
    queries: departments.map((d) => ({
      queryKey: nursingKeys.daily(date, d.id),
      queryFn: ({ signal }: { signal: AbortSignal }) => nursingReportsApi.daily(date, d.id, signal),
      refetchInterval: REFRESH_MS,
    })),
  })
  return (
    <OverviewFigures
      items={reports.map((query, i) => figure(departments[i].name, query, reportState))}
      note={departments.length > 0 ? 'Báo cáo hôm nay của khoa.' : 'Tài khoản chưa gắn với khoa nào.'}
    />
  )
}

export function QcFigures() {
  const month = thisMonth()
  const query = useFigure(qcKeys.dashboard(month), (signal) => qcApi.dashboard(month, signal))
  return (
    <OverviewFigures
      items={[
        figure('Ngày đã ghi / phải ghi', query, ({ totals: { figures: f } }) => `${formatNumber(f.recordedDays)}/${formatNumber(f.requiredDays)}`),
        figure('Ngày không đạt', query, (d) => d.totals.figures.failedDays, true),
        figure('Không đạt chưa chạy lại', query, (d) => d.totals.figures.notRepeatedDays, true),
        figure('Ngày chờ xem xét', query, (d) => d.totals.figures.daysToReview, true),
      ]}
      note={`Tháng ${dayjs().format('MM/YYYY')}.`}
    />
  )
}

export function CriticalFigures() {
  const { hasPermission } = useAuth()
  const monitors = hasPermission(Permissions.CriticalMonitor)
  const receives = monitors || hasPermission(Permissions.CriticalReceive) || hasPermission(Permissions.CriticalTreat)
  // QLCL xem mọi khoa; khoa báo, khoa nhận xem khoa mình (cùng dữ liệu với dải cảnh báo đầu trang).
  const view = monitors ? { allDepartments: true } : {}
  const query = useQuery({
    queryKey: criticalKeys.alerts(view),
    queryFn: ({ signal }) => criticalApi.alerts(view, signal),
    refetchInterval: (q) => (q.state.data?.settings.pollSeconds ?? 15) * 1000,
  })
  return (
    <OverviewFigures
      items={[
        ...(receives
          ? [
              figure('Chờ khoa xác nhận nhận', query, (d) => d.awaitingAcknowledgement.length, true),
              figure('Chờ xử trí', query, (d) => d.awaitingAction.length, true),
              figure('Đã báo hôm nay', query, (d) => d.todayReceived),
            ]
          : []),
        ...(hasPermission(Permissions.CriticalRecord)
          ? [
              figure('Chưa báo khoa điều trị', query, (d) => d.awaitingNotification, true),
              figure('Quá hạn báo', query, (d) => d.overdueNotification, true),
            ]
          : []),
      ]}
    />
  )
}

export function EquipmentFigures() {
  const query = useFigure(equipmentDashboardKeys.group(), (signal) => equipmentDashboardApi.get(undefined, signal))
  return (
    <OverviewFigures
      items={[
        figure('Tài sản', query, (d) => d.assets),
        figure('Phiếu sửa chữa đang mở', query, (d) => d.repairsOpen),
        figure('Sửa chữa quá hạn', query, (d) => d.repairsOverdue, true),
        figure('Bảo trì quá hạn', query, (d) => d.maintenanceOverdue, true),
        figure('Kiểm định, bảo hiểm hết hạn', query, (d) => d.inspections.overdue, true),
      ]}
    />
  )
}

/** Mỗi vai trò thấy phần của mình: tình hình điểm danh hôm nay, việc chờ duyệt, phép năm còn lại của bản thân. */
export function AttendanceFigures() {
  const { user, hasPermission } = useAuth()
  const date = today()
  const year = dayjs().year()
  // Phòng TCCB, Ban Giám đốc xem toàn viện; người chấm công xem khoa/phòng chính của mình.
  const hospital = hasPermission(Permissions.AttendanceManage) || hasPermission(Permissions.AttendanceOverview)
  const department = hospital ? null : (accountDepartments(user)[0] ?? null)
  const seesPresence = hospital || (hasPermission(Permissions.AttendanceDepartment) && department !== null)
  const usesDuty = hasAnyPermission(DUTY_PERMISSIONS, hasPermission)
  const approvesLeave = hasAnyPermission(LEAVE_APPROVAL_PERMISSIONS, hasPermission)
  const approvesOvertime = hasAnyPermission(OVERTIME_APPROVAL_PERMISSIONS, hasPermission)
  const requestsLeave = hasPermission(Permissions.LeaveRequest)

  const presence = useFigure(
    attendanceKeys.dashboard(department?.id ?? null, date),
    (signal) => attendanceApi.dashboard(department?.id ?? null, date, signal),
    seesPresence,
  )
  const leave = useFigure(leaveKeys.counts, (signal) => leaveApi.counts(signal), approvesLeave)
  const overtime = useFigure(overtimeKeys.pending, (signal) => overtimeApi.pending(signal), approvesOvertime)
  const duty = useFigure(dutyKeys.counts, (signal) => dutyApi.counts(signal), usesDuty)
  const mine = useFigure(leaveKeys.me(year), (signal) => leaveApi.me(year, signal), requestsLeave)

  const items: Figure[] = [
    ...(seesPresence
      ? [
          figure('Đã vào / phải điểm danh', presence, ({ totals: t }) => `${formatNumber(t.present)}/${formatNumber(t.required)}`),
          figure('Tỉ lệ có mặt', presence, (d) => formatPresenceRate(d.totals.rate)),
          figure('Đi trễ', presence, (d) => d.totals.late, true),
          figure('Chưa điểm danh', presence, (d) => d.totals.missing, true),
        ]
      : []),
    ...(approvesLeave ? [figure('Đơn nghỉ phép chờ tôi duyệt', leave, (d) => d.awaitingMe, true)] : []),
    ...(approvesOvertime ? [figure('Làm thêm giờ chờ tôi duyệt', overtime, (d) => d.length, true)] : []),
    ...(usesDuty
      ? [figure('Việc lịch trực chờ tôi', duty, (d) => d.swapsToAnswer + d.swapsToApprove + d.rostersToApprove, true)]
      : []),
    ...(requestsLeave ? [figure('Phép năm còn lại của tôi', mine, (d) => formatDays(d.balance.remainingDays))] : []),
  ]
  return <OverviewFigures items={items} note={seesPresence ? `Điểm danh hôm nay: ${department?.name ?? 'toàn viện'}.` : undefined} />
}

export function MeetingFigures() {
  const { hasPermission } = useAuth()
  const query = useFigure(meetingKeys.counts, (signal) => meetingsApi.counts(signal))
  return (
    <OverviewFigures
      items={[
        figure('Cuộc họp hôm nay', query, (d) => d.today),
        figure('Lời mời chưa trả lời', query, (d) => d.pendingInvitations, true),
        figure('Việc sau họp cần làm', query, (d) => d.tasksToDo, true),
        ...(hasPermission(Permissions.MeetingsManage) ? [figure('Đặt phòng chờ duyệt', query, (d) => d.roomRequests, true)] : []),
      ]}
    />
  )
}

export function DocumentFigures() {
  const query = useFigure(documentKeys.summary, (signal) => documentsApi.summary(signal))
  return <OverviewFigures items={[figure('Hồ sơ chờ tôi xử lý', query, (d) => d.todo, true)]} />
}
