using Consent.Application.Attendance;
using Consent.Application.Auth;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.CriticalResults;
using Consent.Application.Departments;
using Consent.Application.Equipment;
using Consent.Application.Exports;
using Consent.Application.Kiosk;
using Consent.Application.Maintenance;
using Consent.Application.Notifications;
using Consent.Application.NursingReports;
using Consent.Application.QualityControl;
using Consent.Application.SampleRegistrations;
using Consent.Application.Testing;
using Consent.Application.Patients;
using Consent.Application.Personnel;
using Consent.Application.Reports;
using Consent.Application.Roles;
using Consent.Application.Settings;
using Consent.Application.Users;
using Consent.Domain.Departments;
using Consent.Domain.Exports;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Microsoft.Extensions.Options;

namespace Consent.Application.Tests.Fakes;

/// <summary>Dựng các service của tầng Application với repository trong bộ nhớ.</summary>
internal sealed class AppTestContext
{
    public const string DefaultPassword = "Mat-Khau-Dung-2026";

    public AppTestContext(AuthOptions? authOptions = null)
    {
        Tokens = new FakeTokenService(Clock);
        Options = authOptions ?? new AuthOptions();
        foreach (var definition in SystemRoles.Defaults)
        {
            var role = Role.Create(definition.Code, definition.Name, definition.Description, isSystem: true);
            if (role.IsAdministrator)
            {
                role.GrantAllPermissions();
            }
            else
            {
                role.SetPermissions(definition.Permissions);
            }

            Store.Roles.Add(role);
        }
    }

    public InMemoryStore Store { get; } = new();

    public FakeClock Clock { get; } = new();

    public FakePasswordHasher Hasher { get; } = new();

    public FakeTokenService Tokens { get; }

    public FakeCurrentUser CurrentUser { get; } = new();

    /// <summary>Watermark giả của PDF xuất (quyết định 115).</summary>
    public RecordingPdfWatermarker Watermarker { get; } = new();

    public AuthOptions Options { get; }

    public StubHisGateway His { get; } = new();

    public HisOptions HisOptions { get; } = new() { TimeoutSeconds = 1 };

    /// <summary>Công tắc điểm chỉ trên kiosk (quyết định 130): mặc định tắt như máy chủ thật.</summary>
    public KioskFingerprintOptions KioskFingerprint { get; } = new();

    /// <summary>Công tắc điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132): mặc định tắt như máy chủ thật.</summary>
    public SigningModeFingerprintOptions SigningFingerprint { get; } = new();

    /// <summary>Danh mục khoa/phòng của HIS (quyết định 42): mặc định chưa kết nối, khoa/phòng thêm, sửa trong phần mềm.</summary>
    public StubDepartmentSource DepartmentSource { get; } = new();

    public Role RoleByCode(string code) => Store.Roles.Single(r => r.Code == code);

    public User AddUser(
        string userName,
        string role = SystemRoles.Doctor,
        string password = DefaultPassword,
        bool mustChangePassword = false,
        bool active = true,
        Guid? departmentId = null)
    {
        var user = User.Create(userName, userName + " Demo", Clock.UtcNow);
        user.SetDepartments(departmentId, []);
        user.SetRoles([RoleByCode(role).Id]);
        user.SetPassword(Hasher.Hash(password), mustChangePassword);
        if (!active)
        {
            user.Deactivate();
        }

        Store.Users.Add(user);
        return user;
    }

    public Department AddDepartment(string code, string name, bool active = true)
    {
        var department = Department.Create(code, name);
        if (!active)
        {
            department.Update(code, name, isActive: false);
        }

        Store.Departments.Add(department);
        return department;
    }

    public AuthService CreateAuthService() => new(
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryRefreshTokenRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        Hasher,
        Tokens,
        Clock,
        Request,
        Microsoft.Extensions.Options.Options.Create(Options),
        new LoginRequestValidator(),
        new ChangePasswordRequestValidator(),
        CreateMaintenanceService(),
        CreateNetworkAccessService(),
        LoginGuard);

    /// <summary>Bộ đếm lần đăng nhập sai (quyết định 175) như singleton của ứng dụng.</summary>
    public LoginGuard LoginGuard => field ??= new(Microsoft.Extensions.Options.Options.Create(Options));

    /// <summary>Yêu cầu đang xử lý dùng chung cho đăng nhập và truy cập theo mạng: đổi địa chỉ máy để giả lập trong/ngoài bệnh viện.</summary>
    public FakeRequestContext Request { get; } = new();

