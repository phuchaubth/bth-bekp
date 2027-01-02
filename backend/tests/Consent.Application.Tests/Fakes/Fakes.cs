using Consent.Domain.Announcements;
using Consent.Domain.Attendance;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Consent.Application.Abstractions;
using Consent.Application.Auditing;
using Consent.Application.Exports;
using Consent.Application.Reports;
using Consent.Domain.Exports;
using Consent.Domain.Settings;
using Consent.Domain.Testing;
using Consent.Application.Patients;
using Consent.Application.Users;
using Consent.Domain.Auditing;
using Consent.Domain.CriticalResults;
using Consent.Domain.Departments;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Domain.NursingReports;
using Consent.Domain.Patients;
using Consent.Domain.Personnel;
using Consent.Domain.QualityControl;
using Consent.Shared;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Equipment;
using Consent.Domain.Meetings;

namespace Consent.Application.Tests.Fakes;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 11, 8, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>Băm giả lập: "hashed:" + mật khẩu; "legacy:" + mật khẩu mô phỏng cần băm lại.</summary>
internal sealed class FakePasswordHasher : IPasswordHasher
{
    public string Hash(string password) => "hashed:" + password;

    public PasswordVerification Verify(string passwordHash, string password) =>
        passwordHash == "hashed:" + password ? PasswordVerification.Success
        : passwordHash == "legacy:" + password ? PasswordVerification.SuccessRehashNeeded
        : PasswordVerification.Failed;
}

internal sealed class FakeTokenService(IClock clock) : ITokenService
{
    private int _counter;

    public AccessTokenClaims? LastClaims { get; private set; }

    public AccessToken CreateAccessToken(AccessTokenClaims claims)
    {
        LastClaims = claims;
        return new AccessToken($"access-{++_counter}", clock.UtcNow.AddMinutes(15));
    }

    public SigningTokenClaims? LastSigningClaims { get; private set; }

    public AccessToken CreateSigningToken(SigningTokenClaims claims)
    {
        LastSigningClaims = claims;
        return new AccessToken($"signing-{claims.FormIds.Count}-{claims.SessionId:N}", clock.UtcNow.AddMinutes(30));
    }

    public string GenerateRefreshToken() => "refresh-" + Guid.NewGuid().ToString("N");

    public string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken))).ToLowerInvariant();
}

internal sealed class FakeRequestContext : IRequestContext
{
    /// <summary>Địa chỉ máy gửi yêu cầu (đổi được để giả lập máy trong hoặc ngoài mạng bệnh viện, quyết định 80).</summary>
    public string? IpAddress { get; set; } = "127.0.0.1";

    public string? UserAgent { get; set; } = "unit-test";

    public string? CorrelationId { get; set; } = "trace-unit-test";
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public bool IsAuthenticated => UserId is not null;

    public string? UserName { get; set; }

    public Guid? DepartmentId { get; set; }

    /// <summary>Khoa/phòng khác (quyết định 41), như claim <c>dept_other</c> của access token.</summary>
    public List<Guid> AdditionalDepartmentIds { get; } = [];

    public IReadOnlyList<Guid> DepartmentIds =>
        DepartmentId is { } primary ? [primary, .. AdditionalDepartmentIds.Where(id => id != primary).Distinct()] : [];

    public HashSet<string> Permissions { get; } = [];

    public HashSet<string> Roles { get; } = [];

    public IReadOnlyList<Guid> SigningFormIds { get; set; } = [];

    public Guid? SigningSessionId { get; set; }

    public bool IsSigningOnDevice { get; set; }

    public bool HasPermission(string permission) => Permissions.Contains(permission);

    public bool IsStaff => Consent.Domain.Authorization.PermissionCatalog.IsStaff(Permissions);

    public bool IsInRole(string roleCode) => Roles.Contains(roleCode);
}

/// <summary>"Cơ sở dữ liệu" trong bộ nhớ dùng chung cho các repository giả.</summary>
internal sealed class InMemoryStore : IUnitOfWork
{
    public List<User> Users { get; } = [];

    public List<Role> Roles { get; } = [];

    public List<Department> Departments { get; } = [];

    public List<RefreshToken> RefreshTokens { get; } = [];

    public List<AuditLog> AuditLogs { get; } = [];

    public List<Patient> Patients { get; } = [];

    /// <summary>Phạm vi của lần tìm người bệnh gần nhất (quyết định 41).</summary>
    public PatientScope? LastPatientScope { get; set; }

    public List<ConsentTemplate> ConsentTemplates { get; } = [];

    public List<ConsentForm> ConsentForms { get; } = [];

    public List<RemoteSigningLink> RemoteSigningLinks { get; } = [];

    public List<ExportJob> ExportJobs { get; } = [];

    /// <summary>Phiếu đã xuất PDF ra thư mục (quyết định 114).</summary>
    public List<ConsentFormPdfExport> ConsentFormPdfExports { get; } = [];

    public List<SystemSetting> SystemSettings { get; } = [];

    public List<RemoteAccessRequest> RemoteAccessRequests { get; } = [];

    public List<Consent.Domain.Notifications.PushSubscription> PushSubscriptions { get; } = [];

    public List<NursingDailyReport> NursingReports { get; } = [];

    public List<NursingReportDepartment> NursingDepartments { get; } = [];

    public List<NursingDailyStatistics> NursingStatistics { get; } = [];

    public List<NursingDepartmentStatistics> NursingDepartmentStatistics { get; } = [];

    public List<NursingReportDelegation> NursingDelegations { get; } = [];

    public List<TestAssignment> TestAssignments { get; } = [];

    public List<Announcement> Announcements { get; } = [];

    public List<AnnouncementImage> AnnouncementImages { get; } = [];

    public HashSet<(Guid AnnouncementId, Guid UserId)> AnnouncementReads { get; } = [];

    public List<QcMeter> QcMeters { get; } = [];

    public List<QcLot> QcLots { get; } = [];

    public List<QcBook> QcBooks { get; } = [];

    public List<CriticalTest> CriticalTests { get; } = [];

    public List<CriticalResult> CriticalResults { get; } = [];

    /// <summary>Đơn vị gửi mẫu và phiếu đăng ký người bệnh của đơn vị (quyết định 118).</summary>
    public List<Consent.Domain.SampleRegistrations.SampleUnit> SampleUnits { get; } = [];

    public List<Consent.Domain.SampleRegistrations.SampleRegistration> SampleRegistrations { get; } = [];

    /// <summary>Bộ lọc của lần tìm phiếu gửi mẫu gần nhất (phạm vi đơn vị đã xác định).</summary>
    public Consent.Application.SampleRegistrations.SampleRegistrationSearch? LastSampleSearch { get; set; }

    /// <summary>Phiếu nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137).</summary>
    public List<Consent.Domain.OutpatientAssessments.OutpatientAssessment> OutpatientAssessments { get; } = [];

    public List<Consent.Domain.SigningTimes.SigningTimeRequest> SigningTimeRequests { get; } = [];

    public Consent.Application.OutpatientAssessments.OutpatientAssessmentSearch? LastAssessmentSearch { get; set; }

    public List<EquipmentType> EquipmentTypes { get; } = [];

