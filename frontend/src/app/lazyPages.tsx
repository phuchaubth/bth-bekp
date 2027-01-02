import { Spin } from 'antd'
import { lazy, Suspense, type ReactNode } from 'react'

// Các trang chức năng được tải khi cần (giảm dung lượng tải lần đầu).
export const AccountPage = lazy(() => import('../features/account/AccountPage').then((m) => ({ default: m.AccountPage })))
export const DepartmentsPage = lazy(() =>
  import('../features/admin/departments/DepartmentsPage').then((m) => ({ default: m.DepartmentsPage })),
)
export const RolesPage = lazy(() => import('../features/admin/roles/RolesPage').then((m) => ({ default: m.RolesPage })))
export const PatientsPage = lazy(() => import('../features/patients/PatientsPage').then((m) => ({ default: m.PatientsPage })))
export const PatientIntakePage = lazy(() =>
  import('../features/patients/PatientIntakePage').then((m) => ({ default: m.PatientIntakePage })),
)
export const PatientProfilePage = lazy(() =>
  import('../features/patients/PatientProfilePage').then((m) => ({ default: m.PatientProfilePage })),
)
export const ConsentFormsPage = lazy(() =>
  import('../features/consents/ConsentFormsPage').then((m) => ({ default: m.ConsentFormsPage })),
)
export const ConsentFormCreatePage = lazy(() =>
  import('../features/consents/ConsentFormCreatePage').then((m) => ({ default: m.ConsentFormCreatePage })),
)
export const ConsentFormDetailPage = lazy(() =>
  import('../features/consents/ConsentFormDetailPage').then((m) => ({ default: m.ConsentFormDetailPage })),
)
export const ConsentTemplatesPage = lazy(() =>
  import('../features/templates/ConsentTemplatesPage').then((m) => ({ default: m.ConsentTemplatesPage })),
)
export const ConsentTemplateDetailPage = lazy(() =>
  import('../features/templates/ConsentTemplateDetailPage').then((m) => ({ default: m.ConsentTemplateDetailPage })),
)
export const SigningKioskPage = lazy(() =>
  import('../features/signing/SigningKioskPage').then((m) => ({ default: m.SigningKioskPage })),
)
export const RemoteSigningPage = lazy(() =>
  import('../features/signing/RemoteSigningPage').then((m) => ({ default: m.RemoteSigningPage })),
)
export const KioskPage = lazy(() => import('../features/kiosk/KioskPage').then((m) => ({ default: m.KioskPage })))
export const ExportsPage = lazy(() => import('../features/exports/ExportsPage').then((m) => ({ default: m.ExportsPage })))
export const EmrFilingPage = lazy(() => import('../features/emr/EmrFilingPage').then((m) => ({ default: m.EmrFilingPage })))
export const EmrPlacesPage = lazy(() => import('../features/emr/EmrPlacesPage').then((m) => ({ default: m.EmrPlacesPage })))
export const PdfExportPage = lazy(() => import('../features/exports/PdfExportPage').then((m) => ({ default: m.PdfExportPage })))
export const ReportsPage = lazy(() => import('../features/reports/ReportsPage').then((m) => ({ default: m.ReportsPage })))
export const SampleRegistrationsPage = lazy(() =>
  import('../features/samples/SampleRegistrationsPage').then((m) => ({ default: m.SampleRegistrationsPage })),
)
export const SampleRegistrationFormPage = lazy(() =>
  import('../features/samples/SampleRegistrationFormPage').then((m) => ({ default: m.SampleRegistrationFormPage })),
)
export const SampleRegistrationDetailPage = lazy(() =>
  import('../features/samples/SampleRegistrationDetailPage').then((m) => ({ default: m.SampleRegistrationDetailPage })),
)
export const SampleUnitsPage = lazy(() => import('../features/samples/SampleUnitsPage').then((m) => ({ default: m.SampleUnitsPage })))
export const SampleReceivePage = lazy(() =>
  import('../features/samples/SampleReceivePage').then((m) => ({ default: m.SampleReceivePage })),
)
export const AssessmentsPage = lazy(() =>
  import('../features/assessments/AssessmentsPage').then((m) => ({ default: m.AssessmentsPage })),
)
export const AssessmentCreatePage = lazy(() =>
  import('../features/assessments/AssessmentCreatePage').then((m) => ({ default: m.AssessmentCreatePage })),
)
export const AssessmentDetailPage = lazy(() =>
  import('../features/assessments/AssessmentDetailPage').then((m) => ({ default: m.AssessmentDetailPage })),
)
export const NursingReportPage = lazy(() =>
  import('../features/nursing/NursingReportPage').then((m) => ({ default: m.NursingReportPage })),
)
export const NursingDashboardPage = lazy(() =>
  import('../features/nursing/NursingDashboardPage').then((m) => ({ default: m.NursingDashboardPage })),
)
export const NursingDelegationsPage = lazy(() =>
  import('../features/nursing/NursingDelegationsPage').then((m) => ({ default: m.NursingDelegationsPage })),
)
export const QcBooksPage = lazy(() => import('../features/qc/QcBooksPage').then((m) => ({ default: m.QcBooksPage })))
export const QcBookPage = lazy(() => import('../features/qc/QcBookPage').then((m) => ({ default: m.QcBookPage })))
export const QcCatalogPage = lazy(() => import('../features/qc/QcCatalogPage').then((m) => ({ default: m.QcCatalogPage })))
export const QcDashboardPage = lazy(() => import('../features/qc/QcDashboardPage').then((m) => ({ default: m.QcDashboardPage })))
export const CriticalSentPage = lazy(() =>
  import('../features/critical/CriticalSentPage').then((m) => ({ default: m.CriticalSentPage })),
)
export const CriticalReceivedPage = lazy(() =>
  import('../features/critical/CriticalReceivedPage').then((m) => ({ default: m.CriticalReceivedPage })),
)
export const CriticalRecordPage = lazy(() =>
  import('../features/critical/CriticalRecordPage').then((m) => ({ default: m.CriticalRecordPage })),
)
export const CriticalDetailPage = lazy(() =>
  import('../features/critical/CriticalDetailPage').then((m) => ({ default: m.CriticalDetailPage })),
)
export const CriticalDashboardPage = lazy(() =>
  import('../features/critical/CriticalDashboardPage').then((m) => ({ default: m.CriticalDashboardPage })),
)
export const CriticalLogbookPage = lazy(() =>
  import('../features/critical/CriticalLogbookPage').then((m) => ({ default: m.CriticalLogbookPage })),
)
export const CriticalSettingsPage = lazy(() =>
  import('../features/critical/CriticalSettingsPage').then((m) => ({ default: m.CriticalSettingsPage })),
)
export const CriticalScreenPage = lazy(() =>
  import('../features/critical/CriticalScreenPage').then((m) => ({ default: m.CriticalScreenPage })),
)
export const AssetsPage = lazy(() => import('../features/equipment/AssetsPage').then((m) => ({ default: m.AssetsPage })))
export const AssetDetailPage = lazy(() =>
  import('../features/equipment/AssetDetailPage').then((m) => ({ default: m.AssetDetailPage })),
)
export const AssetCodePage = lazy(() => import('../features/equipment/AssetCodePage').then((m) => ({ default: m.AssetCodePage })))
export const AssetLabelsPage = lazy(() =>
  import('../features/equipment/AssetLabelsPage').then((m) => ({ default: m.AssetLabelsPage })),
)
export const RepairsPage = lazy(() => import('../features/equipment/RepairsPage').then((m) => ({ default: m.RepairsPage })))
export const RepairDetailPage = lazy(() =>
  import('../features/equipment/RepairDetailPage').then((m) => ({ default: m.RepairDetailPage })),
)
export const MaintenancePage = lazy(() =>
  import('../features/equipment/MaintenancePage').then((m) => ({ default: m.MaintenancePage })),
)
export const EquipmentDashboardPage = lazy(() =>
  import('../features/equipment/EquipmentDashboardPage').then((m) => ({ default: m.EquipmentDashboardPage })),
)
export const InspectionsPage = lazy(() =>
  import('../features/equipment/InspectionsPage').then((m) => ({ default: m.InspectionsPage })),
)
export const MaintenanceOrderPage = lazy(() =>
  import('../features/equipment/MaintenanceOrderPage').then((m) => ({ default: m.MaintenanceOrderPage })),
)
export const InventoryPage = lazy(() => import('../features/equipment/InventoryPage').then((m) => ({ default: m.InventoryPage })))
export const TransfersPage = lazy(() => import('../features/equipment/TransfersPage').then((m) => ({ default: m.TransfersPage })))
export const DisposalsPage = lazy(() => import('../features/equipment/DisposalsPage').then((m) => ({ default: m.DisposalsPage })))
export const DisposalDetailPage = lazy(() =>
  import('../features/equipment/DisposalDetailPage').then((m) => ({ default: m.DisposalDetailPage })),
)
export const DisposalReportPage = lazy(() =>
  import('../features/equipment/DisposalReportPage').then((m) => ({ default: m.DisposalReportPage })),
)
export const TransferDetailPage = lazy(() =>
  import('../features/equipment/TransferDetailPage').then((m) => ({ default: m.TransferDetailPage })),
)
export const TransferReportPage = lazy(() =>
  import('../features/equipment/TransferReportPage').then((m) => ({ default: m.TransferReportPage })),
)
export const InventoryAuditPage = lazy(() =>
  import('../features/equipment/InventoryAuditPage').then((m) => ({ default: m.InventoryAuditPage })),
)
export const InventoryReportPage = lazy(() =>
  import('../features/equipment/InventoryReportPage').then((m) => ({ default: m.InventoryReportPage })),
)
export const DepreciationPage = lazy(() =>
  import('../features/equipment/DepreciationPage').then((m) => ({ default: m.DepreciationPage })),
)
export const EquipmentCatalogPage = lazy(() =>
  import('../features/equipment/EquipmentCatalogPage').then((m) => ({ default: m.EquipmentCatalogPage })),
)
export const HisAccountsPage = lazy(() =>
  import('../features/admin/hisAccounts/HisAccountsPage').then((m) => ({ default: m.HisAccountsPage })),
)
export const AnnouncementsPage = lazy(() =>
  import('../features/announcements/AnnouncementsPage').then((m) => ({ default: m.AnnouncementsPage })),
)
export const TestAssignmentsPage = lazy(() =>
  import('../features/testing/TestAssignmentsPage').then((m) => ({ default: m.TestAssignmentsPage })),
)
export const MyTestAssignmentsPage = lazy(() =>
  import('../features/testing/MyTestAssignmentsPage').then((m) => ({ default: m.MyTestAssignmentsPage })),
)
export const AuditLogsPage = lazy(() => import('../features/audit/AuditLogsPage').then((m) => ({ default: m.AuditLogsPage })))
export const SettingsPage = lazy(() => import('../features/admin/settings/SettingsPage').then((m) => ({ default: m.SettingsPage })))
export const MaintenanceSettingsPage = lazy(() =>
  import('../features/admin/maintenance/MaintenanceSettingsPage').then((m) => ({ default: m.MaintenanceSettingsPage })),
)
export const UsersPage = lazy(() => import('../features/admin/users/UsersPage').then((m) => ({ default: m.UsersPage })))