    /// <summary>Trạng thái giới hạn truy cập theo mạng (quyết định 80) như singleton của ứng dụng; mặc định không giữ trong bộ nhớ.</summary>
    public NetworkAccessStateCache NetworkCache { get; set; } = new(TimeSpan.Zero);

    public NetworkAccessService CreateNetworkAccessService() => new(
        new InMemorySystemSettingRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        NetworkCache,
        new InMemoryRemoteAccessRequestRepository(Store),
        GrantCache,
        CurrentUser,
        Request,
        Clock);

    /// <summary>Các yêu cầu dùng từ ngoài còn hạn (quyết định 92) như singleton của ứng dụng; mặc định không giữ trong bộ nhớ.</summary>
    /// <summary>Thông báo đẩy (quyết định 98): mặc định đã bật, ghi lại các lần gửi.</summary>
    public FakePushSender PushSender { get; } = new();

    public PushQueue PushQueue { get; } = new();

    public PushNotifier CreatePushNotifier() => new(PushSender, PushQueue, CurrentUser, CreatePushAudience());

    public PushAudience CreatePushAudience() => new(PushSender, new InMemoryRoleRepository(Store), new InMemoryUserRepository(Store));

    public PushSubscriptionService CreatePushSubscriptionService() =>
        new(new InMemoryPushSubscriptionRepository(Store), PushSender, Store, CurrentUser, Clock);

    public PushDispatcher CreatePushDispatcher() => new(new InMemoryPushSubscriptionRepository(Store), PushSender, Store, PushBadges);

    public FakePushBadges PushBadges { get; } = new();

    /// <summary>Các thông báo đã xếp hàng chờ gửi (lấy ra khỏi hàng đợi).</summary>
    public List<PushDispatch> DrainPushQueue()
    {
        var items = new List<PushDispatch>();
        while (PushQueue.Reader.TryRead(out var item))
        {
            items.Add(item);
        }

        return items;
    }

    public RemoteAccessGrantCache GrantCache { get; set; } = new(TimeSpan.Zero);

    public RemoteAccessRequestService CreateRemoteAccessRequestService() => new(
        new InMemoryRemoteAccessRequestRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        Hasher,
        CreateNetworkAccessService(),
        GrantCache,
        CurrentUser,
        Request,
        Clock);

    /// <summary>
    /// Trạng thái bảo trì dùng chung như singleton của ứng dụng (quyết định 53); mặc định không giữ trong bộ nhớ để test thấy ngay
    /// thay đổi trong kho.
    /// </summary>
    public MaintenanceStateCache MaintenanceCache { get; set; } = new(TimeSpan.Zero);

    public MaintenanceService CreateMaintenanceService() => new(
        new InMemorySystemSettingRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        MaintenanceCache,
        CurrentUser,
        new FakeRequestContext(),
        Clock,
        new UpdateMaintenanceRequestValidator(Clock));

    public UserAdminService CreateUserAdminService() => new(
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemorySampleUnitRepository(Store),
        new InMemoryRefreshTokenRepository(Store),
        Store,
        Hasher,
        Clock,
        CurrentUser,
        new CreateUserRequestValidator(),
        new UpdateUserRequestValidator(),
        new ResetPasswordRequestValidator());

    public DepartmentService CreateDepartmentService() => new(
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        new DepartmentRequestValidator(),
        DepartmentSource);

    public RoleService CreateRoleService() => new(
        new InMemoryRoleRepository(Store), new InMemoryUserRepository(Store), new InMemoryConsentTemplateRepository(Store), Store);

    public PatientService CreatePatientService() => new(
        new InMemoryPatientRepository(Store),
        His,
        new InMemoryAuditLogRepository(Store),
        Store,
        Clock,
        CurrentUser,
        new FakeRequestContext(),
        Microsoft.Extensions.Options.Options.Create(HisOptions),
        new PatientRequestValidator(Clock),
        new RepresentativeRequestValidator(Clock),
        new PatientLookupRequestValidator());

    public ConsentTemplateService CreateConsentTemplateService() => new(
        new InMemoryConsentTemplateRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemoryDepartmentRepository(Store),
        Store,
        Clock,
        new CreateConsentTemplateRequestValidator(),
        new UpdateConsentTemplateRequestValidator());

