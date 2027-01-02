using Consent.Application.Abstractions;
using Consent.Domain.Announcements;
using Consent.Domain.Attendance;
using Consent.Domain.Auditing;
using Consent.Domain.Chat;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.CriticalResults;
using Consent.Domain.Departments;
using Consent.Domain.Documents;
using Consent.Domain.Emr;
using Consent.Domain.Equipment;
using Consent.Domain.Exports;
using Consent.Domain.Identity;
using Consent.Domain.NursingReports;
using Consent.Domain.Patients;
using Consent.Domain.Meetings;
using Consent.Domain.Notifications;
using Consent.Domain.Personnel;
using Consent.Domain.QualityControl;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SampleRegistrations;
using Consent.Domain.Settings;
using Consent.Domain.Testing;
using Consent.Persistence.Configurations;
using Consent.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence;

/// <summary>
/// DbContext chính của ứng dụng (SQL Server). Các cột nhạy cảm được mã hóa trong suốt bằng <see cref="IFieldEncryptor"/>.
/// Lưu ý: EF Core lưu đệm mô hình cho mỗi kiểu DbContext, nên mọi instance phải dùng cùng một khóa mã hóa.
/// </summary>
public sealed class ConsentDbContext(DbContextOptions<ConsentDbContext> options, IFieldEncryptor fieldEncryptor) : DbContext(options)
{
    public DbSet<Department> Departments => Set<Department>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<Patient> Patients => Set<Patient>();

    public DbSet<ConsentTemplate> ConsentTemplates => Set<ConsentTemplate>();

    public DbSet<ConsentForm> ConsentForms => Set<ConsentForm>();

    public DbSet<RemoteSigningLink> RemoteSigningLinks => Set<RemoteSigningLink>();

    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();

    /// <summary>Phiếu đã xuất PDF ra thư mục (quyết định 114).</summary>
    public DbSet<ConsentFormPdfExport> ConsentFormPdfExports => Set<ConsentFormPdfExport>();

    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    public DbSet<RemoteAccessRequest> RemoteAccessRequests => Set<RemoteAccessRequest>();

    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    public DbSet<NursingDailyReport> NursingDailyReports => Set<NursingDailyReport>();

    public DbSet<NursingReportDepartment> NursingReportDepartments => Set<NursingReportDepartment>();

    public DbSet<NursingDailyStatistics> NursingDailyStatistics => Set<NursingDailyStatistics>();

    public DbSet<NursingDepartmentStatistics> NursingDepartmentStatistics => Set<NursingDepartmentStatistics>();

    public DbSet<NursingReportDelegation> NursingReportDelegations => Set<NursingReportDelegation>();

    public DbSet<TestAssignment> TestAssignments => Set<TestAssignment>();

    /// <summary>Thông báo toàn hệ thống (quyết định 144).</summary>
    public DbSet<Announcement> Announcements => Set<Announcement>();

    public DbSet<AnnouncementRead> AnnouncementReads => Set<AnnouncementRead>();

    public DbSet<AnnouncementImage> AnnouncementImages => Set<AnnouncementImage>();

    /// <summary>Chat nội bộ (quyết định 145).</summary>
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();

    public DbSet<ChatMember> ChatMembers => Set<ChatMember>();

    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    public DbSet<ChatImage> ChatImages => Set<ChatImage>();

    public DbSet<ChatImageOriginal> ChatImageOriginals => Set<ChatImageOriginal>();

    public DbSet<ChatImageReveal> ChatImageReveals => Set<ChatImageReveal>();

    public DbSet<ChatPreference> ChatPreferences => Set<ChatPreference>();

    /// <summary>Nhóm cấp cứu (quyết định 152).</summary>
    public DbSet<ChatEmergencyTeam> ChatEmergencyTeams => Set<ChatEmergencyTeam>();

    public DbSet<QcMeter> QcMeters => Set<QcMeter>();

    public DbSet<QcLot> QcLots => Set<QcLot>();

    public DbSet<QcBook> QcBooks => Set<QcBook>();

    public DbSet<CriticalTest> CriticalTests => Set<CriticalTest>();

    public DbSet<CriticalResult> CriticalResults => Set<CriticalResult>();

    /// <summary>Đơn vị gửi mẫu cận lâm sàng (quyết định 118).</summary>
    public DbSet<SampleUnit> SampleUnits => Set<SampleUnit>();

