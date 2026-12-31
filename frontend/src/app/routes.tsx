import type { ReactNode } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import {
  RedirectDisplayAccount,
  RedirectKioskAccount,
  RedirectSampleUnitAccount,
  RedirectStationAccount,
  RequireAuth,
  RequirePermission,
} from '../auth/guards'
import { FORCED_PASSWORD_CHANGE_PATH, KIOSK_PATH, LOGIN_PATH } from '../auth/paths'
import { AppLayout } from '../components/layout/AppLayout'
import { MaintenanceGate } from '../components/MaintenanceGate'
import { PagePlaceholder } from '../components/PagePlaceholder'
import { DashboardPage } from '../features/dashboard/DashboardPage'
import { ErrorPage } from '../pages/ErrorPage'
import { ForcedChangePasswordPage } from '../pages/ForcedChangePasswordPage'
import { LoginPage } from '../pages/LoginPage'
import { NotFoundPage } from '../pages/NotFoundPage'
import { DOCUMENT_PERMISSIONS, LEAVE_PERMISSIONS, MEETING_PARTICIPANT_PERMISSIONS, MEETING_PERMISSIONS, flattenNavItems } from './navigation'
import { Permissions, STAFF_ACCESS } from '../auth/permissions'
import {
  AnnouncementsPage,
  AccountPage,
  AssetCodePage,
  AssetDetailPage,
  AssetLabelsPage,
  AssetsPage,
  AuditLogsPage,
  ConsentFormCreatePage,
  ConsentFormDetailPage,
  ConsentFormsPage,
  ConsentTemplateDetailPage,
  ConsentTemplatesPage,
  CriticalDashboardPage,
  CriticalDetailPage,
  CriticalLogbookPage,
  CriticalReceivedPage,
  CriticalRecordPage,
  CriticalScreenPage,
  CriticalSentPage,
  CriticalSettingsPage,
  DepartmentsPage,
  DepreciationPage,
  DisposalDetailPage,
  DisposalReportPage,
  DisposalsPage,
  EmrFilingPage,
  EmrPlacesPage,
  EquipmentCatalogPage,
  EquipmentDashboardPage,
  HelpPage,
  HisAccountsPage,
  InspectionsPage,
  InventoryAuditPage,
  InventoryPage,
  InventoryReportPage,
  ExportsPage,
  KioskPage,
  AttendanceCatalogPage,
  AttendanceSheetPage,
  AttendanceStationPage,
  AttendanceSummaryPage,
  BonusPage,
  DutyRosterPage,
  LeaveApprovalsPage,
  LeaveRequestPage,
  LeaveStaffPage,
  Lazy,
  MaintenanceOrderPage,
  MaintenancePage,
  MaintenanceSettingsPage,
  DocumentDetailPage,
  DocumentsPage,
  MeetingCatalogPage,
  MeetingCheckInPage,
  MeetingCodePage,
  MeetingDetailPage,
  MeetingFormPage,
  MyAttendancePage,
  MyLeavePage,
  OvertimePage,
  SigningTimeApprovalsPage,
  MeetingScreenPage,
  MeetingTasksPage,
  MyMeetingsPage,
  MyTestAssignmentsPage,
  NursingDashboardPage,
  NursingDelegationsPage,
  NursingReportPage,
  PatientIntakePage,
  PatientProfilePage,
  PatientsPage,
  PdfExportPage,
  PunchBoardPage,
  PunchPage,
  PunchSettingsPage,
  QcBookPage,
  QcBooksPage,
  QcCatalogPage,
  QcDashboardPage,
  RemoteSigningPage,
  RepairDetailPage,
  RepairsPage,
  ReportsPage,
  RolesPage,
  RoomRequestsPage,
  RoomSchedulePage,
  AssessmentCreatePage,
  AssessmentDetailPage,
  AssessmentsPage,
  SampleRegistrationDetailPage,
  SampleRegistrationFormPage,
  SampleRegistrationsPage,
  SampleReceivePage,
  SampleUnitsPage,
  SettingsPage,
  SigningKioskPage,
  TestAssignmentsPage,
  TransferDetailPage,
  TransferReportPage,
  TransfersPage,
  UsersPage,
} from './lazyPages'
import { SIGNING_PATH } from '../features/signing/signingSession'
import { REMOTE_SIGNING_PATH } from '../api/remoteSigning'
import { SCREEN_PATH, SCREEN_PERMISSIONS } from '../features/critical/criticalUtils'
import { ASSET_CODE_PATH, ASSET_LABELS_PATH } from '../api/equipment'
import { EQUIPMENT_PERMISSIONS, EQUIPMENT_STAFF_PERMISSIONS } from '../features/equipment/equipmentAccess'
import { STATION_PATH } from '../features/attendance/punchDevice'
import { MEETING_CODE_ROUTE, MEETING_SCREEN_PATH } from '../features/meetings/meetingCheckIn'
import {
  ASSESSMENT_CREATE_PATH,
  ASSESSMENT_LIST_PATH,
  ASSESSMENT_PERMISSIONS,
  ASSESSMENT_RECORD_PERMISSIONS,
} from '../features/assessments/assessmentAccess'
import { INPATIENT_FORMS_PATH, OUTPATIENT_FORMS_PATH } from '../features/consents/formPaths'
import { EMR_FILING_PATH, EMR_PLACES_PATH } from '../features/emr/emrAccess'
import { SIGNING_TIME_PATH } from '../features/signingTimes/signingTimeAccess'
import { SAMPLE_LIST_PATH, SAMPLE_PERMISSIONS, SAMPLE_RECEIVE_PATH, SAMPLE_UNITS_PATH } from '../features/samples/sampleAccess'