    public List<Asset> Assets { get; } = [];

    public List<AssetEvent> AssetEvents { get; } = [];

    public List<RepairTicket> RepairTickets { get; } = [];

    public List<EquipmentHoliday> EquipmentHolidays { get; } = [];

    public List<EquipmentCriticalDepartment> CriticalDepartments { get; } = [];

    public List<MaintenancePlan> MaintenancePlans { get; } = [];

    public List<MaintenanceOrder> MaintenanceOrders { get; } = [];

    public List<InventoryAudit> InventoryAudits { get; } = [];

    public List<TransferTicket> Transfers { get; } = [];

    public List<DisposalCase> Disposals { get; } = [];

    public List<InspectionSchedule> InspectionSchedules { get; } = [];

    public List<DepreciationRegulation> DepreciationRegulations { get; } = [];

    public List<DepreciationCategory> DepreciationCategories { get; } = [];

    public List<DepreciationTypeMapping> DepreciationMappings { get; } = [];

    public List<AssetFinance> AssetFinances { get; } = [];

    public List<AssetCostChange> AssetCostChanges { get; } = [];

    public List<DepreciationPeriod> DepreciationPeriods { get; } = [];

    public List<DepreciationLine> DepreciationLines { get; } = [];

    public List<InspectionRecord> InspectionRecords { get; } = [];

    public List<EmployeeProfile> EmployeeProfiles { get; } = [];

    public List<LeaveEntitlement> LeaveEntitlements { get; } = [];

    public List<LeaveRequest> LeaveRequests { get; } = [];

    public List<AttendanceSymbol> AttendanceSymbols { get; } = [];

    public List<AttendanceHoliday> AttendanceHolidays { get; } = [];

    public List<AttendanceSheet> AttendanceSheets { get; } = [];

    public List<DutyRoster> DutyRosters { get; } = [];

    public List<DutySwapRequest> DutySwapRequests { get; } = [];

    public List<AttendanceConfirmation> AttendanceConfirmations { get; } = [];

    public List<AttendanceCorrection> AttendanceCorrections { get; } = [];

    public List<AttendanceCampus> AttendanceCampuses { get; } = [];

    public List<AttendanceDepartmentRule> AttendanceDepartmentRules { get; } = [];

    public List<AttendanceExemption> AttendanceExemptions { get; } = [];

    public List<AttendanceDevice> AttendanceDevices { get; } = [];

    public List<AttendancePunch> AttendancePunches { get; } = [];

    public List<AttendanceExplanation> AttendanceExplanations { get; } = [];

    /// <summary>Đề nghị làm thêm giờ (quyết định 81d).</summary>
    public List<OvertimeRequest> OvertimeRequests { get; } = [];

    /// <summary>Nhóm của bảng thu nhập tăng thêm (quyết định 81e).</summary>
    public List<BonusGroup> BonusGroups { get; } = [];

    /// <summary>Bảng thu nhập tăng thêm theo tháng (quyết định 81e).</summary>
    public List<BonusSheet> BonusSheets { get; } = [];

    /// <summary>Mã QR điểm danh đã dùng (quyết định 94), đã lưu.</summary>
    public List<AttendanceQrUse> AttendanceQrUses { get; } = [];

    /// <summary>Mã QR vừa ghi, chưa lưu: lưu thì kiểm tra khóa duy nhất như cơ sở dữ liệu.</summary>
    public List<AttendanceQrUse> PendingQrUses { get; } = [];

    /// <summary>Đẩy PDF lên HIS (quyết định 196): nơi lưu, liên kết tài khoản, lần gửi.</summary>
    public List<Consent.Domain.Emr.EmrFilingPlace> EmrFilingPlaces { get; } = [];

    public List<Consent.Domain.Emr.HisAccountLink> HisAccountLinks { get; } = [];

    public List<Consent.Domain.Emr.EmrSubmission> EmrSubmissions { get; } = [];

    public int SaveCount { get; private set; }

    /// <summary>
    /// Lần lưu (đếm từ 1, theo <see cref="SaveCount"/>) báo xung đột như CSDL khi bản ghi vừa được người khác cập nhật (quyết định
    /// 127). Kho trong bộ nhớ không theo dõi thay đổi: <see cref="RejectChanges"/> chỉ bỏ nhật ký thêm từ lần lưu được trước.
    /// </summary>
    public Func<int, bool>? ConflictOnSave { get; set; }

    public int RejectCount { get; private set; }

    private int savedAuditCount;

    public void RejectChanges()
    {
        RejectCount++;
        AuditLogs.RemoveRange(savedAuditCount, AuditLogs.Count - savedAuditCount);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        if (ConflictOnSave?.Invoke(SaveCount) == true)
        {
            throw new Consent.Application.Common.ConflictException("Dữ liệu vừa được người khác cập nhật. Vui lòng tải lại và thử lại.");
        }

        if (PendingQrUses.Count > 0)
        {
            var pending = PendingQrUses.ToList();
            PendingQrUses.Clear();
            if (pending.Any(p => AttendanceQrUses.Any(u => u.Kind == p.Kind && u.ScopeId == p.ScopeId && u.Step == p.Step && u.Seq == p.Seq)))
            {
                throw new Consent.Application.Common.ConflictException("Dữ liệu bị trùng với bản ghi đã có.");
            }

            AttendanceQrUses.AddRange(pending);
        }

        savedAuditCount = AuditLogs.Count;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryUserRepository(InMemoryStore store) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Find(u => u.Id == id));

    public Task<User?> GetByUserNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Find(u => u.UserName == normalizedUserName));

    public Task<User?> GetByHisCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Find(u => u.HisCode == normalizedCode && !u.IsDeleted));

    public Task<IReadOnlyDictionary<Guid, string>> ListAvatarsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(
            store.Users.Where(u => u.AvatarCode is not null && !u.IsDeleted).ToDictionary(u => u.Id, u => u.AvatarCode!));

    public Task<bool> AnyInDepartmentAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Exists(u => u.DepartmentIds.Contains(departmentId)));

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(store.Users.Count > 0);

    public Task<int> CountActiveUsersInRoleAsync(Guid roleId, Guid? excludeUserId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Count(u => u.IsActive && u.Id != excludeUserId && u.RoleIds.Contains(roleId)));

    public Task<int> CountUsersInRoleAsync(Guid roleId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Count(u => u.RoleIds.Contains(roleId)));

    public Task<IReadOnlyList<User>> ListActiveInRolesAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<User>>([.. store.Users.Where(u => u.IsActive && u.RoleIds.Any(roleIds.Contains))]);

    public Task<PagedResult<UserListItemDto>> SearchAsync(UserQuery query, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var items = store.Users
            .Where(u => !u.IsDeleted && (query.IsActive is null || u.IsActive == query.IsActive))
            .Where(u => query.Keyword is null || u.FullName.Contains(query.Keyword, StringComparison.OrdinalIgnoreCase))
            .Select(u => new UserListItemDto(u.Id, u.UserName, u.FullName, u.Title, u.DepartmentId, null, [], u.IsActive, u.IsLockedOut(nowUtc), u.LastLoginAtUtc, u.IsKioskLookupLocked(nowUtc)))
            .ToList();
        return Task.FromResult(new PagedResult<UserListItemDto>(items, query.Page, query.PageSize, items.Count));
    }

    public void Add(User user) => store.Users.Add(user);
}

