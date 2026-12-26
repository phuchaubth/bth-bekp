using Consent.Application.SampleRegistrations;
using Consent.Application.Tests.Fakes;
using Consent.Application.Users;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Domain.SampleRegistrations;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118): tài khoản đơn vị chỉ thấy, sửa phiếu của đơn
/// vị mình; bệnh viện xem mọi đơn vị, lọc theo đơn vị, xuất Excel, in PDF; người quản lý thu hồi được phiếu lập nhầm. Phần nhận mẫu,
/// hạn nhận mẫu, danh sách PDF (quyết định 119) ở file <c>SampleRegistrationServiceTests.Receipts.cs</c>. Dữ liệu giả lập.
/// </summary>
public sealed partial class SampleRegistrationServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly SampleUnit _unit;
    private readonly SampleUnit _otherUnit;
    private readonly User _unitUser;
    private readonly User _otherUnitUser;
    private readonly User _receiver;

    public SampleRegistrationServiceTests()
    {
        _unit = AddUnit("DV01", "Phòng khám Demo (giả lập)");
        _otherUnit = AddUnit("DV02", "Trung tâm Demo (giả lập)");
        _unitUser = AddUnitUser("donvi.demo", _unit);
        _otherUnitUser = AddUnitUser("donvi2.demo", _otherUnit);
        _receiver = _ctx.AddUser("nhanmau.demo", SystemRoles.SampleReceiver);
    }

    private SampleUnit AddUnit(string code, string name)
    {
        var unit = SampleUnit.Create(code, name, null, _ctx.Clock.UtcNow);
        _ctx.Store.SampleUnits.Add(unit);
        return unit;
    }

    private User AddUnitUser(string userName, SampleUnit unit)
    {
        var user = _ctx.AddUser(userName, SystemRoles.SampleUnit);
        user.SetSampleUnit(unit.Id);
        return user;
    }

    private void SignIn(User user, params string[] permissions)
    {
        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = user.UserName;
        _ctx.CurrentUser.Permissions.Clear();
        _ctx.CurrentUser.Permissions.UnionWith(permissions);
    }

    private void AsUnit(User? user = null) => SignIn(user ?? _unitUser, [.. SystemRoles.SampleUnitPermissions]);

    private void AsReader() => SignIn(_receiver, Permissions.SamplesRead);

    /// <summary>Người quản lý nhưng không có quyền Nhận mẫu (để thấy hai quyền tách nhau).</summary>
    private void AsManager() => SignIn(_receiver, Permissions.SamplesRead, Permissions.SamplesManage);

    /// <summary>Người nhận mẫu: chỉ có quyền Nhận mẫu.</summary>
    private void AsReceiver(User? user = null) => SignIn(user ?? _receiver, Permissions.SamplesReceive);

    private static SaveSampleRegistrationRequest Request(
        string fullName = "Nguyễn Văn Mẫu (giả lập)", string? citizenId = "001085000123", string phone = "0900000123") => new(
        fullName,
        Gender.Male,
        new DateOnly(1985, 3, 12),
        "Kinh",
        "Không",
        null,
        citizenId,
        "DN4790000000123",
        "Kỹ sư",
        "Số 1 Đường Thử Nghiệm, Phường Mẫu (giả lập)",
        null,
        phone);

    private SampleRegistrationService Service => _ctx.CreateSampleRegistrationService();

    private async Task<SampleRegistrationDto> CreateAsync(User? user = null, SaveSampleRegistrationRequest? request = null)
    {
        AsUnit(user);
        var result = await Service.CreateAsync(request ?? Request(), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public async Task UnitAccount_CreatesAForm_NumberedForItsUnit_AndMayEditOrCancelIt()
    {
        var created = await CreateAsync();

        Assert.Equal("CLS-2026-000001", created.Number);
        Assert.Equal(_unit.Id, created.SampleUnitId);
        Assert.Equal("DV01", created.SampleUnitCode);
        Assert.Equal("donvi.demo Demo", created.CreatedByName);
        Assert.Equal("001085000123", created.CitizenId);
        Assert.True(created.CanEdit);
        Assert.True(created.CanCancel);
        var stored = Assert.Single(_ctx.Store.SampleRegistrations);
        Assert.Equal(_unitUser.Id, stored.CreatedByUserId);
    }

    [Fact]
    public async Task InvalidItems_AreRefused_WithoutUsingANumber()
    {
        AsUnit();

        var invalid = await Service.CreateAsync(Request(phone: "09"), CancellationToken.None);

        Assert.Equal(ErrorType.BusinessRule, invalid.Error!.Type);
        Assert.Equal("samples.rule", invalid.Error.Code);
        Assert.Empty(_ctx.Store.SampleRegistrations);
        Assert.Equal("CLS-2026-000001", (await CreateAsync()).Number);
    }

    [Fact]
    public async Task OnlyAccountsOfAnActiveUnit_CreateForms()
    {
        AsManager();
        var hospital = await Service.CreateAsync(Request(), CancellationToken.None);
        Assert.Equal(ErrorType.Forbidden, hospital.Error!.Type);
        Assert.Equal("samples.forbidden", hospital.Error.Code);

        var withoutUnit = _ctx.AddUser("donvi.chua.gan", SystemRoles.SampleUnit);
        AsUnit(withoutUnit);
        var noUnit = await Service.CreateAsync(Request(), CancellationToken.None);
        Assert.Equal("samples.no_unit", noUnit.Error!.Code);
        Assert.Equal(ErrorType.Forbidden, noUnit.Error.Type);
        Assert.Equal("samples.no_unit", (await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None)).Error!.Code);

        _unit.Update(_unit.Code, _unit.Name, null, isActive: false, _ctx.Clock.UtcNow);
        AsUnit();
        var stopped = await Service.CreateAsync(Request(), CancellationToken.None);
        Assert.Equal("samples.unit_inactive", stopped.Error!.Code);
        Assert.False((await Service.GetContextAsync(CancellationToken.None)).Value.CanRegister);
        Assert.Empty(_ctx.Store.SampleRegistrations);
    }

    [Fact]
    public async Task UnitAccount_SeesOnlyItsUnit_EvenWhenAskingForAnother_AndCannotOpenOtherUnitsForms()
    {
        var mine = await CreateAsync();
        var theirs = await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));

        AsUnit();
        var list = await Service.SearchAsync(new SampleRegistrationQuery(UnitId: _otherUnit.Id), CancellationToken.None);

        Assert.Equal(_unit.Id, _ctx.Store.LastSampleSearch!.UnitId);
        Assert.Equal([mine.Id], list.Value.Items.Select(i => i.Id));
        Assert.Equal(ErrorType.NotFound, (await Service.GetAsync(theirs.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Service.UpdateAsync(theirs.Id, Request(), CancellationToken.None)).Error!.Type);
        Assert.Equal(
            ErrorType.NotFound,
            (await Service.CancelAsync(theirs.Id, new CancelSampleRegistrationRequest("Nhầm"), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Service.PrintAsync(theirs.Id, CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Hospital_SeesEveryUnit_FiltersByUnit_ListIsMasked_DetailIsFullAndAudited()
    {
        await CreateAsync();
        var other = await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        AsReader();

        var all = await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None);
        var byUnit = await Service.SearchAsync(new SampleRegistrationQuery(UnitId: _otherUnit.Id), CancellationToken.None);

        Assert.Equal(2, all.Value.TotalCount);
        Assert.Equal([other.Id], byUnit.Value.Items.Select(i => i.Id));
        var row = all.Value.Items.Single(i => i.SampleUnitCode == "DV01");
        Assert.Equal("0010******23", row.CitizenIdMasked);
        Assert.Equal("090*****23", row.PhoneNumberMasked);
        Assert.Equal("Phòng khám Demo (giả lập)", row.SampleUnitName);

        var detail = await Service.GetAsync(row.Id, CancellationToken.None);

        Assert.Equal("001085000123", detail.Value.CitizenId);
        Assert.Equal("0900000123", detail.Value.PhoneNumber);
        Assert.False(detail.Value.CanEdit);
        Assert.False(detail.Value.CanCancel);
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationViewed);
        Assert.Equal(row.Id.ToString(), audit.EntityId);
        Assert.Equal(_receiver.Id, audit.UserId);
    }

    [Fact]
    public async Task Hospital_CannotEdit_TheReceivingDepartmentCancelsAnyUnitsForm_WithAReason()
    {
        var created = await CreateAsync();

        AsReader();
        Assert.Equal(ErrorType.Forbidden, (await Service.UpdateAsync(created.Id, Request(), CancellationToken.None)).Error!.Type);
        Assert.Equal(
            ErrorType.Forbidden,
            (await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Nhầm"), CancellationToken.None)).Error!.Type);

        AsManager();
        Assert.Equal(
            "samples.rule",
            (await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest(" "), CancellationToken.None)).Error!.Code);
        var cancelled = await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lập trùng phiếu"), CancellationToken.None);

        Assert.True(cancelled.Value.IsCancelled);
        Assert.Equal("Lập trùng phiếu", cancelled.Value.CancelReason);
        Assert.Equal("nhanmau.demo Demo", cancelled.Value.CancelledByName);
        Assert.False(cancelled.Value.CanCancel);
        Assert.Equal(
            "samples.cancelled",
            (await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lần nữa"), CancellationToken.None)).Error!.Code);

        AsUnit();
        var edit = await Service.UpdateAsync(created.Id, Request(), CancellationToken.None);
        Assert.Equal("samples.cancelled", edit.Error!.Code);
        Assert.False((await Service.GetAsync(created.Id, CancellationToken.None)).Value.CanEdit);
    }

    [Fact]
    public async Task UnitAccount_EditsItsForm_AndCancelsItWithAReason()
    {
        var created = await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromMinutes(5));

        var updated = await Service.UpdateAsync(created.Id, Request("Nguyễn Văn Sửa (giả lập)"), CancellationToken.None);
        Assert.Equal("Nguyễn Văn Sửa (giả lập)", updated.Value.FullName);
        Assert.Equal(created.Number, updated.Value.Number);
        Assert.Equal(_ctx.Clock.UtcNow, updated.Value.UpdatedAtUtc);

        var cancelled = await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Người bệnh không gửi mẫu"), CancellationToken.None);
        Assert.True(cancelled.Value.IsCancelled);
        Assert.Equal("donvi.demo Demo", cancelled.Value.CancelledByName);
    }

    [Fact]
    public async Task StoppedUnit_ItsAccountsStillSeePrintAndExportOldForms_ButCannotEditOrCancelThem()
    {
        var created = await CreateAsync();
        _unit.Update(_unit.Code, _unit.Name, null, isActive: false, _ctx.Clock.UtcNow);
        AsUnit();

        var detail = await Service.GetAsync(created.Id, CancellationToken.None);
        var list = await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None);
        var print = await Service.PrintAsync(created.Id, CancellationToken.None);
        var export = await Service.ExportAsync(new SampleRegistrationQuery(), CancellationToken.None);
        var edit = await Service.UpdateAsync(created.Id, Request("Nguyễn Văn Sửa (giả lập)"), CancellationToken.None);
        var cancel = await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None);

        Assert.True(detail.IsSuccess, detail.Error?.Message);
        Assert.False(detail.Value.CanEdit);
        Assert.False(detail.Value.CanCancel);
        Assert.Equal([created.Id], list.Value.Items.Select(i => i.Id));
        Assert.True(print.IsSuccess, print.Error?.Message);
        Assert.True(export.IsSuccess, export.Error?.Message);
        Assert.Equal(ErrorType.Forbidden, edit.Error!.Type);
        Assert.Equal(ErrorType.Forbidden, cancel.Error!.Type);
        var stored = Assert.Single(_ctx.Store.SampleRegistrations);
        Assert.Equal("Nguyễn Văn Mẫu (giả lập)", stored.FullName);
        Assert.False(stored.IsCancelled);

        // Dùng lại đơn vị thì tài khoản sửa được ngay; bộ phận nhận mẫu hủy được phiếu của đơn vị đã ngưng.
        _unit.Update(_unit.Code, _unit.Name, null, isActive: true, _ctx.Clock.UtcNow);
        Assert.True((await Service.UpdateAsync(created.Id, Request("Nguyễn Văn Sửa (giả lập)"), CancellationToken.None)).IsSuccess);
        _unit.Update(_unit.Code, _unit.Name, null, isActive: false, _ctx.Clock.UtcNow);
        AsManager();
        Assert.True((await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task StoppedAccounts_AndAccountsWithoutTheModule_AreRefused()
    {
        AsUnit();
        _unitUser.Deactivate();
        Assert.Equal(ErrorType.Unauthorized, (await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None)).Error!.Type);

        var doctor = _ctx.AddUser("bacsi.demo");
        SignIn(doctor, Permissions.ConsentsRead, Permissions.PatientsRead);
        Assert.Equal(ErrorType.Forbidden, (await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.GetContextAsync(CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Search_UsesVietnamDays_AndChecksTheFilter()
    {
        AsReader();

        await Service.SearchAsync(
            new SampleRegistrationQuery(From: new DateOnly(2026, 11, 1), To: new DateOnly(2026, 11, 30), State: SampleRegistrationState.Active),
            CancellationToken.None);

        var search = _ctx.Store.LastSampleSearch!;
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero), search.FromUtc);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 17, 0, 0, TimeSpan.Zero), search.ToUtc);
        Assert.Equal(SampleRegistrationState.Active, search.State);
        Assert.Null(search.UnitId);

        Assert.Contains("to", (await Service.SearchAsync(
            new SampleRegistrationQuery(From: new DateOnly(2026, 11, 2), To: new DateOnly(2026, 11, 1)), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("keyword", (await Service.SearchAsync(
            new SampleRegistrationQuery(Keyword: new string('a', 101)), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("state", (await Service.SearchAsync(
            new SampleRegistrationQuery(State: (SampleRegistrationState)9), CancellationToken.None)).Error!.FieldErrors!.Keys);
    }

    [Theory]
    [InlineData("mẫu nguyễn", true)]
    [InlineData("001085000123", true)]
    [InlineData("001 085 000 123", true)]
    [InlineData("CLS-2026-000001", true)]
    [InlineData("nguyễn khác", false)]
    [InlineData("079192000456", false)]
    public async Task Search_ByNameWords_Number_OrCitizenId(string keyword, bool found)
    {
        await CreateAsync();
        AsReader();

        var result = await Service.SearchAsync(new SampleRegistrationQuery(Keyword: keyword), CancellationToken.None);

        Assert.Equal(found ? 1 : 0, result.Value.TotalCount);
    }

    [Fact]
    public async Task Search_ByState_SeparatesCancelledForms()
    {
        var kept = await CreateAsync();
        var dropped = await CreateAsync(request: Request("Lê Văn Hủy (giả lập)", citizenId: null));
        await Service.CancelAsync(dropped.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None);

        var active = await Service.SearchAsync(new SampleRegistrationQuery(State: SampleRegistrationState.Active), CancellationToken.None);
        var cancelled = await Service.SearchAsync(new SampleRegistrationQuery(State: SampleRegistrationState.Cancelled), CancellationToken.None);
        var both = await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None);

        Assert.Equal([kept.Id], active.Value.Items.Select(i => i.Id));
        Assert.Equal([dropped.Id], cancelled.Value.Items.Select(i => i.Id));
        Assert.Equal(2, both.Value.TotalCount);
    }

    [Fact]
    public async Task Export_HasTheTwelveItems_SortedByUnit_FullNumbers_AndIsAuditedWithoutTheKeyword()
    {
        await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        await CreateAsync();
        AsReader();

        var result = await Service.ExportAsync(new SampleRegistrationQuery(Keyword: "giả lập"), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.EndsWith(".xlsx", result.Value.FileName, StringComparison.Ordinal);
        Assert.StartsWith("phieu-dang-ky-gui-mau-", result.Value.FileName, StringComparison.Ordinal);
        var writer = _ctx.XlsxWriter;
        Assert.Contains("Số căn cước/mã số định danh cá nhân/số hộ chiếu", writer.Headers);
        Assert.Equal(22, writer.Headers.Count);
        Assert.Equal(["DV01", "DV02"], writer.Rows.Select(r => r[writer.Headers.ToList().IndexOf("Mã đơn vị gửi mẫu")]));
        Assert.Equal("001085000123", writer.Cell(0, "Số căn cước/mã số định danh cá nhân/số hộ chiếu"));
        Assert.Equal("0900000123", writer.Cell(0, "Số điện thoại liên lạc"));
        Assert.Equal("DN4790000000123", writer.Cell(0, "Mã thẻ BHYT"));
        Assert.Equal("Nam", writer.Cell(0, "Giới tính"));
        Assert.Equal("Chờ nhận mẫu", writer.Cell(0, "Trạng thái"));
        Assert.Contains(writer.Properties, p => p.Key == "Đơn vị gửi mẫu" && p.Value == "Mọi đơn vị");
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationsExported);
        Assert.Contains("\"keyword\":\"***\"", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"rows\":2", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"format\":\"xlsx\"", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("giả lập", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnitAccount_ExportsOnlyItsUnit()
    {
        await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        await CreateAsync();

        var result = await Service.ExportAsync(new SampleRegistrationQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(_ctx.XlsxWriter.Rows);
        Assert.Contains(_ctx.XlsxWriter.Properties, p => p.Key == "Đơn vị gửi mẫu" && p.Value == "DV01 – Phòng khám Demo (giả lập)");
    }

    [Fact]
    public async Task Print_OnePagePerForm_WithUnitAuthorAndCancellation_AndIsAudited()
    {
        var created = await CreateAsync();

        var one = await Service.PrintAsync(created.Id, CancellationToken.None);

        Assert.Equal("application/pdf", one.Value.ContentType);
        Assert.Equal("phieu-dang-ky-CLS-2026-000001.pdf", one.Value.FileName);
        var page = Assert.Single(_ctx.SamplePdf.Last!.Pages);
        Assert.Equal("DV01 – Phòng khám Demo (giả lập)", page.UnitText);
        Assert.Equal("001085000123", page.CitizenId);
        Assert.StartsWith("Người lập: donvi.demo Demo, lúc ", page.CreatedText, StringComparison.Ordinal);
        Assert.Null(page.AlertText);
        Assert.Equal("Hạn nhận mẫu: 15:00 12/11/2026 (24 giờ kể từ lúc lập phiếu)", page.StatusText);
        Assert.Contains(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationsPrinted && a.EntityId == created.Id.ToString());

        await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None);
        await CreateAsync(request: Request("Phạm Văn Hai (giả lập)", citizenId: null));
        AsReader();
        var many = await Service.PrintManyAsync(new SampleRegistrationQuery(), CancellationToken.None);

        Assert.True(many.IsSuccess);
        Assert.Equal(2, _ctx.SamplePdf.Last!.Pages.Count);
        Assert.Equal("ĐÃ THU HỒI lúc 15:00 11/11/2026 (donvi.demo Demo): Lập nhầm", _ctx.SamplePdf.Last.Pages[0].AlertText);
        Assert.Null(_ctx.SamplePdf.Last.Pages[0].StatusText);
        Assert.Null(_ctx.SamplePdf.Last.Pages[1].AlertText);
        Assert.Contains("nhanmau.demo Demo", _ctx.SamplePdf.Last.PrintedText, StringComparison.Ordinal);
        var manyAudit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationsPrinted && a.EntityId is null);
        Assert.Equal(_receiver.Id, manyAudit.UserId);
        Assert.Contains("\"rows\":2", manyAudit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("format", manyAudit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PrintMany_NothingOrTooMany_IsRefused()
    {
        AsReader();
        Assert.Equal(
            "samples.nothing_to_print",
            (await Service.PrintManyAsync(new SampleRegistrationQuery(), CancellationToken.None)).Error!.Code);

        for (var i = 0; i < SampleRegistrationService.MaxPrintPages + 1; i++)
        {
            _ctx.Store.SampleRegistrations.Add(SampleRegistration.Create(
                $"CLS-2026-{i + 1:000000}",
                _unit.Id,
                new SampleRegistrationDetails("Người bệnh (giả lập)", Gender.Female, new DateOnly(1990, 1, 1), "Kinh", "Không", null, null, null,
                    null, "Địa chỉ (giả lập)", null, "0900000000"),
                _unitUser.Id,
                "donvi.demo Demo",
                _ctx.Clock.UtcNow,
                new DateOnly(2026, 11, 11)));
        }

        var tooMany = await Service.PrintManyAsync(new SampleRegistrationQuery(), CancellationToken.None);
        Assert.Equal("samples.too_many", tooMany.Error!.Code);
        Assert.Null(_ctx.SamplePdf.Last);
    }

    [Fact]
    public async Task Context_TellsWhatTheAccountCanDo()
    {
        AsUnit();
        var unit = (await Service.GetContextAsync(CancellationToken.None)).Value;
        Assert.True(unit.CanRegister);
        Assert.False(unit.CanReadAll);
        Assert.Equal("DV01", unit.Unit!.Code);

        Assert.False(unit.CanReceive);
        Assert.Equal(24, unit.ValidHours);

        AsReader();
        var reader = (await Service.GetContextAsync(CancellationToken.None)).Value;
        Assert.Equal((false, true, false, false), (reader.CanRegister, reader.CanReadAll, reader.CanManage, reader.CanReceive));
        Assert.Null(reader.Unit);

        AsManager();
        var manager = (await Service.GetContextAsync(CancellationToken.None)).Value;
        Assert.True(manager.CanManage);
        Assert.False(manager.CanReceive);

        // Quyền Nhận mẫu kèm quyền xem phiếu của mọi đơn vị (để đối chiếu khi nhận mẫu).
        AsReceiver();
        var receiver = (await Service.GetContextAsync(CancellationToken.None)).Value;
        Assert.Equal((false, true, false, true), (receiver.CanRegister, receiver.CanReadAll, receiver.CanManage, receiver.CanReceive));
    }

    [Fact]
    public async Task Units_AreManagedWithSamplesManage_CodesAreUnique_AndCountAccounts()
    {
        var units = _ctx.CreateSampleUnitService();
        AsReader();
        Assert.Equal(ErrorType.Forbidden, (await units.CreateAsync(new SaveSampleUnitRequest("DV03", "Đơn vị Demo 3 (giả lập)", null), CancellationToken.None)).Error!.Type);
        Assert.Equal(
            ErrorType.Forbidden,
            (await units.UpdateAsync(_unit.Id, new SaveSampleUnitRequest("DV01", "Đổi tên (giả lập)", null, IsActive: false), CancellationToken.None)).Error!.Type);
        Assert.True(_unit.IsActive);
        Assert.Equal("Phòng khám Demo (giả lập)", _unit.Name);
        var listed = await units.ListAsync(CancellationToken.None);
        Assert.Equal(["DV01", "DV02"], listed.Value.Select(u => u.Code));
        Assert.Equal(1, listed.Value[0].AccountCount);

        AsManager();
        var created = await units.CreateAsync(new SaveSampleUnitRequest(" dv03 ", "Đơn vị Demo 3 (giả lập)", "Ghi chú"), CancellationToken.None);
        Assert.Equal("DV03", created.Value.Code);
        Assert.Equal(0, created.Value.AccountCount);
        Assert.Equal(
            "samples.unit_code_exists",
            (await units.CreateAsync(new SaveSampleUnitRequest("DV01", "Trùng mã (giả lập)", null), CancellationToken.None)).Error!.Code);
        Assert.Equal(
            "samples.unit_rule",
            (await units.CreateAsync(new SaveSampleUnitRequest("ĐV 04", "Mã sai (giả lập)", null), CancellationToken.None)).Error!.Code);
        Assert.Equal(
            "samples.unit_code_exists",
            (await units.UpdateAsync(created.Value.Id, new SaveSampleUnitRequest("DV02", "Đơn vị Demo 3 (giả lập)", null), CancellationToken.None)).Error!.Code);

        var stopped = await units.UpdateAsync(created.Value.Id, new SaveSampleUnitRequest("DV03", "Đơn vị Demo 3 (giả lập)", null, IsActive: false), CancellationToken.None);
        Assert.False(stopped.Value.IsActive);
        Assert.Equal(ErrorType.NotFound, (await units.UpdateAsync(Guid.NewGuid(), new SaveSampleUnitRequest("DV09", "Không có", null), CancellationToken.None)).Error!.Type);

        AsUnit();
        Assert.Equal(ErrorType.Forbidden, (await units.ListAsync(CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task UserAdmin_SampleUnitAccount_HasOnlyThatRole_NoDepartment_AndAnActiveUnit()
    {
        var admin = _ctx.CreateUserAdminService();
        var role = _ctx.RoleByCode(SystemRoles.SampleUnit).Id;
        var department = _ctx.AddDepartment("HSH", "Khoa Huyết học – Sinh hóa");
        CreateUserRequest NewAccount(Guid? unitId, Guid? departmentId = null, params Guid[] roles) =>
            new("donvi.moi", "Đơn vị Mới (giả lập)", null, null, null, departmentId, null, roles.Length == 0 ? [role] : roles, "Mat-Khau-Tam-2026",
                SampleUnitId: unitId);

        Assert.Contains("sampleUnitId", (await admin.CreateAsync(NewAccount(null), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("departmentId", (await admin.CreateAsync(NewAccount(_unit.Id, department.Id), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("roleIds", (await admin.CreateAsync(
            NewAccount(_unit.Id, null, role, _ctx.RoleByCode(SystemRoles.Nurse).Id), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("sampleUnitId", (await admin.CreateAsync(
            NewAccount(_unit.Id, department.Id, _ctx.RoleByCode(SystemRoles.Nurse).Id), CancellationToken.None)).Error!.FieldErrors!.Keys);
        Assert.Contains("sampleUnitId", (await admin.CreateAsync(NewAccount(Guid.NewGuid()), CancellationToken.None)).Error!.FieldErrors!.Keys);
        _otherUnit.Update(_otherUnit.Code, _otherUnit.Name, null, isActive: false, _ctx.Clock.UtcNow);
        Assert.Contains("sampleUnitId", (await admin.CreateAsync(NewAccount(_otherUnit.Id), CancellationToken.None)).Error!.FieldErrors!.Keys);

        var created = await admin.CreateAsync(NewAccount(_unit.Id), CancellationToken.None);

        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Equal(_unit.Id, created.Value.SampleUnitId);
        Assert.Equal("Phòng khám Demo (giả lập)", created.Value.SampleUnitName);
        Assert.Null(created.Value.DepartmentId);
        Assert.Equal(_unit.Id, _ctx.Store.Users.Single(u => u.UserName == "donvi.moi").SampleUnitId);

        var moved = await admin.UpdateAsync(
            created.Value.Id,
            new UpdateUserRequest("Đơn vị Mới (giả lập)", null, null, null, null, null, [_ctx.RoleByCode(SystemRoles.Nurse).Id]),
            CancellationToken.None);
        Assert.True(moved.IsSuccess, moved.Error?.Message);
        Assert.Null(moved.Value.SampleUnitId);
        Assert.Null(_ctx.Store.Users.Single(u => u.UserName == "donvi.moi").SampleUnitId);
    }

    [Fact]
    public async Task SampleUnitRole_PermissionsAreFixed_AndTheRegisterPermissionBelongsToItOnly()
    {
        var roles = _ctx.CreateRoleService();
        var unitRole = _ctx.RoleByCode(SystemRoles.SampleUnit);

        var changed = await roles.UpdatePermissionsAsync(
            unitRole.Id, new([.. SystemRoles.SampleUnitPermissions, Permissions.PatientsRead]), CancellationToken.None);
        var granted = await roles.UpdatePermissionsAsync(
            _ctx.RoleByCode(SystemRoles.Nurse).Id, new([Permissions.PatientsRead, Permissions.SamplesRegister]), CancellationToken.None);

        Assert.Equal("roles.sample_unit_immutable", changed.Error?.Code);
        Assert.Equal(SystemRoles.SampleUnitPermissions.Order(StringComparer.Ordinal), unitRole.PermissionCodes.Order(StringComparer.Ordinal));
        Assert.Contains("permissions", granted.Error!.FieldErrors!.Keys);
        Assert.DoesNotContain(Permissions.SamplesRegister, _ctx.RoleByCode(SystemRoles.Nurse).PermissionCodes);
        var listed = await roles.ListAsync(CancellationToken.None);
        Assert.True(listed.Single(r => r.Code == SystemRoles.SampleUnit).IsLocked);
        Assert.False(listed.Single(r => r.Code == SystemRoles.SampleReceiver).IsLocked);
    }
}