/** Trang đã hoàn thành; các mục menu còn lại hiển thị trang "đang phát triển". */
const implementedPages: Record<string, ReactNode> = {
  // Cùng một trang ở hai mục menu (quyết định 202): khóa khác nhau để bộ lọc, khung chép của danh sách này không sang danh sách kia.
  [OUTPATIENT_FORMS_PATH]: <ConsentFormsPage key="ngoai-tru" />,
  [INPATIENT_FORMS_PATH]: <ConsentFormsPage key="noi-tru" inpatient />,
  '/mau-phieu': <ConsentTemplatesPage />,
  '/nguoi-benh': <PatientsPage />,
  '/xuat-du-lieu': <ExportsPage />,
  '/xuat-pdf': <PdfExportPage />,
  [EMR_FILING_PATH]: <EmrFilingPage />,
  '/bao-cao': <ReportsPage />,
  [ASSESSMENT_LIST_PATH]: <AssessmentsPage />,
  [SIGNING_TIME_PATH]: <SigningTimeApprovalsPage />,
  [SAMPLE_LIST_PATH]: <SampleRegistrationsPage />,
  [SAMPLE_UNITS_PATH]: <SampleUnitsPage />,
  [SAMPLE_RECEIVE_PATH]: <SampleReceivePage />,
  '/nhat-ky': <AuditLogsPage />,
  '/dieu-duong/bao-cao-khoa': <NursingReportPage />,
  '/dieu-duong/dashboard': <NursingDashboardPage />,
  '/dieu-duong/uy-quyen': <NursingDelegationsPage />,
  '/noi-kiem/so': <QcBooksPage />,
  '/noi-kiem/dashboard': <QcDashboardPage />,
  '/noi-kiem/danh-muc': <QcCatalogPage />,
  '/ket-qua-nguy-cap/khoa-bao': <CriticalSentPage />,
  '/ket-qua-nguy-cap/khoa-nhan': <CriticalReceivedPage />,
  '/ket-qua-nguy-cap/so': <CriticalLogbookPage />,
  '/ket-qua-nguy-cap/dashboard': <CriticalDashboardPage />,
  '/ket-qua-nguy-cap/danh-muc': <CriticalSettingsPage />,
  '/thiet-bi/dashboard': <EquipmentDashboardPage />,
  '/thiet-bi/tai-san': <AssetsPage />,
  '/thiet-bi/sua-chua': <RepairsPage />,
  '/thiet-bi/bao-tri': <MaintenancePage />,
  '/thiet-bi/kiem-dinh': <InspectionsPage />,
  '/thiet-bi/kiem-ke': <InventoryPage />,
  '/thiet-bi/dieu-chuyen': <TransfersPage />,
  '/thiet-bi/thanh-ly': <DisposalsPage />,
  '/thiet-bi/hao-mon': <DepreciationPage />,
  '/thiet-bi/danh-muc': <EquipmentCatalogPage />,
  '/cham-cong/diem-danh': <PunchPage />,
  '/cham-cong/theo-doi-diem-danh': <PunchBoardPage />,
  '/cham-cong/cai-dat-diem-danh': <PunchSettingsPage />,
  '/cham-cong/cua-toi': <MyAttendancePage />,
  '/cham-cong/lich-truc': <DutyRosterPage />,
  '/cham-cong/lam-them-gio': <OvertimePage />,
  '/cham-cong/thu-nhap-tang-them': <BonusPage />,
  '/cham-cong/bang': <AttendanceSheetPage />,
  '/cham-cong/tong-hop': <AttendanceSummaryPage />,
  '/cham-cong/danh-muc': <AttendanceCatalogPage />,
  '/nghi-phep/don-cua-toi': <MyLeavePage />,
  '/nghi-phep/duyet': <LeaveApprovalsPage />,
  '/nghi-phep/phep-nam': <LeaveStaffPage />,
  '/phong-hop/cua-toi': <MyMeetingsPage />,
  '/phong-hop/viec-sau-hop': <MeetingTasksPage />,
  '/phong-hop/lich-phong': <RoomSchedulePage />,
  '/phong-hop/diem-danh': <MeetingCheckInPage />,
  '/phong-hop/duyet-phong': <RoomRequestsPage />,
  '/phong-hop/danh-muc': <MeetingCatalogPage />,
  '/trinh-ky': <DocumentsPage />,
  '/quan-tri/nguoi-dung': <UsersPage />,
  '/quan-tri/vai-tro': <RolesPage />,
  '/quan-tri/khoa-phong': <DepartmentsPage />,
  '/quan-tri/cau-hinh': <SettingsPage />,
  '/quan-tri/bao-tri': <MaintenanceSettingsPage />,
  '/quan-tri/thong-bao': <AnnouncementsPage />,
  '/quan-tri/tai-khoan-his': <HisAccountsPage />,
  '/quan-tri/kiem-thu': <TestAssignmentsPage />,
  '/ho-tro': <HelpPage />,
}