internal sealed class InMemoryRoleRepository(InMemoryStore store) : IRoleRepository
{
    public Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Role>>([.. store.Roles]);

    public Task<Role?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.Roles.Find(r => r.Id == id));

    public Task<IReadOnlyList<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Role>>([.. store.Roles.Where(r => ids.Contains(r.Id))]);

    public void Add(Role role) => store.Roles.Add(role);

    public void Remove(Role role) => store.Roles.Remove(role);
}

internal sealed class InMemoryDepartmentRepository(InMemoryStore store) : IDepartmentRepository
{
    public Task<IReadOnlyList<Department>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Department>>([.. store.Departments.Where(d => includeInactive || d.IsActive)]);

    public Task<Department?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.Departments.Find(d => d.Id == id));

    public Task<bool> CodeExistsAsync(string normalizedCode, Guid? excludeId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Departments.Exists(d => d.Code == normalizedCode && d.Id != excludeId));

    public void Add(Department department) => store.Departments.Add(department);

    public void Remove(Department department) => store.Departments.Remove(department);
}

internal sealed class InMemoryRefreshTokenRepository(InMemoryStore store) : IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(store.RefreshTokens.Find(t => t.TokenHash == tokenHash));

    public Task<IReadOnlyList<RefreshToken>> GetActiveByFamilyAsync(Guid familyId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RefreshToken>>([.. store.RefreshTokens.Where(t => t.FamilyId == familyId && !t.IsRevoked)]);

    public Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RefreshToken>>([.. store.RefreshTokens.Where(t => t.UserId == userId && !t.IsRevoked)]);

    public void Add(RefreshToken token) => store.RefreshTokens.Add(token);
}

internal sealed class InMemoryAuditLogRepository(InMemoryStore store) : IAuditLogRepository
{
    public void Add(AuditLog auditLog) => store.AuditLogs.Add(auditLog);

    public Task<PagedResult<AuditLogDto>> SearchAsync(AuditLogQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(new PagedResult<AuditLogDto>([], query.Page, query.PageSize, 0));
}

internal sealed class InMemoryPatientRepository(InMemoryStore store) : IPatientRepository
{
    public Task<Patient?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.Patients.Find(p => p.Id == id));

    public Task<Patient?> FindByCitizenIdAsync(string citizenId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Patients.Find(p => p.CitizenId == citizenId));

    public Task<bool> PatientCodeExistsAsync(string patientCode, Guid? excludeId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Patients.Exists(p => p.PatientCode == patientCode && p.Id != excludeId));

    public Task<Patient?> FindByPatientCodeAsync(string patientCode, CancellationToken cancellationToken) =>
        Task.FromResult(store.Patients.Find(p => p.PatientCode == patientCode));

    public Task<PagedResult<PatientSummary>> SearchAsync(PatientQuery query, PatientScope scope, CancellationToken cancellationToken)
    {
        // Lọc theo phạm vi do kho dữ liệu thật (SQL) làm; ở đây chỉ ghi lại phạm vi nghiệp vụ truyền xuống.
        store.LastPatientScope = scope;
        var items = store.Patients
            .Where(p => query.IncludeInactive || p.IsActive)
            .Select(p => new PatientSummary(p.Id, p.PatientCode, p.FullName, p.DateOfBirth, p.Gender, p.CitizenId, p.HisVerifiedAtUtc, p.UpdatedAtUtc, p.DeactivatedAtUtc))
            .ToList();
        return Task.FromResult(new PagedResult<PatientSummary>(items, query.Page, query.PageSize, items.Count));
    }

    public Task<bool> HasFormsAsync(Guid patientId, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentForms.Exists(f => f.PatientId == patientId));

    public void Add(Patient patient) => store.Patients.Add(patient);

    public void Remove(Patient patient) => store.Patients.Remove(patient);
}

/// <summary>Nguồn thông tin người bệnh giả (API thông tin người bệnh): trả kết quả cấu hình sẵn, ghi lại các lần tra cứu.</summary>
internal sealed class StubPatientSource : IPatientSource
{
    public bool IsEnabled { get; set; } = true;

    public PatientSourceResult Result { get; set; } = PatientSourceResult.NotFound;

    public bool Throws { get; set; }

    public List<(string? PatientCode, string? CitizenId)> Calls { get; } = [];

    public Task<PatientSourceResult> FindAsync(string? patientCode, string? citizenId, CancellationToken cancellationToken)
    {
        Calls.Add((patientCode, citizenId));
        return Throws ? throw new HttpRequestException("Không kết nối được.") : Task.FromResult(Result);
    }
}

/// <summary>
/// Nguồn lượt tiếp nhận giả (quyết định 25): lượt của từng người bệnh theo mã y tế hoặc số CCCD, lọc theo khoảng ngày như
/// API thật (từ đầu ngày bắt đầu đến hết ngày kết thúc). Mặc định tắt, như cấu hình mặc định của bệnh viện.
/// </summary>
/// <summary>Y lệnh điều trị giả lập trên HIS (quyết định 135): trả mọi y lệnh đã đặt, không lọc theo ngày.</summary>
internal sealed class StubTreatmentOrderSource : ITreatmentOrderSource
{
    public TreatmentOrderSourceStatus Status { get; set; } = TreatmentOrderSourceStatus.Found;

    public List<ExternalTreatmentOrder> Orders { get; } = [];

    public List<(string PatientCode, DateOnly From, DateOnly To)> Calls { get; } = [];

    public Task<TreatmentOrderSourceResult> FindAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        Calls.Add((patientCode, from, to));
        return Task.FromResult(new TreatmentOrderSourceResult(Status, Status == TreatmentOrderSourceStatus.Found ? [.. Orders] : []));
    }
}

internal sealed class StubEncounterSource : IEncounterSource
{
    public bool IsEnabled { get; set; }

    public bool Unavailable { get; set; }

    public bool Throws { get; set; }

    /// <summary>Mã y tế hoặc số CCCD mà lần tra theo nó báo không lấy được (lỗi một cách tra, quyết định 125).</summary>
    public HashSet<string> UnavailableKeys { get; } = new(StringComparer.Ordinal);

