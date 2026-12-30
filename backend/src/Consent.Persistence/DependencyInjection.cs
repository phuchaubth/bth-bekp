using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Application.CriticalResults;
using Consent.Application.OutpatientAssessments;
using Consent.Application.SampleRegistrations;
using Consent.Application.Equipment;
using Consent.Application.Personnel;
using Consent.Persistence.Auditing;
using Consent.Persistence.Repositories;
using Consent.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Persistence;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    /// <summary>
    /// Đăng ký <see cref="ConsentDbContext"/> (SQL Server), repository, unit of work, audit và seeding.
    /// Chuỗi kết nối lấy từ <c>ConnectionStrings:Default</c> (biến môi trường <c>ConnectionStrings__Default</c>).
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Thiếu chuỗi kết nối 'ConnectionStrings:{ConnectionStringName}'. " +
                "Hãy cấu hình biến môi trường ConnectionStrings__Default.");
        }

        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<BlindIndexInterceptor>();
        services.AddDbContext<ConsentDbContext>((serviceProvider, options) => options
            .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
            // Thứ tự: cập nhật chỉ mục mù trước, rồi ghi audit.
            .AddInterceptors(
                serviceProvider.GetRequiredService<BlindIndexInterceptor>(),
                serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>()));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IConsentTemplateRepository, ConsentTemplateRepository>();
        services.AddScoped<IConsentFormRepository, ConsentFormRepository>();
        services.AddScoped<IRemoteSigningLinkRepository, RemoteSigningLinkRepository>();
        services.AddScoped<IConsentFormNumberGenerator, ConsentFormNumberGenerator>();
        services.AddScoped<IExportJobRepository, ExportJobRepository>();
        services.AddScoped<IConsentStatisticsRepository, ConsentStatisticsRepository>();
        services.AddScoped<ISystemSettingRepository, SystemSettingRepository>();
        services.AddScoped<IRemoteAccessRequestRepository, RemoteAccessRequestRepository>();
        services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
        services.AddScoped<IPdfExportRepository, PdfExportRepository>();
        services.AddScoped<INursingReportRepository, NursingReportRepository>();
        services.AddScoped<ITestAssignmentRepository, TestAssignmentRepository>();
        services.AddScoped<IAnnouncementRepository, AnnouncementRepository>();
        services.AddScoped<Application.Chat.IChatRepository, ChatRepository>();
        services.AddScoped<IQualityControlRepository, QualityControlRepository>();
        services.AddScoped<ICriticalResultRepository, CriticalResultRepository>();
        services.AddScoped<ICriticalResultNumberGenerator, CriticalResultNumberGenerator>();
        services.AddScoped<ISampleUnitRepository, SampleUnitRepository>();
        services.AddScoped<ISampleRegistrationRepository, SampleRegistrationRepository>();
        services.AddScoped<ISampleRegistrationNumberGenerator, SampleRegistrationNumberGenerator>();
        services.AddScoped<IOutpatientAssessmentRepository, OutpatientAssessmentRepository>();
        services.AddScoped<Application.OutpatientAssessments.INurseAssessmentAlertRepository, NurseAssessmentAlertRepository>();
        services.AddScoped<Application.OutpatientAssessments.IExaminationAlertRepository, ExaminationAlertRepository>();
        services.AddScoped<Application.SigningTimes.ISigningTimeRepository, SigningTimeRepository>();
        services.AddScoped<IOutpatientAssessmentNumberGenerator, OutpatientAssessmentNumberGenerator>();
        services.AddScoped<IEquipmentRepository, EquipmentRepository>();
        services.AddScoped<IAssetNumberGenerator, AssetNumberGenerator>();
        services.AddScoped<IRepairRepository, RepairRepository>();
        services.AddScoped<IRepairNumberGenerator, RepairNumberGenerator>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<IInspectionRepository, InspectionRepository>();
        services.AddScoped<IDepreciationRepository, DepreciationRepository>();
        services.AddScoped<IMaintenanceNumberGenerator, MaintenanceNumberGenerator>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<ITransferRepository, TransferRepository>();
        services.AddScoped<ITransferNumberGenerator, TransferNumberGenerator>();
        services.AddScoped<IPersonnelRepository, PersonnelRepository>();
        services.AddScoped<Application.Meetings.IMeetingRepository, MeetingRepository>();
        services.AddScoped<Application.Documents.IDocRepository, DocRepository>();
        services.AddScoped<Application.Attendance.IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<Application.Attendance.IAttendancePunchRepository, AttendancePunchRepository>();
        services.AddScoped<Application.Attendance.IDutyRosterRepository, DutyRosterRepository>();
        services.AddScoped<Application.Attendance.IOvertimeRepository, OvertimeRepository>();
        services.AddScoped<Application.Attendance.IBonusRepository, BonusRepository>();
        services.AddScoped<ILeaveNumberGenerator, LeaveNumberGenerator>();
        services.AddScoped<IDisposalRepository, DisposalRepository>();
        services.AddScoped<IDisposalNumberGenerator, DisposalNumberGenerator>();
        services.AddScoped<IEmrRepository, EmrRepository>();

        services.AddOptions<SeedOptions>().Bind(configuration.GetSection(SeedOptions.SectionName));
        services.AddScoped<DatabaseSeeder>();

        return services;
    }
}
