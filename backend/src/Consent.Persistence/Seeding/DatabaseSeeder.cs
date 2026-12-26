using Consent.Application.Abstractions;
using Consent.Application.ConsentTemplates;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.CriticalResults;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Domain.QualityControl;
using Consent.Domain.SampleRegistrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Consent.Persistence.Seeding;

/// <summary>
/// Khởi tạo dữ liệu bắt buộc (vai trò hệ thống, tài khoản quản trị đầu tiên) và dữ liệu minh họa (tùy chọn).
/// Chạy lại nhiều lần không tạo bản trùng.
/// </summary>
internal sealed partial class DatabaseSeeder(
    ConsentDbContext db,
    IPasswordHasher passwordHasher,
    IClock clock,
    IOptions<SeedOptions> options,
    ILogger<DatabaseSeeder> logger)
{
    private static readonly (string Code, string Name)[] DemoDepartments =
    [
        ("KKB", "Khoa Khám bệnh"),
        ("NOI", "Khoa Nội tổng hợp"),
        ("KHTH", "Phòng Kế hoạch tổng hợp"),
        ("PDD", "Phòng Điều dưỡng"),
        ("HSH", "Khoa Huyết học – Sinh hóa"),
        ("CNTT", "Phòng Công nghệ thông tin"),
    ];

    /// <summary>Tài khoản demo: tên giả lập, không phải người thật.</summary>
    private static readonly (string UserName, string FullName, string Title, string Role, string DepartmentCode)[] DemoUsers =
    [
        ("bacsi.demo", "Bác sĩ Demo", "Bác sĩ", SystemRoles.Doctor, "NOI"),
        ("dieuduong.demo", "Điều dưỡng Demo", "Điều dưỡng", SystemRoles.Nurse, "NOI"),
        ("tiepdon.demo", "Tiếp đón Demo", "Nhân viên tiếp đón", SystemRoles.Receptionist, "KKB"),
        ("truongkhoa.demo", "Trưởng khoa Demo", "Trưởng khoa", SystemRoles.DepartmentHead, "NOI"),
        ("mauphieu.demo", "Quản lý mẫu phiếu Demo", "Chuyên viên", SystemRoles.TemplateManager, "KHTH"),
        ("baocao.demo", "Báo cáo Demo", "Chuyên viên", SystemRoles.Reporter, "KHTH"),
        ("kiemtra.demo", "Kiểm tra Demo", "Chuyên viên", SystemRoles.Auditor, "KHTH"),
        ("phongdieuduong.demo", "Phòng Điều dưỡng Demo", "Điều dưỡng trưởng", SystemRoles.NursingOffice, "PDD"),
        ("hsh.demo", "Khoa HSH Demo", "Kỹ thuật viên", SystemRoles.LabQualityControl, "HSH"),
        ("ktv.demo", "Kỹ thuật viên Demo", "Kỹ thuật viên", SystemRoles.CriticalLab, "HSH"),
        ("qlcl.demo", "QLCL Demo", "Chuyên viên", SystemRoles.CriticalQuality, "KHTH"),
        ("manhinh.demo", "Màn hình Khoa Nội Demo", "Màn hình theo dõi", SystemRoles.CriticalDisplay, "NOI"),
        ("cntt.demo", "Phòng CNTT Demo", "Chuyên viên CNTT", SystemRoles.ItEquipment, "CNTT"),
        ("kythuat.demo", "Kỹ thuật viên CNTT Demo", "Kỹ thuật viên", SystemRoles.ItTechnician, "CNTT"),
        ("lanhdao.demo", "Lãnh đạo Demo", "Phó Giám đốc", SystemRoles.EquipmentDirector, "KHTH"),
        ("tckt.demo", "Phòng TCKT Demo", "Kế toán viên", SystemRoles.FinanceAssets, "KHTH"),
        ("nhanmau.demo", "Nhận mẫu CLS Demo", "Kỹ thuật viên", SystemRoles.SampleReceiver, "HSH"),
    ];

    /// <summary>Đơn vị gửi mẫu demo (quyết định 118) và tài khoản của đơn vị: tên giả lập, không phải đơn vị thật.</summary>
    private const string DemoSampleUnitCode = "DV01";

    private const string DemoSampleUnitUserName = "donvi.demo";

    /// <summary>Người bệnh demo: họ tên có "(giả lập)", số giấy tờ là số thử nghiệm, không phải người thật.</summary>
    private static readonly PatientDetails[] DemoPatients =
    [
        new("Nguyễn Văn An (giả lập)", new DateOnly(1985, 3, 12), Gender.Male, "001085000001", null, new DateOnly(2021, 8, 15),
            "Số 1 Đường Thử Nghiệm, Phường Mẫu, Hà Nội", null, "0900000001", "Kinh", "Kỹ sư", "Việt Nam", null, null),
        new("Trần Thị Bình (giả lập)", new DateOnly(1992, 7, 25), Gender.Female, "079192000002", null, new DateOnly(2022, 1, 10),
            "Số 2 Đường Thử Nghiệm, Phường Mẫu, TP. Hồ Chí Minh", null, "0900000002", "Kinh", "Giáo viên", "Việt Nam", "DN4790000000002", null),
        new("Lê Minh Cường (giả lập)", new DateOnly(2010, 11, 2), Gender.Male, "048210000010", null, null,
            "Số 3 Đường Thử Nghiệm, Phường Mẫu, Đà Nẵng", null, null, "Kinh", "Học sinh", "Việt Nam", null, null),
    ];

    private readonly SeedOptions _options = options.Value;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var roles = await SeedRolesAsync(cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await SeedAdministratorAsync(roles, cancellationToken).ConfigureAwait(false);
        await SeedConsentTemplatesAsync(cancellationToken).ConfigureAwait(false);
        if (_options.DemoData)
        {
            await SeedDemoDataAsync(roles, cancellationToken).ConfigureAwait(false);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await SeedDepreciationRegulationAsync(cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tạo vai trò hệ thống còn thiếu với quyền mặc định. Không ghi đè quyền của vai trò đã có (quản trị viên có thể đã sửa),
    /// riêng vai trò Quản trị hệ thống luôn được bổ sung đủ mọi quyền.
    /// </summary>
    private async Task<Dictionary<string, Role>> SeedRolesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Roles.Include(r => r.Permissions).ToDictionaryAsync(r => r.Code, cancellationToken)
            .ConfigureAwait(false);

        foreach (var definition in SystemRoles.Defaults)
        {
            if (!existing.TryGetValue(definition.Code, out var role))
            {
                role = Role.Create(definition.Code, definition.Name, definition.Description, isSystem: true);
                if (role.IsAdministrator)
                {
                    role.GrantAllPermissions();
                }
                else
                {
                    role.SetPermissions(definition.Permissions);
                }

                db.Roles.Add(role);
                existing[role.Code] = role;
            }
            else if (role.IsAdministrator)
            {
                role.GrantAllPermissions();
            }
        }

        return existing;
    }

    /// <summary>
    /// Bộ quy định hao mòn mặc định (quyết định 91) khi chưa có bộ nào: Thông tư 141/2025/TT-BTC với danh mục Phụ lục I. Dữ liệu demo
    /// thì gắn sẵn các loại thiết bị demo vào loại tài sản; máy thật do Phòng TCKT gắn.
    /// </summary>
    private async Task SeedDepreciationRegulationAsync(CancellationToken cancellationToken)
    {
        if (await db.EquipmentDepreciationRegulations.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var regulation = DepreciationRegulation.Create(DepreciationDefaults.Regulation, clock.UtcNow);
        db.EquipmentDepreciationRegulations.Add(regulation);
        var categories = DepreciationDefaults.Categories.Select(c => DepreciationCategory.Create(regulation.Id, c)).ToDictionary(c => c.Code);
        db.EquipmentDepreciationCategories.AddRange(categories.Values);
        if (_options.DemoData)
        {
            var demo = new Dictionary<string, string>
            {
                ["PC"] = DepreciationDefaults.OfficeIt,
                ["LAP"] = DepreciationDefaults.OfficeIt,
                ["MIN"] = DepreciationDefaults.OfficeIt,
                ["SW"] = DepreciationDefaults.OtherMachinery,
                ["UPS"] = DepreciationDefaults.OtherMachinery,
            };
            foreach (var type in await db.EquipmentTypes.ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                if (demo.TryGetValue(type.Code, out var code))
                {
                    db.EquipmentDepreciationTypeMappings.Add(DepreciationTypeMapping.Create(regulation.Id, type.Id, categories[code].Id));
                }
            }
        }
    }

    private async Task SeedAdministratorAsync(Dictionary<string, Role> roles, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_options.AdminPassword))
        {
            LogNoAdministratorPassword(logger);
            return;
        }

        var errors = PasswordPolicy.Validate(_options.AdminPassword, _options.AdminUserName);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Mật khẩu quản trị khởi tạo (Seed:AdminPassword) chưa đủ mạnh: " + string.Join(" ", errors));
        }

        var admin = User.Create(_options.AdminUserName, _options.AdminFullName, clock.UtcNow);
        admin.SetRoles([roles[SystemRoles.Administrator].Id]);
        admin.SetPassword(passwordHasher.Hash(_options.AdminPassword), mustChangePassword: true);
        db.Users.Add(admin);
        LogAdministratorCreated(logger, admin.UserName);
    }

    /// <summary>
    /// Ba mẫu phiếu đề xuất (chờ bệnh viện duyệt). Môi trường thật: tạo ở dạng nháp để Phòng KHTH duyệt rồi mới phát hành;
    /// môi trường demo: phát hành luôn để thử lập phiếu.
    /// </summary>
    private async Task SeedConsentTemplatesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.ConsentTemplates.Select(t => t.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var definition in DefaultConsentTemplates.All.Where(t => !existing.Contains(t.Code)))
        {
            var template = ConsentTemplate.Create(
                definition.Code, definition.Name, definition.HospitalSignerRoleCode, null, definition.ContentJson, clock.UtcNow);
            if (_options.DemoData)
            {
                template.Publish(1, clock.UtcNow);
            }

            db.ConsentTemplates.Add(template);
            LogConsentTemplateCreated(logger, definition.Code, _options.DemoData);
        }
    }

    private async Task SeedDemoDataAsync(Dictionary<string, Role> roles, CancellationToken cancellationToken)
    {
        var departments = await db.Departments.ToDictionaryAsync(d => d.Code, cancellationToken).ConfigureAwait(false);
        foreach (var (code, name) in DemoDepartments.Where(d => !departments.ContainsKey(d.Code)))
        {
            var department = Department.Create(code, name);
            db.Departments.Add(department);
            departments[code] = department;
        }

        if (string.IsNullOrWhiteSpace(_options.DemoPassword))
        {
            LogNoDemoPassword(logger);
            return;
        }

        var errors = PasswordPolicy.Validate(_options.DemoPassword);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Mật khẩu tài khoản demo (Seed:DemoPassword) chưa đủ mạnh: " + string.Join(" ", errors));
        }

        if (!await db.Patients.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (var details in DemoPatients)
            {
                db.Patients.Add(Patient.Create(details, clock.UtcNow));
            }
        }

        var existingUserNames = await db.Users.Select(u => u.UserName).ToListAsync(cancellationToken).ConfigureAwait(false);
        var passwordHash = passwordHasher.Hash(_options.DemoPassword);
        foreach (var demo in DemoUsers.Where(u => !existingUserNames.Contains(u.UserName)))
        {
            var user = User.Create(demo.UserName, demo.FullName, clock.UtcNow);
            user.UpdateProfile(demo.FullName, null, null, demo.Title, null);
            user.SetDepartments(departments[demo.DepartmentCode].Id, []);
            user.SetRoles([roles[demo.Role].Id]);
            user.SetPassword(passwordHash, mustChangePassword: false);
            db.Users.Add(user);
        }

        await SeedDemoSampleUnitAsync(roles, passwordHash, existingUserNames, cancellationToken).ConfigureAwait(false);
        await SeedDemoQualityControlAsync(departments["NOI"].Id, cancellationToken).ConfigureAwait(false);
        await SeedDemoCriticalTestsAsync(cancellationToken).ConfigureAwait(false);
        await SeedDemoEquipmentAsync(departments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Đơn vị gửi mẫu demo (quyết định 118) và tài khoản của đơn vị (vai trò Đơn vị gửi mẫu CLS, không thuộc khoa/phòng nào). Đơn vị
    /// chỉ tạo khi chưa có mã <see cref="DemoSampleUnitCode"/>, tài khoản chỉ tạo khi chưa có tên đăng nhập.
    /// </summary>
    private async Task SeedDemoSampleUnitAsync(
        Dictionary<string, Role> roles, string passwordHash, List<string> existingUserNames, CancellationToken cancellationToken)
    {
        var unit = await db.SampleUnits.FirstOrDefaultAsync(u => u.Code == DemoSampleUnitCode, cancellationToken).ConfigureAwait(false);
        if (unit is null)
        {
            unit = SampleUnit.Create(DemoSampleUnitCode, "Phòng khám Đa khoa Demo (giả lập)", "Đơn vị demo để thử phân hệ gửi mẫu.", clock.UtcNow);
            db.SampleUnits.Add(unit);
        }

        if (existingUserNames.Contains(DemoSampleUnitUserName))
        {
            return;
        }

        var user = User.Create(DemoSampleUnitUserName, "Đơn vị gửi mẫu Demo", clock.UtcNow);
        user.UpdateProfile("Đơn vị gửi mẫu Demo", null, null, "Nhân viên đơn vị gửi mẫu", null);
        user.SetSampleUnit(unit.Id);
        user.SetRoles([roles[SystemRoles.SampleUnit].Id]);
        user.SetPassword(passwordHash, mustChangePassword: false);
        db.Users.Add(user);
    }

    /// <summary>
    /// Thiết bị CNTT demo (quyết định 70): năm loại thiết bị và vài tài sản ở khoa Khám bệnh, khoa Nội, kho thiết bị. Tên có
    /// "(giả lập)", mã có "DEMO", địa chỉ mạng là địa chỉ nội bộ ví dụ. Chỉ tạo khi chưa có loại thiết bị nào.
    /// </summary>
    private async Task SeedDemoEquipmentAsync(Dictionary<string, Department> departments, CancellationToken cancellationToken)
    {
        if (await db.EquipmentTypes.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var now = clock.UtcNow;
        var pc = EquipmentType.Create("PC", "Máy tính để bàn", hasStorage: true, 5, now);
        var laptop = EquipmentType.Create("LAP", "Máy tính xách tay", hasStorage: true, 5, now);
        var printer = EquipmentType.Create("MIN", "Máy in", hasStorage: false, 6, now);
        var network = EquipmentType.Create("SW", "Thiết bị mạng", hasStorage: false, 7, now);
        var ups = EquipmentType.Create("UPS", "Bộ lưu điện", hasStorage: false, 4, now);
        db.EquipmentTypes.AddRange(pc, laptop, printer, network, ups);

        var bought = DateOnly.FromDateTime(now.UtcDateTime).AddYears(-2);
        Asset Demo(string code, string name, EquipmentType type, string? departmentCode, AssetStatus status, decimal cost, AssetConfiguration configuration) =>
            Asset.Create(
                code,
                new AssetDetails(name, type.Id, "Hãng Demo (giả lập)", "Model Demo", $"SN-{code}", departmentCode is null ? null : departments[departmentCode].Id,
                    departmentCode is null ? EquipmentText.Warehouse : "Phòng làm việc", null, bought, bought.AddDays(3), cost, "Nhà cung cấp Demo (giả lập)",
                    bought.AddYears(3), "HD-DEMO-01", null),
                status,
                configuration,
                now);
        var assets = new[]
        {
            Demo("DEMO-PC-01", "Máy tính quầy tiếp đón 01 (giả lập)", pc, "KKB", AssetStatus.InUse, 14_500_000,
                AssetConfiguration.Create("KKB-TD-01", "10.20.1.11", "00-11-22-33-44-01", "Core i5", "8 GB", "SSD 256 GB", "Windows 11 Pro", "Có bản quyền", "HIS, Office")),
            Demo("DEMO-PC-02", "Máy tính trạm điều dưỡng khoa Nội (giả lập)", pc, "NOI", AssetStatus.InUse, 15_200_000,
                AssetConfiguration.Create("NOI-DD-01", "10.20.2.21", "00-11-22-33-44-02", "Core i5", "16 GB", "SSD 512 GB", "Windows 11 Pro", "Có bản quyền", "HIS, Office")),
            Demo("DEMO-MIN-01", "Máy in phòng hành chính khoa Nội (giả lập)", printer, "NOI", AssetStatus.InUse, 6_800_000,
                AssetConfiguration.Create(null, "10.20.2.50", null, null, null, null, null, null, null)),
            Demo("DEMO-SW-01", "Switch tầng 2 nhà A (giả lập)", network, "NOI", AssetStatus.InUse, 9_900_000,
                AssetConfiguration.Create(null, "10.20.2.1", null, null, null, null, null, null, null)),
            Demo("DEMO-LAP-01", "Máy tính xách tay dự phòng (giả lập)", laptop, null, AssetStatus.InStock, 18_000_000,
                AssetConfiguration.Create("DP-LAP-01", null, null, "Core i5", "16 GB", "SSD 512 GB", "Windows 11 Pro", "Có bản quyền", null)),
            Demo("DEMO-UPS-01", "Bộ lưu điện quầy tiếp đón (giả lập)", ups, "KKB", AssetStatus.InUse, 3_200_000, AssetConfiguration.Empty),
        };
        foreach (var asset in assets)
        {
            db.EquipmentAssets.Add(asset);
            db.EquipmentAssetEvents.Add(AssetEvent.Create(asset.Id, AssetEventKind.Created, "Lập hồ sơ tài sản (dữ liệu demo).", null, "Hệ thống", now));
        }
    }

    /// <summary>
    /// Danh mục kết quả nguy cấp demo (quyết định 60): vài mục ví dụ, tên có "(giả lập)", khoảng nguy cấp ghi "ví dụ". Khi dùng
    /// thật, QLCL nhập danh mục theo Phụ lục 01 QT-KQNC đang hiệu lực. Chỉ tạo khi danh mục còn trống.
    /// </summary>
    private async Task SeedDemoCriticalTestsAsync(CancellationToken cancellationToken)
    {
        if (await db.CriticalTests.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var now = clock.UtcNow;
        db.CriticalTests.Add(CriticalTest.Create(
            new("Kali (K+) (giả lập)", "Ví dụ: ≤ 2,5 hoặc ≥ 6,0 mmol/L", null, "mmol/L", "Huyết học – Sinh hóa", CriticalLogbook.Laboratory, false, 1), now));
        db.CriticalTests.Add(CriticalTest.Create(
            new("Tiểu cầu (PLT) (giả lập)", "Ví dụ: < 10 K/µL", null, "K/µL", "Huyết học – Sinh hóa", CriticalLogbook.Laboratory, false, 2), now));
        db.CriticalTests.Add(CriticalTest.Create(
            new("Cấy máu (giả lập)", "Ví dụ: dương tính", null, null, "Vi sinh", CriticalLogbook.Microbiology, true, 3), now));
        db.CriticalTests.Add(CriticalTest.Create(
            new("Siêu âm tim (giả lập)", "Ví dụ: suy tim cấp, nghi nhồi máu cơ tim", null, null, "Chẩn đoán hình ảnh", CriticalLogbook.Laboratory, true, 4), now));
    }

    /// <summary>
    /// Danh mục nội kiểm demo (quyết định 57): một máy đo của khoa Nội tổng hợp, một lô que thử, hai lô dung dịch chứng. Tên, số
    /// seri, số lô, ngưỡng đều giả lập. Chỉ tạo khi chưa có máy đo nào.
    /// </summary>
    private async Task SeedDemoQualityControlAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (await db.QcMeters.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var now = clock.UtcNow;
        var expiry = DateOnly.FromDateTime(now.UtcDateTime).AddYears(1);
        db.QcMeters.Add(QcMeter.Create(departmentId, "Máy đo đường huyết Demo (giả lập)", "DEMO-0001", now));
        db.QcLots.Add(QcLot.CreateTestStrip(departmentId, "Que thử Demo (giả lập)", "QT-DEMO-01", expiry, now));
        db.QcLots.Add(QcLot.CreateControl(departmentId, "Dung dịch chứng Demo mức 1 (giả lập)", "DC1-DEMO-01", expiry, 1, 40, 70, QcUnit.MgPerDl, now));
        db.QcLots.Add(QcLot.CreateControl(departmentId, "Dung dịch chứng Demo mức 2 (giả lập)", "DC2-DEMO-01", expiry, 2, 100, 140, QcUnit.MgPerDl, now));
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Chưa có tài khoản nào và chưa cấu hình Seed:AdminPassword: bỏ qua tạo tài khoản quản trị đầu tiên.")]
    private static partial void LogNoAdministratorPassword(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Đã tạo tài khoản quản trị đầu tiên '{UserName}' (phải đổi mật khẩu ở lần đăng nhập đầu).")]
    private static partial void LogAdministratorCreated(ILogger logger, string userName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Chưa cấu hình Seed:DemoPassword: bỏ qua tạo tài khoản demo.")]
    private static partial void LogNoDemoPassword(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Đã tạo mẫu phiếu đề xuất {Code} (phát hành ngay: {Published}).")]
    private static partial void LogConsentTemplateCreated(ILogger logger, string code, bool published);
}