    /// <summary>Mã y tế hoặc số CCCD mà lần tra theo nó lỗi kết nối (ném lỗi).</summary>
    public HashSet<string> ThrowingKeys { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, List<ExternalEncounter>> ByPatientKey { get; } = new(StringComparer.Ordinal);

    public List<(string? PatientCode, string? CitizenId, DateOnly From, DateOnly To)> Calls { get; } = [];

    /// <param name="hisPatientCode">Mã người bệnh trên HIS của lượt (quyết định 127); null như API bản cũ khi tra theo mã, CCCD.</param>
    public ExternalEncounter Add(
        string patientKey, string encounterNo, DateTime receivedAt, string? place = null, string? receivedBy = null, string? hisPatientCode = null)
    {
        var encounter = new ExternalEncounter(encounterNo, receivedAt, place, receivedBy, PatientCode: hisPatientCode);
        if (!ByPatientKey.TryGetValue(patientKey, out var list))
        {
            ByPatientKey[patientKey] = list = [];
        }

        list.Add(encounter);
        return encounter;
    }

    public Task<EncounterSourceResult> FindAsync(
        string? patientCode, string? citizenId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        Calls.Add((patientCode, citizenId, from, to));
        var key = patientCode ?? citizenId ?? string.Empty;
        if (Throws || ThrowingKeys.Contains(key))
        {
            throw new HttpRequestException("Không kết nối được (giả lập).");
        }

        // Như API thật: mỗi lần tra nhận đúng một trong hai (mã y tế hoặc số CCCD), sai thì trả 400 (không lấy được).
        if (Unavailable || UnavailableKeys.Contains(key) || (patientCode is null) == (citizenId is null))
        {
            return Task.FromResult(EncounterSourceResult.Unavailable);
        }

        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        List<ExternalEncounter> found = ByPatientKey.TryGetValue(key, out var list)
            ? [.. list.Where(e => e.ReceivedAt >= start && e.ReceivedAt < end)]
            : [];
        return Task.FromResult(new EncounterSourceResult(EncounterSourceStatus.Found, found));
    }

    /// <summary>
    /// Lượt mà lần tra theo họ tên trả về (quyết định 126), đúng như nguồn gửi lên: chỉ lọc theo khoảng ngày, chưa lọc họ tên,
    /// năm sinh (để kiểm tra máy chủ tự đối chiếu lại).
    /// </summary>
    public List<ExternalEncounter> ByName { get; } = [];

    /// <summary>Kết quả tra theo họ tên khác "tìm thấy" (chưa hỗ trợ, không lấy được).</summary>
    public EncounterSourceStatus? NameStatus { get; set; }

    public bool NameThrows { get; set; }

    /// <summary>Lần tra theo họ tên treo đến khi bị hủy (kiểm tra thời gian chờ).</summary>
    public bool NameHangs { get; set; }

    public List<(string FullName, int BirthYear, DateOnly From, DateOnly To)> NameCalls { get; } = [];

    public ExternalEncounter AddByName(
        string encounterNo, DateTime receivedAt, string? hisPatientCode, string hisFullName, int hisBirthYear, string? place = null)
    {
        var encounter = new ExternalEncounter(
            encounterNo, receivedAt, place, null, new ExternalEncounterPatient(hisPatientCode, hisFullName, hisBirthYear));
        ByName.Add(encounter);
        return encounter;
    }

    public async Task<EncounterSourceResult> FindByNameAsync(
        string fullName, int birthYear, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        NameCalls.Add((fullName, birthYear, from, to));
        if (NameHangs)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (Throws || NameThrows)
        {
            throw new HttpRequestException("Không kết nối được (giả lập).");
        }

        if (Unavailable)
        {
            return EncounterSourceResult.Unavailable;
        }

        if (NameStatus is { } status)
        {
            return new EncounterSourceResult(status, []);
        }

        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return new EncounterSourceResult(EncounterSourceStatus.Found, [.. ByName.Where(e => e.ReceivedAt >= start && e.ReceivedAt < end)]);
    }
}

/// <summary>HIS giả cho kiểm thử: trả kết quả cấu hình sẵn, có thể mô phỏng lỗi hoặc treo (để kiểm tra timeout).</summary>
internal sealed class StubHisGateway : IHisGateway
{
    public bool IsEnabled { get; set; } = true;

    public HisLookupResult Result { get; set; } = HisLookupResult.NotFound;

    public bool Throw { get; set; }

    public bool Hang { get; set; }

    public int Calls { get; private set; }

    public async Task<HisLookupResult> FindPatientByCitizenIdAsync(string citizenId, CancellationToken cancellationToken)
    {
        Calls++;
        if (Throw)
        {
            throw new HttpRequestException("HIS lỗi (giả lập).");
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return Result;
    }

    public static HisLookupResult Found(string patientCode) => new(
        HisLookupStatus.Found,
        new HisPatient(patientCode, null, null, "BHYT", "DN4790000000002", null, new HisEncounter("TN001", null, "Khoa Khám bệnh", "Phòng khám 1")));
}

internal sealed class InMemoryConsentTemplateRepository(InMemoryStore store) : IConsentTemplateRepository
{
    public Task<IReadOnlyList<ConsentTemplate>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConsentTemplate>>(store.ConsentTemplates.Where(t => includeInactive || t.IsActive).ToList());

    public Task<ConsentTemplate?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentTemplates.FirstOrDefault(t => t.Id == id));

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentTemplates.Any(t => t.Code == code));

    public Task<bool> HasEverBeenPublishedAsync(
        string code, IReadOnlyList<Guid>? departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentTemplates.Any(t => t.Code == code
            && t.Versions.Any(v => v.Status != TemplateVersionStatus.Draft)
            && (departmentIds is null || t.DepartmentId is not { } departmentId || departmentIds.Contains(departmentId))));

    public Task<ConsentTemplateVersion?> GetVersionAsync(Guid versionId, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentTemplates.SelectMany(t => t.Versions).FirstOrDefault(v => v.Id == versionId));

    public void Add(ConsentTemplate template) => store.ConsentTemplates.Add(template);
}