const featureRoutes: RouteObject[] = flattenNavItems()
  .filter((item) => item.path !== '/')
  .map((item) => ({
    path: item.path.slice(1),
    element: (
      <RequirePermission permission={item.permission}>
        {implementedPages[item.path] ? (
          <Lazy>{implementedPages[item.path]}</Lazy>
        ) : (
          <PagePlaceholder title={item.label} sprint={item.sprint} />
        )}
      </RequirePermission>
    ),
  }))

/** Các trang (đều nằm dưới màn hình bảo trì). */
const pageRoutes: RouteObject[] = [
  { path: LOGIN_PATH, element: <LoginPage />, errorElement: <ErrorPage /> },
  // Chế độ ký trên điện thoại: không dùng phiên đăng nhập (chỉ có token phiên ký), không có menu.
  {
    path: SIGNING_PATH,
    element: (
      <Lazy>
        <SigningKioskPage />
      </Lazy>
    ),
    errorElement: <ErrorPage />,
  },
  // Ký trên điện thoại riêng của người bệnh qua mã QR (quyết định 32): không đăng nhập, mở bằng ngày sinh của người bệnh.
  {
    path: REMOTE_SIGNING_PATH,
    element: (
      <Lazy>
        <RemoteSigningPage />
      </Lazy>
    ),
    errorElement: <ErrorPage />,
  },
  // Kiosk người bệnh tự làm phiếu (quyết định 24): toàn màn hình, không có menu.
  {
    path: KIOSK_PATH,
    element: (
      <RequireAuth>
        <RequirePermission permission={Permissions.KioskUse}>
          <Lazy>
            <KioskPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Màn hình theo dõi kết quả nguy cấp tại khoa (quyết định 60): toàn màn hình, không có menu; tài khoản màn hình theo dõi
  // mở trang nào cũng được chuyển về đây.
  {
    path: SCREEN_PATH,
    element: (
      <RequireAuth>
        <RequirePermission permission={SCREEN_PERMISSIONS}>
          <Lazy>
            <CriticalScreenPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Màn hình điểm danh tại khoa (quyết định 81b): mã QR toàn màn hình, không có menu; tài khoản màn hình điểm danh mở trang nào cũng
  // được chuyển về đây.
  {
    path: STATION_PATH,
    element: (
      <RequireAuth>
        <RequirePermission permission={Permissions.AttendanceStation}>
          <Lazy>
            <AttendanceStationPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Màn hình đặt tại phòng họp (quyết định 85b): lịch trong ngày và mã QR điểm danh toàn màn hình, không có menu; tài khoản màn hình
  // phòng họp mở trang nào cũng được chuyển về đây.
  {
    path: MEETING_SCREEN_PATH,
    element: (
      <RequireAuth>
        <RequirePermission permission={Permissions.MeetingsScreen}>
          <Lazy>
            <MeetingScreenPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Mã điểm danh của cuộc họp trên máy chiếu (quyết định 85b): toàn màn hình; máy chủ chỉ cho người tổ chức, thư ký.
  {
    path: MEETING_CODE_ROUTE,
    element: (
      <RequireAuth>
        <RequirePermission permission={MEETING_PARTICIPANT_PERMISSIONS}>
          <Lazy>
            <MeetingCodePage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // In tem QR thiết bị CNTT (quyết định 70): khổ A4, không có menu để in đúng khổ.
  {
    path: ASSET_LABELS_PATH,
    element: (
      <RequireAuth>
        <RequirePermission permission={Permissions.EquipmentManage}>
          <Lazy>
            <AssetLabelsPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Hồ sơ thanh lý thiết bị CNTT: khổ A4, không có menu để in.
  {
    path: '/thiet-bi/thanh-ly/:id/ho-so',
    element: (
      <RequireAuth>
        <RequirePermission permission={EQUIPMENT_STAFF_PERMISSIONS}>
          <Lazy>
            <DisposalReportPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Phiếu điều chuyển, biên bản bàn giao thiết bị CNTT: khổ A4, không có menu để in.
  {
    path: '/thiet-bi/dieu-chuyen/:id/bien-ban',
    element: (
      <RequireAuth>
        <RequirePermission permission={EQUIPMENT_PERMISSIONS}>
          <Lazy>
            <TransferReportPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  // Biên bản kiểm kê thiết bị CNTT: khổ A4, không có menu để in.
  {
    path: '/thiet-bi/kiem-ke/:id/bien-ban',
    element: (
      <RequireAuth>
        <RequirePermission permission={EQUIPMENT_STAFF_PERMISSIONS}>
          <Lazy>
            <InventoryReportPage />
          </Lazy>
        </RequirePermission>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  {
    path: FORCED_PASSWORD_CHANGE_PATH,
    element: (
      <RequireAuth allowPasswordChange>
        <ForcedChangePasswordPage />
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
  },
  {
    path: '/',
    element: (
      <RequireAuth>
        <RedirectKioskAccount>
          <RedirectDisplayAccount>
            <RedirectStationAccount>
              <AppLayout />
            </RedirectStationAccount>
          </RedirectDisplayAccount>
        </RedirectKioskAccount>
      </RequireAuth>
    ),
    errorElement: <ErrorPage />,
    children: [
      // Tài khoản đơn vị gửi mẫu (quyết định 118) không có trang Tổng quan: vào thẳng danh sách phiếu đăng ký.
      {
        index: true,
        element: (
          <RedirectSampleUnitAccount>
            <DashboardPage />
          </RedirectSampleUnitAccount>
        ),
      },
      {
        path: 'tai-khoan',
        element: (
          <Lazy>
            <AccountPage />
          </Lazy>
        ),
      },
      // Việc kiểm thử của tôi (quyết định 49): mọi nhân viên mở được, chỉ thấy việc được phân công cho mình.
      {
        path: 'kiem-thu',
        element: (
          <RequirePermission permission={STAFF_ACCESS}>
            <Lazy>
              <MyTestAssignmentsPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      ...featureRoutes,
      // Quyết định 58: trang Tổng hợp hằng ngày gộp vào Dashboard điều dưỡng (thẻ Bảng tổng hợp, mở sẵn). Đường dẫn cũ đã lưu
      // trên trình duyệt, trong tài liệu chuyển sang Dashboard; trang Dashboard tự kiểm tra quyền.
      { path: 'dieu-duong/tong-hop', element: <Navigate to="/dieu-duong/dashboard" replace /> },
      {
        path: `${OUTPATIENT_FORMS_PATH.slice(1)}/tao-moi`,
        element: (
          <RequirePermission permission={Permissions.ConsentsCreate}>
            <Lazy>
              <ConsentFormCreatePage key="ngoai-tru" />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: `${INPATIENT_FORMS_PATH.slice(1)}/tao-moi`,
        element: (
          <RequirePermission permission={Permissions.ConsentsCreate}>
            <Lazy>
              <ConsentFormCreatePage key="noi-tru" inpatient />
            </Lazy>
          </RequirePermission>
        ),
      },
      // Trang phiếu ở cả hai đường dẫn, không đặt khóa riêng: trang tự sửa địa chỉ theo mẫu của phiếu mà không dựng lại, không tải lại
      // phiếu (quyết định 202).
      ...[OUTPATIENT_FORMS_PATH, INPATIENT_FORMS_PATH].map((path) => ({
        path: `${path.slice(1)}/:id`,
        element: (
          <RequirePermission permission={Permissions.ConsentsRead}>
            <Lazy>
              <ConsentFormDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      })),
      // Phiếu nhận định ban đầu ngoại trú (quyết định 137, 165): điều dưỡng, bác sĩ lập phiếu của mình; trang phiếu cho cả người chỉ xem. Máy chủ kiểm tra lại.
      {
        path: ASSESSMENT_CREATE_PATH.slice(1),
        element: (
          <RequirePermission permission={ASSESSMENT_RECORD_PERMISSIONS}>
            <Lazy>
              <AssessmentCreatePage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: `${ASSESSMENT_LIST_PATH.slice(1)}/:id`,
        element: (
          <RequirePermission permission={ASSESSMENT_PERMISSIONS}>
            <Lazy>
              <AssessmentDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      // Gửi mẫu cận lâm sàng (quyết định 118): tài khoản đơn vị lập, sửa phiếu; chi tiết phiếu cho cả đơn vị và bệnh viện. Máy chủ kiểm
      // tra phiếu thuộc đơn vị nào.
      ...['tao-moi', ':id/sua'].map((path) => ({
        path: `${SAMPLE_LIST_PATH.slice(1)}/${path}`,
        element: (
          <RequirePermission permission={Permissions.SamplesRegister}>
            <Lazy>
              <SampleRegistrationFormPage />
            </Lazy>
          </RequirePermission>
        ),
      })),
      {
        path: `${SAMPLE_LIST_PATH.slice(1)}/:id`,
        element: (
          <RequirePermission permission={SAMPLE_PERMISSIONS}>
            <Lazy>
              <SampleRegistrationDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      // Đứng trước 'mau-phieu/:id' cho dễ đọc; React Router luôn chọn đường dẫn cố định trước tham số.
      {
        path: EMR_PLACES_PATH.slice(1),
        element: (
          <RequirePermission permission={Permissions.TemplatesManage}>
            <Lazy>
              <EmrPlacesPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'mau-phieu/:id',
        element: (
          <RequirePermission permission={Permissions.TemplatesRead}>
            <Lazy>
              <ConsentTemplateDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'nguoi-benh/tiep-nhan',
        element: (
          <RequirePermission permission={Permissions.PatientsManage}>
            <Lazy>
              <PatientIntakePage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'noi-kiem/so/:id',
        element: (
          <RequirePermission permission={[Permissions.QcRecord, Permissions.QcReview]}>
            <Lazy>
              <QcBookPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'ket-qua-nguy-cap/ghi',
        element: (
          <RequirePermission permission={Permissions.CriticalRecord}>
            <Lazy>
              <CriticalRecordPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'ket-qua-nguy-cap/ho-so/:id',
        element: (
          <RequirePermission
            permission={[Permissions.CriticalRecord, Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.CriticalMonitor]}
          >
            <Lazy>
              <CriticalDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'thiet-bi/tai-san/:id',
        element: (
          <RequirePermission permission={EQUIPMENT_PERMISSIONS}>
            <Lazy>
              <AssetDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'thiet-bi/sua-chua/:id',
        element: (
          <RequirePermission permission={EQUIPMENT_PERMISSIONS}>
            <Lazy>
              <RepairDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'thiet-bi/bao-tri/:id',
        element: (
          <RequirePermission permission={EQUIPMENT_PERMISSIONS}>
            <Lazy>
              <MaintenanceOrderPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'thiet-bi/thanh-ly/:id',
        element: (
          <RequirePermission permission={EQUIPMENT_STAFF_PERMISSIONS}>
            <Lazy>
              <DisposalDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'thiet-bi/dieu-chuyen/:id',
        element: (
          <RequirePermission permission={EQUIPMENT_PERMISSIONS}>
            <Lazy>
              <TransferDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'thiet-bi/kiem-ke/:id',
        element: (
          <RequirePermission permission={EQUIPMENT_STAFF_PERMISSIONS}>
            <Lazy>
              <InventoryAuditPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      // Mã QR trên tem: …/thiet-bi/ma?ma=MÃ (mã có thể chứa "/", nên ở tham số), tra mã rồi mở hồ sơ.
      {
        path: ASSET_CODE_PATH.slice(1),
        element: (
          <RequirePermission permission={EQUIPMENT_PERMISSIONS}>
            <Lazy>
              <AssetCodePage />
            </Lazy>
          </RequirePermission>
        ),
      },
      // Cuộc họp (quyết định 85a): tạo, sửa, chi tiết nằm dưới "Cuộc họp của tôi"; máy chủ kiểm tra người xem được cuộc họp nào,
      // ai sửa được.
      ...['phong-hop/cua-toi/tao-moi', 'phong-hop/cua-toi/:id/sua', 'phong-hop/cua-toi/:id'].map((path) => ({
        path,
        element: (
          <RequirePermission permission={path.endsWith('tao-moi') ? MEETING_PERMISSIONS : MEETING_PARTICIPANT_PERMISSIONS}>
            <Lazy>{path.endsWith(':id') ? <MeetingDetailPage /> : <MeetingFormPage />}</Lazy>
          </RequirePermission>
        ),
      })),
      // Trình ký văn bản (quyết định 93): chi tiết hồ sơ; máy chủ kiểm tra người xem được hồ sơ nào.
      {
        path: 'trinh-ky/:id',
        element: (
          <RequirePermission permission={DOCUMENT_PERMISSIONS}>
            <Lazy>
              <DocumentDetailPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      // Đơn nghỉ phép (quyết định 78): người làm đơn, các cấp duyệt, Phòng TCCB, Giám đốc; máy chủ kiểm tra người xem được đơn nào.
      {
        path: 'nghi-phep/don/:id',
        element: (
          <RequirePermission permission={LEAVE_PERMISSIONS}>
            <Lazy>
              <LeaveRequestPage />
            </Lazy>
          </RequirePermission>
        ),
      },
      {
        path: 'nguoi-benh/:id',
        element: (
          <RequirePermission permission={Permissions.PatientsRead}>
            <Lazy>
              <PatientProfilePage />
            </Lazy>
          </RequirePermission>
        ),
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]

export const appRoutes: RouteObject[] = [
  // Chế độ bảo trì (quyết định 53): máy chủ trả 503 thì màn hình "Hệ thống đang bảo trì" che trang đang mở (kể cả kiosk, ký QR).
  { element: <MaintenanceGate />, errorElement: <ErrorPage />, children: pageRoutes },
]