    /// <summary>Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu (quyết định 118).</summary>
    public DbSet<SampleRegistration> SampleRegistrations => Set<SampleRegistration>();

    /// <summary>Phiếu sàng lọc và nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137).</summary>
    public DbSet<OutpatientAssessment> OutpatientAssessments => Set<OutpatientAssessment>();

    /// <summary>Đề xuất thời gian ký của nhân viên (quyết định 176).</summary>
    public DbSet<Domain.OutpatientAssessments.NurseAssessmentAlert> NurseAssessmentAlerts => Set<Domain.OutpatientAssessments.NurseAssessmentAlert>();

    public DbSet<Domain.OutpatientAssessments.ExaminationAlert> ExaminationAlerts => Set<Domain.OutpatientAssessments.ExaminationAlert>();

    public DbSet<Domain.SigningTimes.SigningTimeRequest> SigningTimeRequests => Set<Domain.SigningTimes.SigningTimeRequest>();

    public DbSet<EquipmentType> EquipmentTypes => Set<EquipmentType>();

    public DbSet<Asset> EquipmentAssets => Set<Asset>();

    public DbSet<AssetEvent> EquipmentAssetEvents => Set<AssetEvent>();

    public DbSet<RepairTicket> EquipmentRepairTickets => Set<RepairTicket>();

    public DbSet<RepairTicketEntry> EquipmentRepairEntries => Set<RepairTicketEntry>();

    public DbSet<EquipmentHoliday> EquipmentHolidays => Set<EquipmentHoliday>();

    public DbSet<EquipmentCriticalDepartment> EquipmentCriticalDepartments => Set<EquipmentCriticalDepartment>();

    public DbSet<MaintenancePlan> EquipmentMaintenancePlans => Set<MaintenancePlan>();

    public DbSet<MaintenanceOrder> EquipmentMaintenanceOrders => Set<MaintenanceOrder>();

    public DbSet<MaintenanceOrderItem> EquipmentMaintenanceOrderItems => Set<MaintenanceOrderItem>();

    /// <summary>Lịch kiểm định, hiệu chuẩn, kiểm xạ của thiết bị (quyết định 74).</summary>
    public DbSet<InspectionSchedule> EquipmentInspectionSchedules => Set<InspectionSchedule>();

    /// <summary>Các lần kiểm định đã ghi.</summary>
    public DbSet<InspectionRecord> EquipmentInspectionRecords => Set<InspectionRecord>();

    public DbSet<InventoryAudit> EquipmentInventories => Set<InventoryAudit>();

    public DbSet<InventoryLine> EquipmentInventoryLines => Set<InventoryLine>();

    public DbSet<TransferTicket> EquipmentTransfers => Set<TransferTicket>();

    public DbSet<TransferItem> EquipmentTransferItems => Set<TransferItem>();

    public DbSet<TransferEntry> EquipmentTransferEntries => Set<TransferEntry>();

    public DbSet<DisposalCase> EquipmentDisposals => Set<DisposalCase>();

    /// <summary>Bộ quy định hao mòn tài sản cố định theo năm áp dụng (quyết định 91).</summary>
    public DbSet<DepreciationRegulation> EquipmentDepreciationRegulations => Set<DepreciationRegulation>();

    public DbSet<DepreciationCategory> EquipmentDepreciationCategories => Set<DepreciationCategory>();

    public DbSet<DepreciationTypeMapping> EquipmentDepreciationTypeMappings => Set<DepreciationTypeMapping>();

    public DbSet<AssetFinance> EquipmentAssetFinances => Set<AssetFinance>();

    public DbSet<AssetCostChange> EquipmentAssetCostChanges => Set<AssetCostChange>();

    public DbSet<DepreciationPeriod> EquipmentDepreciationPeriods => Set<DepreciationPeriod>();

    public DbSet<DepreciationLine> EquipmentDepreciationLines => Set<DepreciationLine>();

    public DbSet<DisposalItem> EquipmentDisposalItems => Set<DisposalItem>();

    public DbSet<DisposalEntry> EquipmentDisposalEntries => Set<DisposalEntry>();

    /// <summary>Hồ sơ nhân viên do Phòng TCCB ghi (quyết định 78).</summary>
    public DbSet<EmployeeProfile> EmployeeProfiles => Set<EmployeeProfile>();