internal sealed class InMemoryConsentFormRepository(InMemoryStore store) : IConsentFormRepository
{
    public Task<ConsentForm?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentForms.FirstOrDefault(f => f.Id == id));

    public Task<IReadOnlyList<ConsentForm>> ListByBundleAsync(Guid bundleId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConsentForm>>([.. store.ConsentForms.Where(f => f.BundleId == bundleId).OrderBy(f => f.FormNo, StringComparer.Ordinal)]);

    public Task<IReadOnlyList<EncounterFormRecord>> ListByEncountersAsync(
        Guid patientId, IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EncounterFormRecord>>(
        [
            .. store.ConsentForms
                .Where(f => f.PatientId == patientId && f.EncounterNo is { } no && encounterNos.Contains(no, StringComparer.OrdinalIgnoreCase))
                .OrderBy(f => f.FormNo, StringComparer.Ordinal)
                .Select(f => new EncounterFormRecord(
                    f.EncounterNo!, f.Id, f.FormNo, store.ConsentTemplates.Single(t => t.Id == f.TemplateId).Name, f.Status)),
        ]);

    public Task<IReadOnlyList<Consent.Application.OutpatientAssessments.RegistrationFormRecord>> ListByTemplateAsync(
        Guid patientId, Guid templateId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Consent.Application.OutpatientAssessments.RegistrationFormRecord>>(
        [
            .. store.ConsentForms
                .Where(f => f.PatientId == patientId && f.TemplateId == templateId
                    && f.Status is not (ConsentFormStatus.Cancelled or ConsentFormStatus.Revoked))
                .OrderBy(f => f.CreatedAtUtc)
                .Select(f => new Consent.Application.OutpatientAssessments.RegistrationFormRecord(
                    f.Id, f.FormNo, f.Status, f.PatientSignature is not null, f.EncounterNo, f.DepartmentId, f.CreatedAtUtc)),
        ]);

    public Task<IReadOnlyList<LinkedEncounter>> ListLinkedEncountersAsync(Guid patientId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LinkedEncounter>>(
        [
            .. store.ConsentForms
                .Where(f => f.PatientId == patientId
                            && f.Status == ConsentFormStatus.Completed
                            && f.EncounterNo is not null
                            && f.EncounterReceivedAt is not null)
                .Select(f => new LinkedEncounter(f.EncounterNo!, f.EncounterReceivedAt!.Value)),
            .. store.OutpatientAssessments
                .Where(a => a.PatientId == patientId && a.IsCompleted && a.EncounterNo is not null && a.EncounterReceivedAt is not null)
                .Select(a => new LinkedEncounter(a.EncounterNo!, a.EncounterReceivedAt!.Value)),
        ]);

    public Task<PagedResult<ConsentFormListItemDto>> SearchAsync(ConsentFormSearch query, CancellationToken cancellationToken)
    {
        var rows = Filter(query).OrderByDescending(f => f.CreatedAtUtc).ToList();
        var items = rows
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(f =>
            {
                var template = store.ConsentTemplates.Single(t => t.Id == f.TemplateId);
                var patient = store.Patients.Single(p => p.Id == f.PatientId);
                return new ConsentFormListItemDto(
                    f.Id, f.FormNo, f.Status, template.Id, template.Code, template.Name,
                    template.Versions.Single(v => v.Id == f.TemplateVersionId).VersionNo,
                    patient.Id, patient.FullName, patient.PatientCode, f.DepartmentId,
                    store.Departments.FirstOrDefault(d => d.Id == f.DepartmentId)?.Name ?? string.Empty,
                    store.Users.FirstOrDefault(u => u.Id == f.CreatedByUserId)?.FullName ?? string.Empty,
                    f.CreatedAtUtc, f.UpdatedAtUtc, f.Status == ConsentFormStatus.PendingSignature && f.PatientSignature is not null);
            })
            .ToList();
        return Task.FromResult(new PagedResult<ConsentFormListItemDto>(items, query.Page, query.PageSize, rows.Count));
    }

    public Task<ConsentFormRef?> FindReplacementAsync(Guid formId, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentForms.Where(f => f.ReplacesFormId == formId).Select(f => new ConsentFormRef(f.Id, f.FormNo))
            .FirstOrDefault());

    public Task<ConsentForm?> FindLatestCompletedAsync(
        Guid patientId, Guid templateId, Guid departmentId, DateTimeOffset completedSinceUtc, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentForms
            .Where(f => f.PatientId == patientId && f.TemplateId == templateId && f.DepartmentId == departmentId
                && f.Status == ConsentFormStatus.Completed && f.CompletedAtUtc >= completedSinceUtc)
            .OrderByDescending(f => f.CompletedAtUtc)
            .FirstOrDefault());

    public Task<int> CountAsync(ConsentFormSearch query, CancellationToken cancellationToken) => Task.FromResult(Filter(query).Count());

    public async IAsyncEnumerable<ConsentFormExportRecord> StreamForExportAsync(
        ConsentFormSearch query, bool includeData, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var page = Filter(query).OrderBy(f => f.CreatedAtUtc).ThenBy(f => f.FormNo, StringComparer.Ordinal)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        foreach (var f in page)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            var template = store.ConsentTemplates.Single(t => t.Id == f.TemplateId);
            var patient = store.Patients.Single(p => p.Id == f.PatientId);
            var representative = patient.Representatives.FirstOrDefault(r => r.Id == f.RepresentativeId);
            var hospital = f.Signatures.FirstOrDefault(s => s.Role == ConsentSignerRole.Hospital);
            yield return new ConsentFormExportRecord
            {
                Id = f.Id,
                FormNo = f.FormNo,
                Status = f.Status,
                TemplateCode = template.Code,
                TemplateName = template.Name,
                TemplateVersionId = f.TemplateVersionId,
                TemplateVersionNo = template.Versions.Single(v => v.Id == f.TemplateVersionId).VersionNo,
                DepartmentName = store.Departments.FirstOrDefault(d => d.Id == f.DepartmentId)?.Name ?? string.Empty,
                CreatedByName = store.Users.FirstOrDefault(u => u.Id == f.CreatedByUserId)?.FullName ?? string.Empty,
                CreatedAtUtc = f.CreatedAtUtc,
                SubmittedAtUtc = f.SubmittedAtUtc,
                CompletedAtUtc = f.CompletedAtUtc,
                CancelledAtUtc = f.CancelledAtUtc,
                CancelReason = f.CancelReason,
                RevokedAtUtc = f.RevokedAtUtc,
                RevokeReason = f.RevokeReason,
                Decision = f.Decision,
                SignerKind = f.SignerKind,
                PatientId = patient.Id,
                PatientName = patient.FullName,
                PatientCode = patient.PatientCode,
                PatientDateOfBirth = patient.DateOfBirth,
                PatientGender = patient.Gender,
                PatientCitizenId = patient.CitizenId,
                PatientPhoneNumber = patient.PhoneNumber,
                PatientAddress = patient.CurrentAddress ?? patient.PermanentAddress,
                RepresentativeId = representative?.Id,
                RepresentativeName = representative?.FullName,
                RepresentativeRelationship = representative?.Relationship,
                RepresentativeCitizenId = representative?.CitizenId,
                RepresentativePhoneNumber = representative?.PhoneNumber,
                SnapshotJson = f.SnapshotJson,
                PatientSignedAtUtc = f.Signatures.FirstOrDefault(s => s.Role != ConsentSignerRole.Hospital)?.SignedAtUtc,
                HospitalSignerName = hospital?.SignerName,
                HospitalSignerTitle = hospital?.SignerTitle,
                ReplacesFormNo = store.ConsentForms.FirstOrDefault(o => o.Id == f.ReplacesFormId)?.FormNo,
                SignedPdfSha256 = f.SignedPdfSha256,
                DataJson = includeData ? f.DataJson : null,
            };
        }
    }

    public void Add(ConsentForm form) => store.ConsentForms.Add(form);

    private IEnumerable<ConsentForm> Filter(ConsentFormSearch query) => Filter(store, query);

    internal static IEnumerable<ConsentForm> Filter(InMemoryStore store, ConsentFormSearch query) => store.ConsentForms
        .Where(f => query.ScopeAll || query.ScopeDepartmentIds.Contains(f.DepartmentId) || f.CreatedByUserId == query.ScopeUserId)
        .Where(f => query.Status is null || f.Status == query.Status)
        .Where(f => query.Stage is not { } stage
            || (f.Status == ConsentFormStatus.PendingSignature && (f.PatientSignature is not null) == (stage == ConsentSigningStage.AwaitingHospital)))
        .Where(f => query.PatientId is null || f.PatientId == query.PatientId)
        .Where(f => query.TemplateId is null || f.TemplateId == query.TemplateId)
        .Where(f => query.Inpatient is not { } inpatient
            || store.ConsentTemplates.Any(t => t.Id == f.TemplateId && t.Code == DefaultConsentTemplates.InpatientAdmissionCode) == inpatient)
        .Where(f => query.DepartmentId is null || f.DepartmentId == query.DepartmentId)
        .Where(f => query.FromUtc is null || f.CreatedAtUtc >= query.FromUtc)
        .Where(f => query.ToUtc is null || f.CreatedAtUtc < query.ToUtc)
        .Where(f => query.Keyword is not { } keyword || MatchesKeyword(store, f, keyword));

    /// <summary>
    /// Từ khóa như bản SQL (ConsentFormFilters): một phần số phiếu, đúng mã người bệnh, đúng số CCCD, hoặc mọi chữ của từ khóa có
    /// trong họ tên (không phân biệt hoa thường, dấu).
    /// </summary>
    private static bool MatchesKeyword(InMemoryStore store, ConsentForm form, string keyword)
    {
        var patient = store.Patients.Single(p => p.Id == form.PatientId);
        return form.FormNo.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || patient.PatientCode == keyword
            || patient.CitizenId == keyword
            || keyword.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(word =>
                CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                    patient.FullName, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }
}

/// <summary>
/// Phiếu hoàn tất để xuất PDF (quyết định 113), cùng quy ước với bản SQL: phạm vi như danh sách phiếu, thứ tự hoàn tất; lọc đã xuất
/// ra thư mục hay chưa trước khi giới hạn (quyết định 114).
/// </summary>
internal sealed class InMemoryPdfExportRepository(InMemoryStore store) : IPdfExportRepository
{
    public Task<IReadOnlyList<PdfExportRecord>> ListAsync(PdfExportSearch search, CancellationToken cancellationToken)
    {
        var scope = new ConsentFormSearch(
            ConsentFormStatus.Completed, search.TemplateId, null, search.DepartmentId, null, null, null, 1, 1,
            search.ScopeAll, search.ScopeDepartmentIds, search.ScopeUserId);
        return Task.FromResult<IReadOnlyList<PdfExportRecord>>(
        [
            .. InMemoryConsentFormRepository.Filter(store, scope)
                .Where(f => f.CompletedAtUtc >= search.FromUtc && f.CompletedAtUtc < search.ToUtc)
                .Where(f => search.Exported is not { } exported || store.ConsentFormPdfExports.Any(x => x.FormId == f.Id) == exported)
                .Where(f => search.NotOnHis is not { } target || !store.EmrSubmissions.Exists(s =>
                    s.FormId == f.Id && s.Target == target && s.SignedAtUtc == f.CompletedAtUtc && s.Status == EmrSubmissionStatus.Sent))
                .OrderBy(f => f.CompletedAtUtc)
                .ThenBy(f => f.FormNo, StringComparer.Ordinal)
                .Take(search.Limit)
                .Select(Record),
        ]);
    }

    public Task<PdfExportRecord?> GetAsync(Guid formId, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentForms.Where(f => f.Id == formId && f.CompletedAtUtc is not null).Select(Record).FirstOrDefault());

    public Task<ConsentFormPdfExport?> GetExportAsync(Guid formId, CancellationToken cancellationToken) =>
        Task.FromResult(store.ConsentFormPdfExports.FirstOrDefault(x => x.FormId == formId));

    public void Add(ConsentFormPdfExport export) => store.ConsentFormPdfExports.Add(export);

    public Task<IReadOnlyList<PdfPatientCodeCandidate>> ListPatientCodeCandidatesAsync(
        IReadOnlyCollection<Guid> formIds,
        bool scopeAll,
        IReadOnlyList<Guid> scopeDepartmentIds,
        Guid? scopeUserId,
        CancellationToken cancellationToken)
    {
        var scope = new ConsentFormSearch(
            ConsentFormStatus.Completed, null, null, null, null, null, null, 1, 1, scopeAll, scopeDepartmentIds, scopeUserId);
        return Task.FromResult<IReadOnlyList<PdfPatientCodeCandidate>>(
        [
            .. InMemoryConsentFormRepository.Filter(store, scope)
                .Where(f => formIds.Contains(f.Id) && f.EncounterNo is not null && f.EncounterReceivedAt is not null)
                .Where(f => store.Patients.Single(p => p.Id == f.PatientId).PatientCode is null)
                .OrderBy(f => f.CompletedAtUtc)
                .ThenBy(f => f.FormNo, StringComparer.Ordinal)
                .Select(f => new PdfPatientCodeCandidate(f.Id, f.PatientId)),
        ]);
    }

    private PdfExportRecord Record(ConsentForm form)
    {
        var patient = store.Patients.Single(p => p.Id == form.PatientId);
        var template = store.ConsentTemplates.Single(t => t.Id == form.TemplateId);
        var department = store.Departments.Single(d => d.Id == form.DepartmentId);
        var export = store.ConsentFormPdfExports.FirstOrDefault(x => x.FormId == form.Id);
        return new PdfExportRecord(
            form.Id,
            form.FormNo,
            patient.FullName,
            patient.PatientCode,
            template.Code,
            template.Name,
            department.Code,
            department.Name,
            form.CompletedAtUtc!.Value,
            form.EncounterNo,
            form.SignedPdfKey is null ? null : form.SignedPdfSha256,
            export?.LastExportedAtUtc,
            export?.ExportCount ?? 0,
            export?.LastPath,
            export is null ? null : store.Users.FirstOrDefault(u => u.Id == export.LastExportedByUserId)?.FullName);
    }
}

internal sealed class InMemoryRemoteSigningLinkRepository(InMemoryStore store) : IRemoteSigningLinkRepository
{
    public Task<RemoteSigningLink?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.RemoteSigningLinks.FirstOrDefault(l => l.Id == id));

    public Task<RemoteSigningLink?> FindByCodeHashAsync(string codeHash, CancellationToken cancellationToken) =>
        Task.FromResult(store.RemoteSigningLinks.FirstOrDefault(l => l.CodeHash == codeHash));

    public void Add(RemoteSigningLink link) => store.RemoteSigningLinks.Add(link);
}

/// <summary>Thống kê tính trên dữ liệu trong bộ nhớ, cùng quy ước với bản SQL (chỉ số ngày = số giờ kể từ mốc / 24).</summary>
internal sealed class InMemoryConsentStatisticsRepository(InMemoryStore store) : IConsentStatisticsRepository
{
    public Task<IReadOnlyList<ConsentFormGroupCount>> CountByGroupAsync(ConsentFormSearch query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConsentFormGroupCount>>([.. InMemoryConsentFormRepository.Filter(store, query)
            .GroupBy(f => (f.DepartmentId, f.TemplateId, f.Status, f.Decision, f.SignerKind))
            .Select(g => new ConsentFormGroupCount(g.Key.DepartmentId, g.Key.TemplateId, g.Key.Status, g.Key.Decision, g.Key.SignerKind, g.Count()))]);

    public Task<IReadOnlyList<Consent.Application.Reports.OutpatientTimelineRecord>> ListTimelineAsync(
        ConsentFormSearch query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Consent.Application.Reports.OutpatientTimelineRecord>>([.. InMemoryConsentFormRepository.Filter(store, query)
            .Where(f => f.Status is not (ConsentFormStatus.Cancelled or ConsentFormStatus.Revoked))
            .Select(f => new Consent.Application.Reports.OutpatientTimelineRecord(
                f.Id, f.FormNo, f.EncounterReceivedAt, f.CreatedAtUtc, f.PatientSignature?.SignedAtUtc, f.CompletedAtUtc))]);

    public Task<IReadOnlyList<DailyStatusCount>> CountByCreatedDayAsync(
        ConsentFormSearch query, DateTimeOffset originUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DailyStatusCount>>([.. InMemoryConsentFormRepository.Filter(store, query)
            .Where(f => f.CreatedAtUtc >= originUtc)
            .GroupBy(f => (Day: Day(originUtc, f.CreatedAtUtc), f.Status))
            .Select(g => new DailyStatusCount(g.Key.Day, g.Key.Status, g.Count()))]);

    public Task<IReadOnlyList<DailyCount>> CountCompletedByDayAsync(
        ConsentFormSearch scope, DateTimeOffset originUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DailyCount>>([.. InMemoryConsentFormRepository.Filter(store, scope)
            .Where(f => f.CompletedAtUtc >= originUtc && f.CompletedAtUtc < toUtc)
            .GroupBy(f => Day(originUtc, f.CompletedAtUtc!.Value))
            .Select(g => new DailyCount(g.Key, g.Count()))]);

    public Task<IReadOnlyList<int>> CompletionSecondsAsync(ConsentFormSearch query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<int>>([.. InMemoryConsentFormRepository.Filter(store, query)
            .Where(f => f.Status == ConsentFormStatus.Completed && f.CompletedAtUtc is not null)
            .Select(f => (int)(f.CompletedAtUtc!.Value - f.CreatedAtUtc).TotalSeconds)]);

    public Task<int> CountClosedAsync(
        ConsentFormSearch scope, bool revoked, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        Task.FromResult(InMemoryConsentFormRepository.Filter(store, scope)
            .Count(f => revoked ? f.RevokedAtUtc >= fromUtc && f.RevokedAtUtc < toUtc : f.CompletedAtUtc >= fromUtc && f.CompletedAtUtc < toUtc));

    public Task<IReadOnlyList<AwaitingConfirmationCandidate>> ListAwaitingConfirmationAsync(
        ConsentFormSearch scope, IReadOnlyCollection<Guid> templateVersionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AwaitingConfirmationCandidate>>([.. InMemoryConsentFormRepository.Filter(store, scope)
            .Where(f => f.Status == ConsentFormStatus.PendingSignature
                        && templateVersionIds.Contains(f.TemplateVersionId)
                        && f.PatientSignature is not null)
            .Select(f => new AwaitingConfirmationCandidate(
                f.Id,
                f.TemplateVersionId,
                f.PatientSignature!.SignedAtUtc,
                [.. f.StepSignatures.Select(s => new ConfirmedStep(s.StepKey, s.UserId))]))]);

    public Task<IReadOnlyList<DashboardFormItem>> GetSignedFormItemsAsync(
        IReadOnlyCollection<Guid> formIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DashboardFormItem>>([.. store.ConsentForms
            .Where(f => formIds.Contains(f.Id))
            .Select(f => Item(f, f.PatientSignature?.SignedAtUtc ?? f.UpdatedAtUtc))]);

    public Task<DashboardFormList> OpenFormsCreatedByAsync(Guid userId, int take, CancellationToken cancellationToken)
    {
        var forms = store.ConsentForms
            .Where(f => f.CreatedByUserId == userId && f.Status is ConsentFormStatus.Draft or ConsentFormStatus.PendingSignature)
            .OrderByDescending(f => f.UpdatedAtUtc)
            .ToList();
        return Task.FromResult(new DashboardFormList(forms.Count, [.. forms.Take(take).Select(f => Item(f, f.UpdatedAtUtc))]));
    }

    private static int Day(DateTimeOffset origin, DateTimeOffset at) => (int)Math.Floor((at - origin).TotalHours) / 24;

    private DashboardFormItem Item(ConsentForm f, DateTimeOffset at)
    {
        var template = store.ConsentTemplates.Single(t => t.Id == f.TemplateId);
        return new DashboardFormItem(
            f.Id, f.FormNo, f.Status, store.Patients.Single(p => p.Id == f.PatientId).FullName, template.Code, template.Name,
            store.Departments.FirstOrDefault(d => d.Id == f.DepartmentId)?.Name ?? string.Empty, at);
    }
}

internal sealed class InMemoryRemoteAccessRequestRepository(InMemoryStore store) : IRemoteAccessRequestRepository
{
    public Task<RemoteAccessRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.RemoteAccessRequests.Find(r => r.Id == id));

    public Task<RemoteAccessRequest?> GetPendingByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(store.RemoteAccessRequests.Find(r => r.UserId == userId && r.Status == RemoteAccessRequestStatus.Pending));

    public Task<int> CountPendingAsync(CancellationToken cancellationToken) =>
        Task.FromResult(store.RemoteAccessRequests.Count(r => r.Status == RemoteAccessRequestStatus.Pending));

    public Task<IReadOnlyList<RemoteAccessRequest>> ListPendingAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RemoteAccessRequest>>(
            [.. store.RemoteAccessRequests.Where(r => r.Status == RemoteAccessRequestStatus.Pending).OrderBy(r => r.RequestedAtUtc)]);

    public Task<IReadOnlyList<RemoteAccessRequest>> ListActiveAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RemoteAccessRequest>>(
            [.. store.RemoteAccessRequests.Where(r => r.IsActive(nowUtc)).OrderBy(r => r.ValidUntilUtc)]);

    public Task<IReadOnlyList<RemoteAccessRequest>> ListDecidedAsync(int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RemoteAccessRequest>>(
            [.. store.RemoteAccessRequests.Where(r => r.Status != RemoteAccessRequestStatus.Pending).OrderByDescending(r => r.DecidedAtUtc).Take(take)]);

    public void Add(RemoteAccessRequest request) => store.RemoteAccessRequests.Add(request);
}

internal sealed class InMemorySystemSettingRepository(InMemoryStore store) : ISystemSettingRepository
{
    public Task<IReadOnlyList<SystemSetting>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SystemSetting>>([.. store.SystemSettings]);

    public void Add(SystemSetting setting) => store.SystemSettings.Add(setting);

    public void Remove(SystemSetting setting) => store.SystemSettings.Remove(setting);
}

internal sealed class InMemoryExportJobRepository(InMemoryStore store) : IExportJobRepository
{
    public void Add(ExportJob job) => store.ExportJobs.Add(job);

    public Task<PagedResult<ExportJobRecord>> SearchAsync(ExportJobSearch query, CancellationToken cancellationToken)
    {
        var jobs = store.ExportJobs
            .Where(j => query.RequestedByUserId is null || j.RequestedByUserId == query.RequestedByUserId)
            .OrderByDescending(j => j.RequestedAtUtc)
            .ToList();
        var items = jobs.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(j => new ExportJobRecord(
                j.Id, j.RequestedAtUtc, j.RequestedByUserId, store.Users.FirstOrDefault(u => u.Id == j.RequestedByUserId)?.FullName ?? string.Empty,
                j.Format, j.FiltersJson, j.Columns, j.IncludesContent, j.IncludesSensitiveData, j.RowCount, j.FileName, j.FileSizeBytes,
                j.FileSha256, j.DurationMs))
            .ToList();
        return Task.FromResult(new PagedResult<ExportJobRecord>(items, query.Page, query.PageSize, jobs.Count));
    }
}

/// <summary>Bộ ghi bảng giả: giữ lại tiêu đề và giá trị từng ô để kiểm tra; ghi một ít byte để có mã băm.</summary>
internal sealed class RecordingTabularWriter(ExportFormat format) : ITabularFileWriter
{
    public ExportFormat Format => format;

    public string ContentType => "application/x-test";

    public string FileExtension => format == ExportFormat.Xlsx ? "xlsx" : "csv";

    public IReadOnlyList<TabularColumn> Columns { get; private set; } = [];

    public List<IReadOnlyList<object?>> Rows { get; } = [];

    public IReadOnlyList<KeyValuePair<string, string>> Properties { get; private set; } = [];

    public string? SheetName { get; private set; }

    public string? InfoSheetName { get; private set; }

    public IReadOnlyList<string> Headers => [.. Columns.Select(c => c.Header)];

    public object? Cell(int row, string header) => Rows[row][Headers.ToList().IndexOf(header)];

    public async Task<int> WriteAsync(TabularData data, Stream output, CancellationToken cancellationToken)
    {
        Columns = data.Columns;
        Properties = data.Properties;
        SheetName = data.SheetName;
        InfoSheetName = data.InfoSheetName;
        Rows.Clear();
        await foreach (var row in data.Rows.WithCancellation(cancellationToken))
        {
            Rows.Add(row);
        }

        await output.WriteAsync(Encoding.UTF8.GetBytes($"{format}:{Rows.Count}"), cancellationToken);
        return Rows.Count;
    }
}

internal sealed class SequentialFormNumbers : IConsentFormNumberGenerator
{
    private long _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult($"PDT-{nowUtc.Year}-{Interlocked.Increment(ref _next):000000}");
}

/// <summary>Kho tài liệu trong bộ nhớ; <see cref="Tamper"/> giả lập file bị sửa sau khi lưu.</summary>
internal sealed class InMemoryDocumentStore : IDocumentStore
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public Task<string> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var key = $"2026/11/{Path.GetFileNameWithoutExtension(fileName)}-{Files.Count + 1}.pdf.enc";
        Files[key] = [.. content];
        return Task.FromResult(key);
    }

    public Task<byte[]> ReadAsync(string key, CancellationToken cancellationToken) =>
        Files.TryGetValue(key, out var content)
            ? Task.FromResult<byte[]>([.. content])
            : throw new DocumentUnavailableException("Không tìm thấy file đã lưu.");

    public void Tamper(string key) => Files[key] = [.. Files[key], 0x20];
}

/// <summary>
/// Watermark giả (quyết định 115): ghi lại watermark được yêu cầu, trả PDF gốc nối thêm một dòng ghi các dòng chữ và mã băm gốc;
/// <see cref="Fail"/> giả lập PDF không đọc được.
/// </summary>
internal sealed class RecordingPdfWatermarker : IPdfWatermarker
{
    public List<PdfWatermark> Applied { get; } = [];

    public bool Fail { get; set; }

    public byte[] Apply(byte[] pdf, PdfWatermark watermark)
    {
        if (Fail)
        {
            throw new PdfWatermarkException("PDF hỏng (giả lập).");
        }

        Applied.Add(watermark);
        return [.. pdf, .. Encoding.UTF8.GetBytes($"\n% {string.Join(" | ", watermark.Lines)} /ConsentSignedPdfSha256 ({watermark.SourceSha256})")];
    }
}

/// <summary>Ghi lại nội dung được yêu cầu in, trả về PDF giả.</summary>
internal sealed class RecordingPdfRenderer : IConsentPdfRenderer
{
    public ConsentPdfDocument? Last { get; private set; }

    public byte[] Render(ConsentPdfDocument document)
    {
        Last = document;
        return "%PDF-giả"u8.ToArray();
    }
}

internal sealed class InMemoryTestAssignmentRepository(InMemoryStore store) : ITestAssignmentRepository
{
    public void Add(TestAssignment assignment) => store.TestAssignments.Add(assignment);

    public Task<TestAssignment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.TestAssignments.Find(a => a.Id == id));

    public Task<IReadOnlyList<TestAssignment>> ListAsync(string? version, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TestAssignment>>([.. store.TestAssignments
            .Where(a => version is null || a.Version == version)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenBy(a => a.Feature, StringComparer.Ordinal)]);

    public Task<IReadOnlyList<TestAssignment>> ListForAssigneeAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TestAssignment>>([.. store.TestAssignments.Where(a => a.AssigneeUserId == userId)]);

    public Task<IReadOnlyList<string>> ListVersionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. store.TestAssignments
            .GroupBy(a => a.Version)
            .OrderByDescending(g => g.Max(a => a.CreatedAtUtc))
            .Select(g => g.Key)]);
}

internal sealed class InMemoryAnnouncementRepository(InMemoryStore store) : IAnnouncementRepository
{
    public void Add(Announcement announcement) => store.Announcements.Add(announcement);

    public void Add(AnnouncementImage image) => store.AnnouncementImages.Add(image);

    public void Remove(Announcement announcement) => store.Announcements.Remove(announcement);

    public Task<Announcement?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(store.Announcements.Find(a => a.Id == id));

    public Task<IReadOnlyList<Announcement>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Announcement>>([.. store.Announcements.OrderByDescending(a => a.CreatedAtUtc)]);

    public Task<IReadOnlyList<Announcement>> ListUnreadAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Announcement>>([.. store.Announcements
            .Where(a => a.StatusAt(nowUtc) == AnnouncementStatus.Showing && !store.AnnouncementReads.Contains((a.Id, userId)))
            .OrderByDescending(a => a.PublishedAtUtc)]);

    public Task MarkReadAsync(Guid id, Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        store.AnnouncementReads.Add((id, userId));
        return Task.CompletedTask;
    }

    public Task ClearReadsAsync(Guid id, CancellationToken cancellationToken)
    {
        store.AnnouncementReads.RemoveWhere(r => r.AnnouncementId == id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<Guid, int>> CountReadsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(ids.ToDictionary(id => id, id => store.AnnouncementReads.Count(r => r.AnnouncementId == id)));

    public Task<AnnouncementImage?> GetImageAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.AnnouncementImages.Find(i => i.Id == id));

    public Task<IReadOnlyList<AnnouncementImage>> ListImagesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AnnouncementImage>>([.. store.AnnouncementImages.Where(i => ids.Contains(i.Id))]);

    public Task RemoveUnusedImagesAsync(
        Guid announcementId, IReadOnlyCollection<Guid> used, DateTimeOffset unusedBeforeUtc, CancellationToken cancellationToken)
    {
        store.AnnouncementImages.RemoveAll(i =>
            (i.AnnouncementId == announcementId && !used.Contains(i.Id)) || (i.AnnouncementId is null && i.CreatedAtUtc < unusedBeforeUtc));
        return Task.CompletedTask;
    }
}
