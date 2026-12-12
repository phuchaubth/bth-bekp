using System.Security.Cryptography;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Exports;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Xuất PDF phiếu đã ký ra thư mục theo quy tắc đặt tên (quyết định 113). Dữ liệu giả lập.</summary>
public sealed class PdfExportServiceTests
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";

    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly CancellationToken Ct = CancellationToken.None;

    /// <summary>Người bệnh BN000125 có lượt TN-0001 hôm nay.</summary>
    private static ConsentScenario Scenario()
    {
        var s = ConsentScenario.Create();
        s.Ctx.EncounterSource.Add("BN000125", "TN-0001", Today.ToDateTime(new TimeOnly(7, 30)), "Phòng khám 1", "Nguyễn Tiếp Đón (giả lập)");
        return s;
    }

    /// <summary>Tiếp đón khoa Khám bệnh lập, cho ký và xác nhận một phiếu CK-01 (gắn lượt tiếp nhận khi có <paramref name="encounterNo"/>).</summary>
    private static async Task<ConsentForm> CompletedCk01(ConsentScenario s, string? encounterNo = "TN-0001")
    {
        if (encounterNo is not null && !s.Ctx.EncounterSource.IsEnabled)
        {
            s.Ctx.TurnOnEncounters();
        }

        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        Assert.True((await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        Assert.True((await s.Signing.StartSigningAsync(form.Id, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        var signed = await s.Signing.SignAsPatientAsync(form.Id, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        var completed = await s.Signing.CompleteAsync(
            form.Id, new(SignaturePng, EncounterNo: encounterNo, EncounterDate: encounterNo is null ? null : Today), Ct);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        return s.Ctx.Store.ConsentForms.Single(f => f.Id == form.Id);
    }

    /// <summary>Đăng nhập như người xuất dữ liệu của khoa <paramref name="department"/>.</summary>
    private static void LogInAsExporter(ConsentScenario s, Department department, params string[] extraPermissions) =>
        s.LogIn(department, [Permissions.ExportsRun, .. extraPermissions]);

    [Fact]
    public async Task List_ShowsTodaysCompletedForms_WithTheFileName_OrWhyItCannotBeExported()
    {
        var s = Scenario();
        var noEncounter = await CompletedCk01(s, encounterNo: null);
        var ready = await CompletedCk01(s);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var draft = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        LogInAsExporter(s, s.Kkb);

        var list = (await s.Ctx.CreatePdfExportService().ListAsync(new(), Ct)).Value;

        Assert.Equal((PdfFileNameRule.Default, Today, Today, false, 500), (list.Rule, list.From, list.To, list.Truncated, list.MaxItems));
        Assert.Equal([noEncounter.Id, ready.Id], list.Items.Select(i => i.FormId));
        Assert.DoesNotContain(list.Items, i => i.FormId == draft.Id);
        var first = list.Items[0];
        Assert.Equal(((string?)null, (string?)null, "Phiếu chưa gắn lượt tiếp nhận."), (first.FileName, first.Sha256, first.Problem));
        var second = list.Items[1];
        Assert.Equal(
            ("TN-0001-BN000125.pdf", ready.SignedPdfSha256, (string?)null, "TN-0001", "BN000125", "CK-01", "Khoa Khám bệnh"),
            (second.FileName, second.Sha256, second.Problem, second.EncounterNo, second.PatientCode, second.TemplateCode, second.DepartmentName));
        Assert.Equal("Phạm Thị Dung (giả lập)", second.PatientName);
    }

    [Fact]
    public async Task List_OnlyShowsFormsInTheUsersDepartments()
    {
        var s = Scenario();
        await CompletedCk01(s);

        LogInAsExporter(s, s.Noi);
        var otherDepartment = (await s.Ctx.CreatePdfExportService().ListAsync(new(), Ct)).Value;
        LogInAsExporter(s, s.Noi, Permissions.ScopeAllDepartments);
        var allDepartments = (await s.Ctx.CreatePdfExportService().ListAsync(new(), Ct)).Value;

        Assert.Empty(otherDepartment.Items);
        Assert.Single(allDepartments.Items);
    }

    [Fact]
    public async Task List_FiltersByCompletionDay_TemplateAndDepartment()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        LogInAsExporter(s, s.Kkb, Permissions.ScopeAllDepartments);
        var service = s.Ctx.CreatePdfExportService();

        var yesterday = (await service.ListAsync(new(Today.AddDays(-1), Today.AddDays(-1)), Ct)).Value;
        var tomorrow = (await service.ListAsync(new(Today.AddDays(1), Today.AddDays(1)), Ct)).Value;
        var range = (await service.ListAsync(new(Today.AddDays(-30), Today), Ct)).Value;
        var otherTemplate = (await service.ListAsync(new(Today, Today, TemplateId: s.Tn01.Id), Ct)).Value;
        var otherDepartment = (await service.ListAsync(new(Today, Today, DepartmentId: s.Noi.Id), Ct)).Value;
        var sameTemplateAndDepartment = (await service.ListAsync(new(Today, Today, s.Ck01.Id, s.Kkb.Id), Ct)).Value;

        Assert.Empty(yesterday.Items);
        Assert.Empty(tomorrow.Items);
        Assert.Equal([form.Id], range.Items.Select(i => i.FormId));
        Assert.Empty(otherTemplate.Items);
        Assert.Empty(otherDepartment.Items);
        Assert.Equal([form.Id], sameTemplateAndDepartment.Items.Select(i => i.FormId));
    }

    [Theory]
    [InlineData(0, -1, "to")]
    [InlineData(-31, 0, "from")]
    public async Task List_RefusesAnInvalidOrTooLongRange(int fromOffset, int toOffset, string field)
    {
        var s = Scenario();
        LogInAsExporter(s, s.Kkb);

        var result = await s.Ctx.CreatePdfExportService().ListAsync(new(Today.AddDays(fromOffset), Today.AddDays(toOffset)), Ct);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Contains(field, result.Error.FieldErrors!.Keys);
    }

    [Fact]
    public async Task List_OverTheLimit_ShowsTheFirstFormsAndSaysSo()
    {
        var s = Scenario();
        LogInAsExporter(s, s.Kkb);
        var records = Enumerable.Range(1, PdfExportService.MaxItems + 1)
            .Select(n => new PdfExportRecord(
                Guid.NewGuid(), $"PDT-2026-{n:000000}", "Người bệnh (giả lập)", "BN" + n, "CK-01", "Phiếu", "KKB", "Khoa Khám bệnh",
                s.Ctx.Clock.UtcNow, "TN-" + n, "ab"))
            .ToList();
        var stub = new StubPdfExportRepository(records);
        var service = new PdfExportService(
            s.Service, stub, new InMemorySystemSettingRepository(s.Ctx.Store), s.Ctx.Documents, s.Ctx.Store, s.Ctx.Clock, s.Ctx.CurrentUser);

        var list = (await service.ListAsync(new(), Ct)).Value;

        Assert.Equal(PdfExportService.MaxItems + 1, stub.LastSearch!.Limit);
        Assert.True(list.Truncated);
        Assert.Equal(PdfExportService.MaxItems, list.Items.Count);
    }

    [Fact]
    public async Task GetFile_ReturnsTheSignedPdf_WithTheRuleName_AndRecordsTheExport()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        LogInAsExporter(s, s.Kkb);
        var auditsBefore = s.Ctx.Store.AuditLogs.Count;

        var file = (await s.Ctx.CreatePdfExportService().GetFileAsync(form.Id, Ct)).Value;

        Assert.Equal("TN-0001-BN000125.pdf", file.FileName);
        Assert.Equal(form.SignedPdfSha256, Convert.ToHexStringLower(SHA256.HashData(file.Content)));
        var audit = Assert.Single(s.Ctx.Store.AuditLogs.Skip(auditsBefore));
        Assert.Equal((AuditActions.ConsentFormPdfExported, form.Id.ToString()), (audit.Action, audit.EntityId));
        Assert.Contains("TN-0001-BN000125.pdf", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFile_OutsideTheUsersDepartments_IsNotFound()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        LogInAsExporter(s, s.Noi);

        var result = await s.Ctx.CreatePdfExportService().GetFileAsync(form.Id, Ct);

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
    }

    [Fact]
    public async Task GetFile_OnlyForCompletedForms_WithAFileName_AndAnIntactPdf()
    {
        var s = Scenario();
        var noEncounter = await CompletedCk01(s, encounterNo: null);
        var revoked = await CompletedCk01(s);
        s.Ctx.CurrentUser.Permissions.Add(Permissions.ConsentsRevoke);
        Assert.True((await s.Signing.RevokeAsync(revoked.Id, new("Ghi sai hình thức khám"), Ct)).IsSuccess);
        var tampered = await CompletedCk01(s);
        s.Ctx.Documents.Tamper(tampered.SignedPdfKey!);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var draft = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        LogInAsExporter(s, s.Kkb);
        var service = s.Ctx.CreatePdfExportService();
        var auditsBefore = s.Ctx.Store.AuditLogs.Count;

        var withoutEncounter = await service.GetFile(noEncounter.Id);
        var revokedFile = await service.GetFile(revoked.Id);
        var tamperedFile = await service.GetFile(tampered.Id);
        var draftFile = await service.GetFile(draft.Id);

        Assert.Equal(("pdf_export.no_file_name", "Phiếu chưa gắn lượt tiếp nhận."), (withoutEncounter.Error!.Code, withoutEncounter.Error.Message));
        Assert.Equal("pdf_export.not_signed", revokedFile.Error!.Code);
        Assert.Equal("consent_forms.signed_pdf_unavailable", tamperedFile.Error!.Code);
        Assert.Equal("pdf_export.not_signed", draftFile.Error!.Code);
        Assert.Equal(auditsBefore, s.Ctx.Store.AuditLogs.Count);
    }

    [Fact]
    public async Task Rule_IsTheDefaultUntilChanged_ThenAppliesImmediately()
    {
        var s = Scenario();
        var noEncounter = await CompletedCk01(s, encounterNo: null);
        LogInAsExporter(s, s.Kkb, Permissions.SettingsManage);
        var service = s.Ctx.CreatePdfExportService();

        var before = await service.GetRuleAsync(Ct);
        var updated = await service.UpdateRuleAsync(new("  {sophieu}_{MaMau} "), Ct);
        var after = await service.GetRuleAsync(Ct);
        var list = (await service.ListAsync(new(), Ct)).Value;
        var file = (await service.GetFile(noEncounter.Id)).Value;

        Assert.Equal((PdfFileNameRule.Default, true, (DateTimeOffset?)null), (before.Rule, before.IsDefault, before.UpdatedAtUtc));
        Assert.Equal(PdfFileNameRule.Placeholders, before.Placeholders);
        Assert.True(updated.IsSuccess, updated.Error?.Message);
        Assert.Equal(("{SoPhieu}_{MaMau}", false, "PDT-2026-000123_QT-KNGT-BM02.pdf"), (after.Rule, after.IsDefault, after.Example));
        Assert.Equal(s.Ctx.Clock.UtcNow, after.UpdatedAtUtc);
        Assert.Equal("{SoPhieu}_{MaMau}", s.Ctx.Store.SystemSettings.Single(x => x.Key == SettingKeys.PdfExportFileNameRule).Value);
        var item = Assert.Single(list.Items);
        Assert.Equal(($"{noEncounter.FormNo}_CK-01.pdf", (string?)null), (item.FileName, item.Problem));
        Assert.Equal($"{noEncounter.FormNo}_CK-01.pdf", file.FileName);
    }

    [Fact]
    public async Task Rule_Invalid_IsRefused_AndTheStoredRuleIsKept()
    {
        var s = Scenario();
        LogInAsExporter(s, s.Kkb, Permissions.SettingsManage);
        var service = s.Ctx.CreatePdfExportService();
        Assert.True((await service.UpdateRuleAsync(new("{SoPhieu}"), Ct)).IsSuccess);

        var invalid = await service.UpdateRuleAsync(new("{SoPhieu}/{MaMau}"), Ct);

        Assert.Equal(ErrorType.Validation, invalid.Error!.Type);
        Assert.Contains("rule", invalid.Error.FieldErrors!.Keys);
        Assert.Equal("{SoPhieu}", (await service.GetRuleAsync(Ct)).Rule);
    }

    [Fact]
    public async Task Rule_StoredValueThatIsNoLongerValid_FallsBackToTheDefault()
    {
        var s = Scenario();
        s.Ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.PdfExportFileNameRule, "{TruongDaBo}", s.Ctx.Clock.UtcNow));
        LogInAsExporter(s, s.Kkb);

        var rule = await s.Ctx.CreatePdfExportService().GetRuleAsync(Ct);

        Assert.Equal((PdfFileNameRule.Default, true), (rule.Rule, rule.IsDefault));
    }

    /// <summary>Repository trả sẵn danh sách phiếu (thử giới hạn số phiếu mà không phải lập hàng trăm phiếu).</summary>
    private sealed class StubPdfExportRepository(IReadOnlyList<PdfExportRecord> records) : IPdfExportRepository
    {
        public PdfExportSearch? LastSearch { get; private set; }

        public Task<IReadOnlyList<PdfExportRecord>> ListAsync(PdfExportSearch search, CancellationToken cancellationToken)
        {
            LastSearch = search;
            return Task.FromResult<IReadOnlyList<PdfExportRecord>>([.. records.Take(search.Limit)]);
        }

        public Task<PdfExportRecord?> GetAsync(Guid formId, CancellationToken cancellationToken) =>
            Task.FromResult(records.FirstOrDefault(r => r.FormId == formId));
    }
}

internal static class PdfExportServiceTestExtensions
{
    public static Task<Result<ConsentPdfFile>> GetFile(this PdfExportService service, Guid formId) =>
        service.GetFileAsync(formId, CancellationToken.None);
}