    /// <summary>Số phép năm Phòng TCCB chốt cho từng người, từng năm.</summary>
    public DbSet<LeaveEntitlement> LeaveEntitlements => Set<LeaveEntitlement>();

    /// <summary>Đơn nghỉ phép năm.</summary>
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

    /// <summary>Phòng họp (quyết định 85).</summary>
    public DbSet<MeetingRoom> MeetingRooms => Set<MeetingRoom>();

    /// <summary>Nhóm mời dự họp đặt sẵn.</summary>
    public DbSet<MeetingGroup> MeetingGroups => Set<MeetingGroup>();

    /// <summary>Cuộc họp (kèm danh sách người có tên).</summary>
    public DbSet<Meeting> Meetings => Set<Meeting>();

    /// <summary>Biên bản cuộc họp (quyết định 85c).</summary>
    public DbSet<MeetingMinutes> MeetingMinutes => Set<MeetingMinutes>();

    /// <summary>Bản PDF biên bản đã ký số (quyết định 96).</summary>
    public DbSet<MeetingMinutesSignedFile> MeetingMinutesSignedFiles => Set<MeetingMinutesSignedFile>();

    /// <summary>File đính kèm biên bản và việc giao sau họp (nội dung trong kho tài liệu mã hóa).</summary>
    public DbSet<MeetingFile> MeetingFiles => Set<MeetingFile>();

    /// <summary>Việc giao sau họp (kèm lịch sử).</summary>
    public DbSet<MeetingTask> MeetingTasks => Set<MeetingTask>();

    /// <summary>Lượt tải file lên theo từng phần đang dở.</summary>
    public DbSet<MeetingUpload> MeetingUploads => Set<MeetingUpload>();

    public DbSet<MeetingUploadChunk> MeetingUploadChunks => Set<MeetingUploadChunk>();

    /// <summary>Hồ sơ trình ký văn bản (quyết định 93), kèm các bước ký và nhật ký.</summary>
    public DbSet<DocRequest> DocRequests => Set<DocRequest>();

    public DbSet<DocFile> DocFiles => Set<DocFile>();

    public DbSet<DocUpload> DocUploads => Set<DocUpload>();

    public DbSet<DocUploadChunk> DocUploadChunks => Set<DocUploadChunk>();

    public DbSet<LeaveEntry> LeaveRequestEntries => Set<LeaveEntry>();

    /// <summary>Danh mục ký hiệu chấm công (quyết định 81).</summary>
    public DbSet<AttendanceSymbol> AttendanceSymbols => Set<AttendanceSymbol>();

    /// <summary>Ngày lễ của chấm công do Phòng TCCB khai báo.</summary>
    public DbSet<AttendanceHoliday> AttendanceHolidays => Set<AttendanceHoliday>();

    /// <summary>Bảng chấm công của khoa theo kỳ.</summary>
    public DbSet<AttendanceSheet> AttendanceSheets => Set<AttendanceSheet>();

    public DbSet<AttendanceSheetMember> AttendanceSheetMembers => Set<AttendanceSheetMember>();

    public DbSet<AttendanceMark> AttendanceMarks => Set<AttendanceMark>();

    /// <summary>Nhân viên xác nhận công hằng ngày.</summary>
    public DbSet<AttendanceConfirmation> AttendanceConfirmations => Set<AttendanceConfirmation>();

    /// <summary>Đề nghị sửa công.</summary>
    public DbSet<AttendanceCorrection> AttendanceCorrections => Set<AttendanceCorrection>();

    /// <summary>Cơ sở và giờ làm việc (quyết định 81b).</summary>
    public DbSet<AttendanceCampus> AttendanceCampuses => Set<AttendanceCampus>();

    /// <summary>Cơ sở, thứ Bảy của từng khoa/phòng.</summary>
    public DbSet<AttendanceDepartmentRule> AttendanceDepartmentRules => Set<AttendanceDepartmentRule>();

    /// <summary>Người được miễn điểm danh.</summary>
    public DbSet<AttendanceExemption> AttendanceExemptions => Set<AttendanceExemption>();

    /// <summary>Điện thoại đăng ký điểm danh.</summary>
    public DbSet<AttendanceDevice> AttendanceDevices => Set<AttendanceDevice>();

    /// <summary>Lượt điểm danh vào/ra.</summary>
    public DbSet<AttendancePunch> AttendancePunches => Set<AttendancePunch>();