export function Lazy({ children }: { children: ReactNode }) {
  return <Suspense fallback={<Spin style={{ display: 'block', padding: 48 }} />}>{children}</Suspense>
}
export const MyLeavePage = lazy(() => import('../features/leave/MyLeavePage').then((m) => ({ default: m.MyLeavePage })))
export const MyAttendancePage = lazy(() =>
  import('../features/attendance/MyAttendancePage').then((m) => ({ default: m.MyAttendancePage })),
)
export const AttendanceSheetPage = lazy(() =>
  import('../features/attendance/AttendanceSheetPage').then((m) => ({ default: m.AttendanceSheetPage })),
)
export const AttendanceSummaryPage = lazy(() =>
  import('../features/attendance/AttendanceSummaryPage').then((m) => ({ default: m.AttendanceSummaryPage })),
)
export const AttendanceCatalogPage = lazy(() =>
  import('../features/attendance/AttendanceCatalogPage').then((m) => ({ default: m.AttendanceCatalogPage })),
)
export const PunchPage = lazy(() => import('../features/attendance/PunchPage').then((m) => ({ default: m.PunchPage })))
export const PunchBoardPage = lazy(() => import('../features/attendance/PunchBoardPage').then((m) => ({ default: m.PunchBoardPage })))
export const PunchSettingsPage = lazy(() =>
  import('../features/attendance/PunchSettingsPage').then((m) => ({ default: m.PunchSettingsPage })),
)
export const AttendanceStationPage = lazy(() =>
  import('../features/attendance/AttendanceStationPage').then((m) => ({ default: m.AttendanceStationPage })),
)
// Lịch trực (quyết định 81c).
export const DutyRosterPage = lazy(() => import('../features/duty/DutyRosterPage').then((m) => ({ default: m.DutyRosterPage })))
// Làm thêm giờ (quyết định 81d).
export const SigningTimeApprovalsPage = lazy(() =>
  import('../features/signingTimes/SigningTimeApprovalsPage').then((m) => ({ default: m.SigningTimeApprovalsPage })),
)
export const OvertimePage = lazy(() => import('../features/overtime/OvertimePage').then((m) => ({ default: m.OvertimePage })))
export const BonusPage = lazy(() => import('../features/bonus/BonusPage').then((m) => ({ default: m.BonusPage })))
export const LeaveApprovalsPage = lazy(() =>
  import('../features/leave/LeaveApprovalsPage').then((m) => ({ default: m.LeaveApprovalsPage })),
)
export const LeaveStaffPage = lazy(() => import('../features/leave/LeaveStaffPage').then((m) => ({ default: m.LeaveStaffPage })))
export const LeaveRequestPage = lazy(() => import('../features/leave/LeaveRequestPage').then((m) => ({ default: m.LeaveRequestPage })))
export const HelpPage = lazy(() => import('../features/help/HelpPage').then((m) => ({ default: m.HelpPage })))
// Phòng họp (quyết định 85a).
export const MyMeetingsPage = lazy(() => import('../features/meetings/MyMeetingsPage').then((m) => ({ default: m.MyMeetingsPage })))
export const MeetingTasksPage = lazy(() => import('../features/meetings/MeetingTasksPage').then((m) => ({ default: m.MeetingTasksPage })))
export const MeetingFormPage = lazy(() => import('../features/meetings/MeetingFormPage').then((m) => ({ default: m.MeetingFormPage })))
export const MeetingDetailPage = lazy(() =>
  import('../features/meetings/MeetingDetailPage').then((m) => ({ default: m.MeetingDetailPage })),
)
export const RoomSchedulePage = lazy(() => import('../features/meetings/RoomSchedulePage').then((m) => ({ default: m.RoomSchedulePage })))
export const RoomRequestsPage = lazy(() => import('../features/meetings/RoomRequestsPage').then((m) => ({ default: m.RoomRequestsPage })))
export const MeetingCheckInPage = lazy(() =>
  import('../features/meetings/MeetingCheckInPage').then((m) => ({ default: m.MeetingCheckInPage })),
)
export const MeetingCodePage = lazy(() => import('../features/meetings/MeetingCodePage').then((m) => ({ default: m.MeetingCodePage })))
export const MeetingScreenPage = lazy(() =>
  import('../features/meetings/MeetingScreenPage').then((m) => ({ default: m.MeetingScreenPage })),
)
export const DocumentsPage = lazy(() => import('../features/documents/DocumentsPage').then((m) => ({ default: m.DocumentsPage })))
export const DocumentDetailPage = lazy(() =>
  import('../features/documents/DocumentDetailPage').then((m) => ({ default: m.DocumentDetailPage })),
)
export const MeetingCatalogPage = lazy(() =>
  import('../features/meetings/MeetingCatalogPage').then((m) => ({ default: m.MeetingCatalogPage })),
)