    public ConsentFormService CreateConsentFormService() => new(
        new InMemoryConsentFormRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        new InMemoryPatientRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        FormNumbers,
        new InMemoryAuditLogRepository(Store),
        Store,
        Clock,
        CurrentUser,
        Request,
        new CreateConsentFormRequestValidator(),
        new UpdateConsentFormRequestValidator(),
        new CancelConsentFormRequestValidator(),
        Pdf,
        Documents,
        CreateSettingsService(),
        CreateFormInheritanceService());

    public FormInheritanceService CreateFormInheritanceService() => new(
        new InMemorySystemSettingRepository(Store), new InMemoryConsentFormRepository(Store), Store, Clock);

    /// <summary>Quản trị đặt số ngày được kế thừa phiếu lần trước (quyết định 27).</summary>
    public void SetInheritanceDays(int days) =>
        Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.FormInheritanceDays, days.ToString(System.Globalization.CultureInfo.InvariantCulture), Clock.UtcNow));

    public SignatureSpecimenService CreateSignatureSpecimenService() => new(CurrentUser, new InMemoryUserRepository(Store), Store, Clock);

    public SettingsService CreateSettingsService() => new(
        new InMemorySystemSettingRepository(Store),
        Store,
        Clock,
        His,
        Microsoft.Extensions.Options.Options.Create(new HospitalOptions()),
        new UpdateHospitalSettingsRequestValidator(),
        Documents,
        PatientSource);

    public ConsentSigningService CreateConsentSigningService() => new(
        CreateConsentFormService(),
        new InMemoryConsentFormRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemoryUserRepository(Store),
        Tokens,
        Documents,
        Pdf,
        Store,
        Clock,
        CurrentUser,
        new FakeRequestContext(),
        new PatientSignatureRequestValidator(),
        new RevokeConsentFormRequestValidator(),
        CreateConsentEncounterService(),
        Microsoft.Extensions.Options.Options.Create(SigningFingerprint),
        CreateApprovedSigningTimes());

    /// <summary>Đề xuất thời gian ký (quyết định 176).</summary>
    public Consent.Application.SigningTimes.SigningTimeService CreateSigningTimeService() => new(
        new InMemorySigningTimeRepository(Store),
        CreateConsentFormService(),
        new InMemoryConsentFormRepository(Store),
        CreateOutpatientAssessmentService(),
        new InMemoryOutpatientAssessmentRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        new FakeRequestContext(),
        Clock,
        CreatePushNotifier(),
        CreateSigningTimeSettingsService(),
        CreateEncounterSettingsService(),
        SigningTimeChat,
        CreateSigningOrderRules());

    /// <summary>Giờ khám trên HIS: mặc định chưa có lượt nào được khám.</summary>
    public StubExaminationSource Examinations { get; } = new();

    public Consent.Application.SigningTimes.SigningOrderRules CreateSigningOrderRules() => new(
        CreateSigningTimeSettingsService(), Examinations, new InMemoryOutpatientAssessmentRepository(Store), Clock);

    private Consent.Application.SigningTimes.ApprovedSigningTimes CreateApprovedSigningTimes() =>
        new(new InMemorySigningTimeRepository(Store), CreateSigningTimeSettingsService(), CreateSigningOrderRules());

    /// <summary>Nhắn người duyệt: mặc định Trao đổi nội bộ tắt.</summary>
    public FakeSigningTimeChat SigningTimeChat { get; } = new();

    public Consent.Application.SigningTimes.SigningTimeSettingsService CreateSigningTimeSettingsService() =>
        new(new InMemorySystemSettingRepository(Store), Store, Clock);

    public RemoteSigningService CreateRemoteSigningService() => new(
        CreateConsentFormService(),
        new InMemoryConsentFormRepository(Store),
        new InMemoryRemoteSigningLinkRepository(Store),
        new InMemoryUserRepository(Store),
        Tokens,
        Store,
        Clock,
        CurrentUser);

    public StubEncounterSource EncounterSource { get; } = new();

    public SequentialAssessmentNumbers AssessmentNumbers { get; } = new();

    /// <summary>Phiếu nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137).</summary>
    public Consent.Application.OutpatientAssessments.OutpatientAssessmentService CreateOutpatientAssessmentService() => new(
        new InMemoryOutpatientAssessmentRepository(Store),
        AssessmentNumbers,
        new InMemoryPatientRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        CreateConsentEncounterService(),
        CreateEncounterSettingsService(),
        CreateSettingsService(),
        CreateAssessmentSettingsService(),
        Pdf,
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        Request,
        Clock,
        CreateApprovedSigningTimes(),
        new Consent.Application.OutpatientAssessments.AssessmentPriorSteps(
            new InMemoryConsentFormRepository(Store), new InMemoryConsentTemplateRepository(Store), new InMemoryOutpatientAssessmentRepository(Store), CurrentUser));

    public Consent.Application.OutpatientAssessments.AssessmentSettingsService CreateAssessmentSettingsService() =>
        new(new InMemorySystemSettingRepository(Store), Store, Clock);

    public ConsentEncounterService CreateConsentEncounterService() => new(
        CreateConsentFormService(),
        new InMemoryConsentFormRepository(Store),
        new InMemoryPatientRepository(Store),
        EncounterSource,
        CreateEncounterSettingsService(),
        Store,
        Clock,
        Microsoft.Extensions.Options.Options.Create(HisOptions));

    public EncounterSettingsService CreateEncounterSettingsService() => new(
        new InMemorySystemSettingRepository(Store), EncounterSource, Store, Clock);

    public FestiveThemeService CreateFestiveThemeService() => new(new InMemorySystemSettingRepository(Store), Store, Clock);

    public DictationSettingsService CreateDictationSettingsService() => new(new InMemorySystemSettingRepository(Store), Store, Clock);

    public StubDailyStatisticsSource DailyStatistics { get; } = new();

    public CapturingNursingDocuments NursingDocuments { get; } = new();

    public CapturingQcLogPdf QcPdf { get; } = new();

    public QcCatalogService CreateQcCatalogService() => new(
        new InMemoryQualityControlRepository(Store), new InMemoryDepartmentRepository(Store), Store, CurrentUser, Clock);

    public QcBookService CreateQcBookService() => new(
        new InMemoryQualityControlRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock,
        CreateSettingsService(),
        QcPdf);

    public QcDashboardService CreateQcDashboardService() => new(
        new InMemoryQualityControlRepository(Store), new InMemoryDepartmentRepository(Store), CurrentUser, Clock);

    public SequentialAssetNumbers AssetNumbers { get; } = new();

    public EquipmentSettingsService CreateEquipmentSettingsService() => new(
        new InMemorySystemSettingRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        new FakeRequestContext(),
        Clock);

    public EquipmentCatalogService CreateEquipmentCatalogService() => new(new InMemoryEquipmentRepository(Store), Store, CurrentUser, Clock);

    public AssetService CreateAssetService() => new(
        new InMemoryEquipmentRepository(Store),
        AssetNumbers,
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        CreateEquipmentSettingsService(),
        Store,
        CurrentUser,
        Clock,
        new InMemoryDepreciationRepository(Store));

    public FakeTabularReader TabularReader { get; } = new();

    public AssetSpreadsheetService CreateAssetSpreadsheetService() => new(
        new InMemoryEquipmentRepository(Store),
        AssetNumbers,
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        CreateEquipmentSettingsService(),
        TabularReader,
        [XlsxWriter, CsvWriter],
        Store,
        CurrentUser,
        Clock);

    public SequentialRepairNumbers RepairNumbers { get; } = new();

    public RepairService CreateRepairService() => new(
        new InMemoryRepairRepository(Store),
        new InMemoryEquipmentRepository(Store),
        RepairNumbers,
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        CreateEquipmentSettingsService(),
        Store,
        CurrentUser,
        Clock);

    public SequentialMaintenanceNumbers MaintenanceNumbers { get; } = new();

    public EquipmentMaintenanceService CreateEquipmentMaintenanceService() => new(
        new InMemoryMaintenanceRepository(Store),
        new InMemoryEquipmentRepository(Store),
        MaintenanceNumbers,
        new InMemoryRepairRepository(Store),
        CreateRepairService(),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock);

    public DepreciationService CreateDepreciationService() => new(
        new InMemoryDepreciationRepository(Store),
        new InMemoryEquipmentRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock);

    public CapturingDepreciationPdf DepreciationPdf { get; } = new();

    /// <summary>Báo cáo hao mòn (quyết định 91): Excel giữ ở <see cref="XlsxWriter"/>, PDF ở <see cref="DepreciationPdf"/>, file nhập qua <see cref="TabularReader"/>.</summary>
    public DepreciationReportService CreateDepreciationReportService() => new(
        CreateDepreciationService(),
        CreateSettingsService(),
        TabularReader,
        [XlsxWriter, CsvWriter],
        DepreciationPdf,
        new InMemoryUserRepository(Store),
        CurrentUser,
        Clock);

    public InspectionService CreateInspectionService() => new(
        new InMemoryInspectionRepository(Store),
        new InMemoryEquipmentRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        CreateEquipmentSettingsService(),
        Store,
        CurrentUser,
        Clock);

    public EquipmentDashboardService CreateEquipmentDashboardService() => new(
        new InMemoryEquipmentRepository(Store),
        new InMemoryInspectionRepository(Store),
        new InMemoryRepairRepository(Store),
        new InMemoryMaintenanceRepository(Store),
        CreateRepairService(),
        CreateEquipmentMaintenanceService(),
        new InMemoryDepartmentRepository(Store),
        CreateEquipmentSettingsService(),
        CurrentUser,
        Clock);

    public InventoryService CreateInventoryService() => new(
        new InMemoryInventoryRepository(Store),
        new InMemoryEquipmentRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock);

    public SequentialTransferNumbers TransferNumbers { get; } = new();

    public SequentialDisposalNumbers DisposalNumbers { get; } = new();

    public DisposalService CreateDisposalService() => new(
        new InMemoryDisposalRepository(Store),
        new InMemoryEquipmentRepository(Store),
        new InMemoryRepairRepository(Store),
        new InMemoryTransferRepository(Store),
        new InMemoryInventoryRepository(Store),
        new InMemoryMaintenanceRepository(Store),
        DisposalNumbers,
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock);

    public TransferService CreateTransferService() => new(
        new InMemoryTransferRepository(Store),
        new InMemoryEquipmentRepository(Store),
        new InMemoryInventoryRepository(Store),
        TransferNumbers,
        CreateEquipmentSettingsService(),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock);

    public SequentialLeaveNumbers LeaveNumbers { get; } = new();

    public CapturingLeaveFormWriter LeaveForms { get; } = new();

    public LeaveService CreateLeaveService() => new(
        new InMemoryPersonnelRepository(Store),
        LeaveNumbers,
        new InMemoryUserRepository(Store),
        new InMemoryDepartmentRepository(Store),
        Store,
        CurrentUser,
        Clock,
        CreatePushNotifier());

    public AttendanceService CreateAttendanceService() => new(
        new InMemoryAttendanceRepository(Store),
        new InMemoryAttendancePunchRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemorySystemSettingRepository(Store),
        Store,
        CurrentUser,
        Clock);

    /// <summary>Điểm danh vào/ra (quyết định 81b): địa chỉ máy giả lập ở <see cref="Request"/>, mã QR tính bằng khóa thử nghiệm.</summary>
    public AttendancePunchService CreateAttendancePunchService() => new(
        new InMemoryAttendancePunchRepository(Store),
        new InMemoryAttendanceRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemorySystemSettingRepository(Store),
        CreateNetworkAccessService(),
        new FakeBlindIndexer(),
        Store,
        CurrentUser,
        Clock);

    /// <summary>Dashboard chấm công (quyết định 89).</summary>
    public AttendanceDashboardService CreateAttendanceDashboardService() => new(
        new InMemoryAttendancePunchRepository(Store),
        new InMemoryAttendanceRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemorySystemSettingRepository(Store),
        CurrentUser,
        Clock);

    public CapturingDutyRosterPdf DutyPdf { get; } = new();

    /// <summary>Lịch trực (quyết định 81c): PDF giữ lại ở <see cref="DutyPdf"/>, Excel ở <see cref="XlsxWriter"/>.</summary>
    public DutyRosterService CreateDutyRosterService() => new(
        new InMemoryDutyRosterRepository(Store),
        new InMemoryAttendanceRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        CreateSettingsService(),
        DutyPdf,
        [XlsxWriter, CsvWriter],
        Store,
        CurrentUser,
        Clock,
        CreatePushNotifier());

    public CapturingOvertimeSummaryPdf OvertimePdf { get; } = new();

    public CapturingOvertimeSummaryWorkbook OvertimeWorkbook { get; } = new();

    /// <summary>
    /// Làm thêm giờ (quyết định 81d): PDF giữ lại ở <see cref="OvertimePdf"/>, Excel cùng khung bản in ở <see cref="OvertimeWorkbook"/>,
    /// Excel dạng bảng dữ liệu (toàn viện, chi tiết) ở <see cref="XlsxWriter"/>.
    /// </summary>
    public OvertimeService CreateOvertimeService() => new(
        new InMemoryOvertimeRepository(Store),
        new InMemoryAttendanceRepository(Store),
        new InMemoryAttendancePunchRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemorySystemSettingRepository(Store),
        CreateSettingsService(),
        OvertimePdf,
        OvertimeWorkbook,
        [CsvWriter, XlsxWriter],
        Store,
        CurrentUser,
        Clock,
        CreatePushNotifier());

    /// <summary>Thu nhập tăng thêm (quyết định 81e): file Excel nhập Mã TCKT đọc qua <see cref="TabularReader"/>.</summary>
    public BonusService CreateBonusService() => new(
        new InMemoryBonusRepository(Store),
        new InMemoryAttendanceRepository(Store),
        new InMemoryPersonnelRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemorySystemSettingRepository(Store),
        CreateSettingsService(),
        TabularReader,
        BonusWorkbook,
        BonusPdf,
        Store,
        CurrentUser,
        Clock);

    public CapturingBonusPdf BonusPdf { get; } = new();

    public CapturingBonusWorkbook BonusWorkbook { get; } = new();

    public CapturingAttendanceWorkbookWriter AttendanceWorkbooks { get; } = new();

    public AttendanceExportService CreateAttendanceExportService() => new(
        CreateAttendanceService(),
        new InMemoryAttendanceRepository(Store),
        new InMemoryDepartmentRepository(Store),
        CreateSettingsService(),
        CreateBonusService(),
        AttendanceWorkbooks);

    public PersonnelService CreatePersonnelService() => new(
        new InMemoryPersonnelRepository(Store),
        CreateSettingsService(),
        LeaveForms,
        Store,
        CurrentUser,
        Clock);

    public CapturingCriticalLogbookPdf CriticalPdf { get; } = new();

    public SequentialCriticalNumbers CriticalNumbers { get; } = new();

    public CriticalSettingsService CreateCriticalSettingsService() => new(
        new InMemorySystemSettingRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        new FakeRequestContext(),
        Clock);

    public CriticalCatalogService CreateCriticalCatalogService() => new(new InMemoryCriticalResultRepository(Store), Store, CurrentUser, Clock);

    public PatientSourceService CreatePatientSourceService() => new(
        PatientSource,
        new InMemoryPatientRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        Clock,
        CurrentUser,
        new FakeRequestContext(),
        Microsoft.Extensions.Options.Options.Create(HisOptions));

    public CriticalResultService CreateCriticalResultService() => new(
        new InMemoryCriticalResultRepository(Store),
        CriticalNumbers,
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock,
        CreateCriticalSettingsService(),
        CreatePatientSourceService(),
        CreatePushNotifier(),
        TreatmentOrders,
        CriticalChat);

    public Consent.Application.Chat.CriticalChatSignal CriticalChat { get; } = new();

    public StubTreatmentOrderSource TreatmentOrders { get; } = new();

    public CriticalDashboardService CreateCriticalDashboardService() => new(
        new InMemoryCriticalResultRepository(Store), new InMemoryDepartmentRepository(Store), CurrentUser, Clock, CreateCriticalSettingsService());

    public CriticalLogbookService CreateCriticalLogbookService() => new(
        new InMemoryCriticalResultRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        new FakeRequestContext(),
        Clock,
        CreateCriticalSettingsService(),
        CreateSettingsService(),
        CriticalPdf);

    public SequentialSampleNumbers SampleNumbers { get; } = new();

    public CapturingSampleRegistrationPdf SamplePdf { get; } = new();

    public CapturingSampleRegistrationListPdf SampleListPdf { get; } = new();

    public SampleUnitService CreateSampleUnitService() => new(new InMemorySampleUnitRepository(Store), Store, CurrentUser, Clock);

    public SampleSettingsService CreateSampleSettingsService() => new(
        new InMemorySystemSettingRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        new FakeRequestContext(),
        Clock);

    public SampleRegistrationService CreateSampleRegistrationService() => new(
        new InMemorySampleRegistrationRepository(Store),
        new InMemorySampleUnitRepository(Store),
        SampleNumbers,
        new InMemoryAuditLogRepository(Store),
        Store,
        CurrentUser,
        new FakeRequestContext(),
        Clock,
        CreateSettingsService(),
        CreateSampleSettingsService(),
        [XlsxWriter, CsvWriter],
        SamplePdf,
        SampleListPdf);

    public NursingReportService CreateNursingReportService() => new(
        new InMemoryNursingReportRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock,
        CreateSettingsService(),
        NursingDocuments,
        new InMemorySystemSettingRepository(Store));

    public NursingSummaryService CreateNursingSummaryService() => new(
        new InMemoryNursingReportRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        DailyStatistics,
        Store,
        CurrentUser,
        Clock,
        CreateSettingsService(),
        NursingDocuments,
        NursingDocuments,
        new InMemorySystemSettingRepository(Store));

    public NursingDelegationService CreateNursingDelegationService() => new(
        new InMemoryNursingReportRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        Store,
        CurrentUser,
        Clock,
        new InMemorySystemSettingRepository(Store));

    public Consent.Application.Announcements.AnnouncementService CreateAnnouncementService() => new(
        new InMemoryAnnouncementRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        CurrentUser,
        Clock);

    public TestAssignmentService CreateTestAssignmentService() => new(
        new InMemoryTestAssignmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryRoleRepository(Store),
        new InMemoryDepartmentRepository(Store),
        Store,
        CurrentUser,
        Clock,
        [XlsxWriter, CsvWriter]);

    public NursingDashboardService CreateNursingDashboardService() => new(
        new InMemoryNursingReportRepository(Store),
        new InMemoryDepartmentRepository(Store),
        Clock);

    /// <summary>Đã cấu hình API thông tin người bệnh và quản trị đã bật gắn lượt tiếp nhận (quyết định 25).</summary>
    public void TurnOnEncounters()
    {
        EncounterSource.IsEnabled = true;
        Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.EncountersEnabled, "true", Clock.UtcNow));
    }

    public ConsentFormExportService CreateConsentFormExportService() => new(
        new InMemoryConsentFormRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryUserRepository(Store),
        new InMemoryExportJobRepository(Store),
        new InMemoryAuditLogRepository(Store),
        Store,
        Clock,
        CurrentUser,
        new FakeRequestContext(),
        [XlsxWriter, CsvWriter],
        new ConsentFormExportRequestValidator());

    public ReportService CreateReportService() => new(
        new InMemoryConsentStatisticsRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        Clock,
        CurrentUser);

    public OutpatientTimelineService CreateOutpatientTimelineService() => new(
        new InMemoryConsentStatisticsRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        new InMemoryOutpatientAssessmentRepository(Store),
        CreateSigningTimeSettingsService(),
        Clock,
        CurrentUser);

    public DashboardService CreateDashboardService() => new(
        new InMemoryConsentFormRepository(Store),
        new InMemoryConsentStatisticsRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        Clock,
        CurrentUser);

    public StubPatientSource PatientSource { get; } = new();

    public KioskService CreateKioskService() => new(
        new InMemoryUserRepository(Store),
        new InMemoryDepartmentRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        new InMemorySystemSettingRepository(Store),
        new InMemoryPatientRepository(Store),
        PatientSource,
        new InMemoryConsentFormRepository(Store),
        FormNumbers,
        new InMemoryAuditLogRepository(Store),
        Store,
        Clock,
        CurrentUser,
        new FakeRequestContext(),
        Microsoft.Extensions.Options.Options.Create(HisOptions),
        new PatientRequestValidator(Clock),
        CreateFormInheritanceService(),
        Microsoft.Extensions.Options.Options.Create(KioskFingerprint));

    public KioskSettingsService CreateKioskSettingsService() => new(
        new InMemorySystemSettingRepository(Store),
        new InMemoryConsentTemplateRepository(Store),
        Store,
        Clock);

    public RecordingTabularWriter XlsxWriter { get; } = new(ExportFormat.Xlsx);

    public RecordingTabularWriter CsvWriter { get; } = new(ExportFormat.Csv);

    public SequentialFormNumbers FormNumbers { get; } = new();

    public InMemoryDocumentStore Documents { get; } = new();

    public RecordingPdfRenderer Pdf { get; } = new();

    /// <summary>Xuất PDF phiếu đã ký ra thư mục theo quy tắc đặt tên (quyết định 113).</summary>
    public PdfExportService CreatePdfExportService() => new(
        CreateConsentFormService(),
        CreateConsentEncounterService(),
        new InMemoryPdfExportRepository(Store),
        new InMemorySystemSettingRepository(Store),
        Documents,
        new InMemoryUserRepository(Store),
        Watermarker,
        Emr,
        new InMemoryEmrRepository(Store),
        Store,
        Clock,
        CurrentUser);

    /// <summary>HIS giả lập nhận PDF phiếu đã ký (quyết định 196).</summary>
    public FakeEmrGateway Emr { get; } = new();

    /// <summary>Hàng tự gửi đang chạy hay nghỉ (quyết định 206).</summary>
    public Consent.Application.Emr.EmrQueueState EmrQueue { get; } = new();

    public Consent.Application.Emr.EmrSettingsService CreateEmrSettingsService() => new(
        new InMemorySystemSettingRepository(Store),
        Emr,
        new Consent.Application.Emr.EmrContacts(
            new InMemoryRoleRepository(Store), new InMemoryUserRepository(Store), new InMemoryPushSubscriptionRepository(Store), PushSender),
        EmrQueue,
        Store,
        Clock);

    public Consent.Application.Emr.EmrAutoForms CreateEmrAutoForms() =>
        new(Emr, new InMemoryEmrRepository(Store), CreateEmrSettingsService(), CreateConsentEncounterService(), Clock);

    public Consent.Application.Emr.EmrPlaceService CreateEmrPlaceService() =>
        new(Emr, new InMemoryConsentTemplateRepository(Store), new InMemoryEmrRepository(Store), Store, Clock, CurrentUser);

    public Consent.Application.Emr.HisAccountLinkService CreateHisAccountLinkService() => new(
        Emr, new InMemoryEmrRepository(Store), CreateEmrSettingsService(), CreateEmrAutoForms(), new InMemoryAuditLogRepository(Store),
        new FakeRequestContext(), Store, Clock, CurrentUser);

    public Consent.Application.Emr.EmrFormReader CreateEmrFormReader() => new(
        new InMemoryConsentTemplateRepository(Store),
        Pdf,
        new InMemoryConsentFormRepository(Store),
        new InMemoryOutpatientAssessmentRepository(Store),
        CreateConsentFormService(),
        CreateOutpatientAssessmentService());

    public Consent.Application.Emr.EmrFormAccess CreateEmrFormAccess() =>
        new(CreateConsentFormService(), CreateOutpatientAssessmentService(), CreateEmrFormReader(), CurrentUser);

    public Consent.Application.Emr.EmrSender CreateEmrSender() => new(
        CreateConsentEncounterService(),
        new InMemoryPatientRepository(Store),
        Documents,
        Emr,
        new InMemoryEmrRepository(Store),
        EmrQueue,
        Store,
        Clock);

    public Consent.Application.Emr.EmrFilingService CreateEmrFilingService() => new(
        CreateEmrFormAccess(),
        new InMemoryPdfExportRepository(Store),
        new InMemoryOutpatientAssessmentRepository(Store),
        new InMemoryPatientRepository(Store),
        new InMemoryUserRepository(Store),
        Emr,
        new InMemoryEmrRepository(Store),
        CreateEmrSettingsService(),
        CreateHisAccountLinkService(),
        CreateEmrSender(),
        EmrQueue,
        Store,
        Clock,
        CurrentUser);

    public Consent.Application.Emr.EmrReconciliation CreateEmrReconciliation() => new(
        CreateEmrFormAccess(), Emr, new InMemoryEmrRepository(Store), CreateEmrSettingsService(), CreateEmrSender(), EmrQueue, Store, Clock);

    public Consent.Application.Emr.EmrAutoSender CreateEmrAutoSender() => new(
        CreateEmrAutoForms(),
        CreateEmrFormReader(),
        CreateEmrSender(),
        CreateEmrSettingsService(),
        Emr,
        new InMemoryEmrRepository(Store),
        new InMemoryUserRepository(Store),
        Store,
        Clock);

    public Consent.Application.Emr.EmrNotices CreateEmrNotices() => new(
        CreateEmrSettingsService(), CreateEmrReconciliation(), Emr, new InMemoryEmrRepository(Store), EmrQueue, CreatePushNotifier(), Store, Clock);

    /// <summary>Một lượt của hàng tự gửi (quyết định 206), mỗi việc trong một phạm vi riêng như trên máy chủ.</summary>
    public Consent.Application.Emr.EmrQueueRunner CreateEmrQueueRunner() => new(new EmrScopes(this), EmrQueue, Clock);

    public AssessmentPdfExportService CreateAssessmentPdfExportService() => new(
        CreatePdfExportService(),
        CreateOutpatientAssessmentService(),
        new InMemoryOutpatientAssessmentRepository(Store),
        Pdf,
        Store,
        Clock,
        CurrentUser);
}