    /// <summary>Mã QR điểm danh đã dùng (mã dùng một lần, quyết định 94).</summary>
    public DbSet<AttendanceQrUse> AttendanceQrUses => Set<AttendanceQrUse>();

    /// <summary>Giải trình đi trễ, về sớm.</summary>
    public DbSet<AttendanceExplanation> AttendanceExplanations => Set<AttendanceExplanation>();

    /// <summary>Lịch trực tháng của khoa và lịch trực toàn viện (quyết định 81c).</summary>
    public DbSet<DutyRoster> DutyRosters => Set<DutyRoster>();

    public DbSet<DutyRosterMember> DutyRosterMembers => Set<DutyRosterMember>();

    public DbSet<DutyRosterEntry> DutyRosterEntries => Set<DutyRosterEntry>();

    /// <summary>Đề nghị đổi trực (kèm lịch sử đổi trực đã duyệt).</summary>
    public DbSet<DutySwapRequest> DutySwapRequests => Set<DutySwapRequest>();

    public DbSet<DutySwapItem> DutySwapItems => Set<DutySwapItem>();

    /// <summary>Đề nghị làm thêm giờ (quyết định 81d).</summary>
    public DbSet<OvertimeRequest> OvertimeRequests => Set<OvertimeRequest>();

    /// <summary>Nhóm của bảng thu nhập tăng thêm (quyết định 81e).</summary>
    public DbSet<BonusGroup> BonusGroups => Set<BonusGroup>();

    public DbSet<BonusGroupDepartment> BonusGroupDepartments => Set<BonusGroupDepartment>();

    /// <summary>Bảng thu nhập tăng thêm theo tháng (TH1, TH2).</summary>
    public DbSet<BonusSheet> BonusSheets => Set<BonusSheet>();

    public DbSet<BonusRow> BonusSheetRows => Set<BonusRow>();

    /// <summary>Nơi lưu PDF trên HIS theo mẫu phiếu (quyết định 196).</summary>
    public DbSet<EmrFilingPlace> EmrFilingPlaces => Set<EmrFilingPlace>();

    /// <summary>Liên kết tài khoản với nhân viên trên HIS (quyết định 196); không có mật khẩu.</summary>
    public DbSet<HisAccountLink> HisAccountLinks => Set<HisAccountLink>();

    /// <summary>Các lần gửi PDF lên HIS (quyết định 196).</summary>
    public DbSet<EmrSubmission> EmrSubmissions => Set<EmrSubmission>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAuditLogIsAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAuditLogIsAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ConsentDbContext).Assembly);
        var encrypted = new EncryptedStringConverter(fieldEncryptor);
        PatientConfiguration.ConfigureEncryption(modelBuilder, encrypted);
        ConsentFormConfiguration.ConfigureEncryption(modelBuilder, encrypted);
        NursingDailyReportConfiguration.ConfigureEncryption(modelBuilder, encrypted);
        TestAssignmentConfiguration.ConfigureEncryption(modelBuilder, encrypted);
        SampleRegistrationConfiguration.ConfigureEncryption(modelBuilder, encrypted);
        OutpatientAssessmentConfiguration.ConfigureEncryption(modelBuilder, encrypted);
        var encryptedBytes = new EncryptedBytesConverter(fieldEncryptor);
        ConsentSignatureConfiguration.ConfigureEncryption(modelBuilder, encryptedBytes);
        UserConfiguration.ConfigureEncryption(modelBuilder, encryptedBytes);
        OutpatientAssessmentConfiguration.ConfigureEncryption(modelBuilder, encryptedBytes);
        ChatConfiguration.ConfigureEncryption(modelBuilder, encrypted, encryptedBytes);
        modelBuilder.HasSequence<long>(ConsentFormNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(CriticalResultNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(AssetNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(RepairNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(MaintenanceNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(TransferNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(DisposalNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(LeaveNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(SampleRegistrationNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        modelBuilder.HasSequence<long>(OutpatientAssessmentNumberGenerator.SequenceName).StartsAt(1).IncrementsBy(1);
        base.OnModelCreating(modelBuilder);
    }

    /// <summary>Lớp bảo vệ thứ nhất (lớp thứ hai là trigger trong cơ sở dữ liệu).</summary>
    private void GuardAuditLogIsAppendOnly()
    {
        if (ChangeTracker.Entries<AuditLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Nhật ký audit chỉ được ghi thêm, không được sửa hoặc xóa.");
        }
    }
}
