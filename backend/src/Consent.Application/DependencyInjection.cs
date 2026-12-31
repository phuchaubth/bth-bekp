using Consent.Application.Auditing;
using Consent.Application.Auth;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.CriticalResults;
using Consent.Application.OutpatientAssessments;
using Consent.Application.SampleRegistrations;
using Consent.Application.Departments;
using Consent.Application.Equipment;
using Consent.Application.Exports;
using Consent.Application.Kiosk;
using Consent.Application.Maintenance;
using Consent.Application.NursingReports;
using Consent.Application.QualityControl;
using Consent.Application.Testing;
using Consent.Application.Patients;
using Consent.Application.Personnel;
using Consent.Application.Reports;
using Consent.Application.Roles;
using Consent.Application.Settings;
using Consent.Application.Users;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Application;

public static class DependencyInjection
{
    /// <summary>Đăng ký các use case (service) và validator của tầng Application.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<AuthService>();
        services.AddSingleton<LoginGuard>();
        services.AddScoped<SignatureSpecimenService>();
        services.AddScoped<Users.AvatarService>();
        services.AddScoped<DepartmentService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<RoleService>();
        services.AddScoped<AuditLogService>();
        services.AddScoped<PatientService>();
        services.AddScoped<ConsentTemplateService>();
        services.AddScoped<ConsentFormService>();
        services.AddScoped<FormInheritanceService>();
        services.AddScoped<ConsentSigningService>();
        services.AddScoped<RemoteSigningService>();
        services.AddScoped<ConsentEncounterService>();
        services.AddScoped<PdfExportService>();
        services.AddScoped<AssessmentPdfExportService>();
        services.AddScoped<ConsentFormExportService>();
        services.AddScoped<ReportService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<OutpatientTimelineService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<PatientSourceService>();
        services.AddScoped<KioskService>();
        services.AddScoped<KioskSettingsService>();
        services.AddScoped<EncounterSettingsService>();
        services.AddScoped<DictationSettingsService>();
        services.AddScoped<FestiveThemeService>();
        services.AddScoped<OutpatientAssessments.AssessmentSettingsService>();
        services.AddScoped<NursingReportService>();
        services.AddScoped<NursingSummaryService>();
        services.AddScoped<NursingDashboardService>();
        services.AddScoped<NursingDelegationService>();
        services.AddScoped<TestAssignmentService>();
        services.AddScoped<Announcements.AnnouncementService>();
        services.AddScoped<Chat.ChatSettingsService>();
        services.AddSingleton<Chat.ChatPresence>();
        services.AddSingleton<Chat.ChatRevealGuard>();
        services.AddScoped<Chat.ChatService>();
        services.AddScoped<Chat.ChatDutyFinder>();
        services.AddScoped<Chat.ChatStaffFinder>();
        services.AddScoped<Chat.ChatEscalator>();
        services.AddScoped<Chat.CriticalChatAlerts>();
        services.AddSingleton<Chat.CriticalChatSignal>();
        services.AddScoped<HisAccounts.HisAccountService>();
        services.AddScoped<QcCatalogService>();
        services.AddScoped<QcBookService>();
        services.AddScoped<QcDashboardService>();
        services.AddScoped<CriticalSettingsService>();
        services.AddScoped<CriticalCatalogService>();
        services.AddScoped<CriticalResultService>();
        services.AddScoped<CriticalDashboardService>();
        services.AddScoped<CriticalLogbookService>();
        services.AddScoped<SampleUnitService>();
        services.AddScoped<SampleSettingsService>();
        services.AddScoped<SampleRegistrationService>();
        services.AddScoped<OutpatientAssessments.AssessmentPriorSteps>();
        services.AddScoped<OutpatientAssessmentService>();
        services.AddSingleton<OutpatientAssessments.ExaminationAlertState>();
        services.AddScoped<OutpatientAssessments.ExaminationAlertSettingsService>();
        services.AddScoped<OutpatientAssessments.ExaminationAlerts>();
        services.AddScoped<OutpatientAssessments.NurseAssessmentAlertSettingsService>();
        services.AddScoped<OutpatientAssessments.NurseAssessmentAlerts>();
        services.AddScoped<SigningTimes.SigningTimeSettingsService>();
        services.AddScoped<SigningTimes.SigningOrderRules>();
        services.AddScoped<SigningTimes.ApprovedSigningTimes>();
        services.AddScoped<SigningTimes.SigningTimeService>();
        services.AddScoped<Emr.EmrContacts>();
        services.AddScoped<Emr.EmrSettingsService>();
        services.AddScoped<Emr.EmrPlaceService>();
        services.AddScoped<Emr.EmrAutoForms>();
        services.AddScoped<Emr.HisAccountLinkService>();
        services.AddScoped<Emr.EmrFormReader>();
        services.AddScoped<Emr.EmrFormAccess>();
        services.AddScoped<Emr.EmrSender>();
        services.AddScoped<Emr.EmrFilingService>();
        services.AddScoped<Emr.EmrReconciliation>();
        services.AddScoped<Emr.EmrAutoSender>();
        services.AddScoped<Emr.EmrNotices>();
        services.AddSingleton<Emr.EmrQueueState>();
        services.AddSingleton<Emr.EmrQueueRunner>();
        services.AddScoped<Chat.ChatNotifier>();
        services.AddScoped<SigningTimes.ISigningTimeChat, Chat.SigningTimeChat>();
        services.AddScoped<EquipmentSettingsService>();
        services.AddScoped<EquipmentCatalogService>();
        services.AddScoped<AssetService>();
        services.AddScoped<AssetSpreadsheetService>();
        services.AddScoped<RepairService>();
        services.AddScoped<EquipmentMaintenanceService>();
        services.AddScoped<InspectionService>();
        services.AddScoped<DepreciationService>();
        services.AddScoped<DepreciationReportService>();
        services.AddScoped<EquipmentDashboardService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<TransferService>();
        services.AddScoped<DisposalService>();
        services.AddScoped<LeaveService>();
        services.AddScoped<Meetings.MeetingCatalogService>();
        services.AddScoped<Meetings.MeetingService>();
        services.AddScoped<Documents.DocService>();
        services.AddScoped<Attendance.AttendanceService>();
        services.AddScoped<Attendance.AttendanceExportService>();
        services.AddScoped<Attendance.AttendancePunchService>();
        services.AddScoped<Attendance.AttendanceDashboardService>();
        services.AddScoped<Attendance.DutyRosterService>();
        services.AddScoped<Attendance.OvertimeService>();
        services.AddScoped<Attendance.BonusService>();
        services.AddScoped<PersonnelService>();
        services.AddScoped<MaintenanceService>();
        services.AddSingleton(new MaintenanceStateCache(MaintenanceStateCache.DefaultLifetime));
        services.AddScoped<NetworkAccessService>();
        services.AddSingleton(new NetworkAccessStateCache(NetworkAccessStateCache.DefaultLifetime));
        services.AddSingleton(new RemoteAccessGrantCache(NetworkAccessStateCache.DefaultLifetime));
        services.AddScoped<RemoteAccessRequestService>();
        // Thông báo đẩy (quyết định 98): hàng đợi dùng chung cả ứng dụng; tiến trình nền ở tầng Api đọc hàng đợi và gửi.
        services.AddSingleton<Notifications.PushQueue>();
        services.AddScoped<Notifications.PushNotifier>();
        services.AddScoped<Notifications.PushAudience>();
        services.AddScoped<Notifications.IPushBadgeSource, Chat.ChatPushBadge>();
        services.AddScoped<Notifications.PushDispatcher>();
        services.AddScoped<Notifications.PushSubscriptionService>();

        RegisterValidators(services);
        return services;
    }

    /// <summary>Đăng ký mọi <see cref="IValidator{T}"/> trong assembly này (không cần thêm thư viện DI của FluentValidation).</summary>
    private static void RegisterValidators(IServiceCollection services)
    {
        var validatorTypes = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsGenericTypeDefinition: false });

        foreach (var type in validatorTypes)
        {
            foreach (var validatorInterface in type.GetInterfaces()
                         .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>)))
            {
                services.AddSingleton(validatorInterface, type);
            }
        }
    }
}
