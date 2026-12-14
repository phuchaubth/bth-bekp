using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Application.Exports;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Quyết định 127: hồ sơ người bệnh chưa có mã y tế được điền mã người bệnh trên HIS của lượt tiếp nhận đã gắn vào phiếu, lúc hoàn
/// tất phiếu và lúc mở trang xuất PDF (phiếu gắn lượt từ trước), để phiếu xuất được theo quy tắc đặt tên có mã y tế. Dữ liệu giả lập.
/// </summary>
public sealed class PatientCodeFromHisTests
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";

    private const string MissingCode = "Hồ sơ người bệnh chưa có mã y tế.";

    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026, tức 15:00 giờ Việt Nam).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly CancellationToken Ct = CancellationToken.None;

    private static DateTime At(DateOnly day, int hour, int minute) => day.ToDateTime(new TimeOnly(hour, minute));

    /// <summary>Đã kết nối API thông tin người bệnh và bật gắn lượt tiếp nhận khi hoàn tất.</summary>
    private static ConsentScenario Scenario()
    {
        var s = ConsentScenario.Create();
        s.Ctx.TurnOnEncounters();
        return s;
    }

    /// <summary>Hồ sơ người bệnh (nam) chưa có mã y tế; có số CCCD khi <paramref name="citizenId"/> khác null.</summary>
    private static Patient NoCode(ConsentScenario s, string fullName, int birthYear, string? citizenId = null, string? patientCode = null)
    {
        var patient = Patient.Create(
            new PatientDetails(
                fullName, new DateOnly(birthYear, 3, 4), Gender.Male, citizenId, null, null, "Số 12 Đường Thử Nghiệm", null, null, "Kinh",
                null, "Việt Nam", null, patientCode),
            s.Ctx.Clock.UtcNow);
        s.Ctx.Store.Patients.Add(patient);
        return patient;
    }

    /// <summary>Tiếp đón lập và trình ký một phiếu CK-01 của <paramref name="patient"/>; người bệnh đã ký, chờ xác nhận cuối.</summary>
    private static async Task<Guid> PatientSigned(ConsentScenario s, Patient patient)
    {
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(patient.Id, s.Ck01.Id, null), Ct)).Value;
        Assert.True((await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        Assert.True((await s.Signing.StartSigningAsync(form.Id, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        var signed = await s.Signing.SignAsPatientAsync(form.Id, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        return form.Id;
    }

    /// <summary>
    /// Phiếu CK-01 của <paramref name="patient"/> đã hoàn tất, gắn lượt <paramref name="encounterNo"/> tiếp nhận ngày
    /// <paramref name="day"/> (mặc định hôm nay).
    /// </summary>
    private static async Task<Guid> Completed(ConsentScenario s, Patient patient, string encounterNo, DateOnly? day = null)
    {
        var formId = await PatientSigned(s, patient);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: encounterNo, EncounterDate: day ?? Today), Ct);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        return formId;
    }

    private static List<AuditLog> Filled(ConsentScenario s) => [.. s.Ctx.Store.AuditLogs.Where(a => a.Action == AuditActions.PatientCodeFilledFromHis)];

    /// <summary>Người xuất dữ liệu của Khoa Khám bệnh.</summary>
    private static void LogInAsExporter(ConsentScenario s) => s.LogIn(s.Kkb, [Permissions.ExportsRun]);

    [Fact]
    public async Task Complete_WithAnEncounterFoundByTheCitizenId_FillsTheMissingCode_KeepsTheSignedContent_AndLogsIt()
    {
        var s = Scenario();
        var patient = NoCode(s, "Hoàng Văn Chưa Mã (giả lập)", 1990, "036090000127");
        s.Ctx.EncounterSource.Add("036090000127", "TN-0127", At(Today, 9, 15), "Phòng khám 2", null, hisPatientCode: " BN000127 ");
        var formId = await PatientSigned(s, patient);

        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0127", EncounterDate: Today), Ct);

        Assert.True(completed.IsSuccess, completed.Error?.Message);
        // Chỉ điền mã, không coi là đã đối chiếu nhân thân với HIS.
        Assert.Equal(("BN000127", (DateTimeOffset?)null), (patient.PatientCode, patient.HisVerifiedAtUtc));
        // PDF đã ký giữ thông tin người bệnh lúc trình ký; mã mới chỉ dùng cho tên file xuất.
        Assert.Null(s.Ctx.Pdf.Last!.Patient.PatientCode);
        var audit = Assert.Single(Filled(s));
        Assert.Equal((nameof(Patient), patient.Id.ToString()), (audit.EntityType, audit.EntityId));
        Assert.Equal("{\"patientCode\":\"BN000127\",\"encounter\":\"TN-0127\",\"trigger\":\"complete\"}", audit.Details);
    }

    [Fact]
    public async Task Complete_WithAnEncounterSuggestedByName_FillsTheCodeShownToTheStaff()
    {
        var s = Scenario();
        var patient = NoCode(s, "Đỗ Văn Gợi Ý (giả lập)", 1995);
        // Nguồn bản trước quyết định 127 chỉ có mã trong phần người bệnh của lượt gợi ý theo họ tên.
        s.Ctx.EncounterSource.AddByName("TN-0800", At(Today, 10, 0), "BN000800", "DO VAN GOI Y (GIA LAP)", 1995, "Phòng khám 8");

        await Completed(s, patient, "TN-0800");

        Assert.Equal("BN000800", patient.PatientCode);
        Assert.Contains("\"trigger\":\"complete\"", Assert.Single(Filled(s)).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Complete_KeepsAnExistingCode_AndFillsNeitherACodeOfAnotherRecordNorOneHisDoesNotReturn()
    {
        var s = Scenario();
        // Hồ sơ còn giữ mã cũ, HIS đã cấp mã mới: lượt chỉ ra khi tra theo CCCD (quyết định 125). Giữ mã trong hồ sơ.
        var oldCode = NoCode(s, "Võ Văn Mã Cũ (giả lập)", 1985, "036085000900", patientCode: "BN000900");
        s.Ctx.EncounterSource.Add("036085000900", "TN-0900", At(Today, 9, 50), hisPatientCode: "BN000901");
        // Mã trên HIS của lượt đã thuộc hồ sơ BN000125 của kịch bản (hai hồ sơ cho một người).
        var duplicate = NoCode(s, "Phạm Văn Trùng (giả lập)", 1988, "036088000126");
        s.Ctx.EncounterSource.Add("036088000126", "TN-0125", At(Today, 8, 0), hisPatientCode: "BN000125");
        // API thông tin người bệnh bản cũ: tra theo CCCD không có mã.
        var withoutHisCode = NoCode(s, "Lý Văn Không Mã (giả lập)", 1979, "036079000300");
        s.Ctx.EncounterSource.Add("036079000300", "TN-0300", At(Today, 11, 0));

        await Completed(s, oldCode, "TN-0900");
        await Completed(s, duplicate, "TN-0125");
        await Completed(s, withoutHisCode, "TN-0300");

        Assert.Equal(("BN000900", (string?)null, (string?)null), (oldCode.PatientCode, duplicate.PatientCode, withoutHisCode.PatientCode));
        Assert.Equal("BN000125", s.Patient.PatientCode);
        Assert.Empty(Filled(s));
        Assert.Equal(3, s.Ctx.Store.ConsentForms.Count(f => f.Status == ConsentFormStatus.Completed));
    }

    [Fact]
    public async Task ConfirmBundle_FillsTheCodeWithTheFirstFormItCompletes_AndOnlyOnce()
    {
        var s = Scenario();
        var patient = NoCode(s, "Trịnh Văn Bộ Phiếu (giả lập)", 1991, "036091000555");
        s.Ctx.EncounterSource.Add("036091000555", "TN-0555", At(Today, 7, 45), hisPatientCode: "BN000555");
        var bm02Template = s.AddHospitalTemplate("QT-KNGT-BM02");
        var tuvanTemplate = s.AddHospitalTemplate("TUVAN-CONGTT", ConsentScenario.WithConsultantStep);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var bundle = (await s.Service.CreateBundleAsync(new(patient.Id, [bm02Template.Id, tuvanTemplate.Id], null), Ct)).Value;
        var bm02 = bundle.Forms.Single(f => f.TemplateId == bm02Template.Id).Id;
        var tuvan = bundle.Forms.Single(f => f.TemplateId == tuvanTemplate.Id).Id;
        Assert.True((await s.Service.UpdateAsync(
            bm02,
            new(new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "GD4790000000555" }, ConsentSignerKind.Patient, null),
            Ct)).IsSuccess);
        Assert.True((await s.Service.UpdateAsync(tuvan, new([], ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        foreach (var form in bundle.Forms)
        {
            Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        }

        Assert.True((await s.Signing.StartBundleSigningAsync(bundle.BundleId, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        var signed = await s.Signing.SignBundleAsPatientAsync(
            new(SignaturePng, Statement, new Dictionary<Guid, ConsentDecision> { [tuvan] = ConsentDecision.Agreed }), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);

        var receptionist = await s.Signing.ConfirmBundleAsync(bundle.BundleId, new(SignaturePng, EncounterNo: "TN-0555", EncounterDate: Today), Ct);
        var codeAfterFirst = patient.PatientCode;
        s.LogInAs(s.Kkb, SystemRoles.Nurse);
        var nurse = await s.Signing.ConfirmBundleAsync(bundle.BundleId, new(SignaturePng, EncounterNo: "TN-0555", EncounterDate: Today), Ct);

        Assert.True(receptionist.IsSuccess, receptionist.Error?.Message);
        Assert.True(nurse.IsSuccess, nurse.Error?.Message);
        Assert.All(s.Ctx.Store.ConsentForms.Where(f => f.PatientId == patient.Id), f => Assert.Equal(ConsentFormStatus.Completed, f.Status));
        Assert.Equal(("BN000555", "BN000555"), (codeAfterFirst, patient.PatientCode));
        Assert.Single(Filled(s));
    }

    [Fact]
    public async Task PdfExport_AFormLinkedBeforeTheUpdate_GetsTheCodeOfItsEncounterFromHis_AndBecomesExportable()
    {
        var s = Scenario();
        var patient = NoCode(s, "Hoàng Văn Chưa Mã (giả lập)", 1990, "036090000127");
        // Lúc hoàn tất, API thông tin người bệnh còn bản cũ: tra theo CCCD không có mã, hồ sơ vẫn chưa có mã.
        s.Ctx.EncounterSource.Add("036090000127", "TN-0127", At(Today, 9, 15));
        var formId = await Completed(s, patient, "TN-0127");
        Assert.Null(patient.PatientCode);
        // Sau khi cập nhật API: tra theo CCCD trả mã người bệnh của từng lượt, kể cả lượt của mã khác cùng CCCD.
        s.Ctx.EncounterSource.ByPatientKey["036090000127"] =
        [
            new("TN-0126", At(Today, 7, 0), null, null, PatientCode: "BN000126"),
            new("TN-0127", At(Today, 9, 15), null, null, PatientCode: "BN000127"),
        ];
        s.Ctx.EncounterSource.Calls.Clear();
        LogInAsExporter(s);
        var service = s.Ctx.CreatePdfExportService();

        var before = Assert.Single((await service.ListAsync(new(), Ct)).Value.Items);
        var saves = s.Ctx.Store.SaveCount;
        var filled = await service.FillPatientCodesAsync(new([formId]), Ct);
        var after = Assert.Single((await service.ListAsync(new(), Ct)).Value.Items);

        Assert.Equal(((string?)null, MissingCode, true), (before.FileName, before.Problem, before.CanFillPatientCode));
        Assert.True(filled.IsSuccess, filled.Error?.Message);
        Assert.Equal((1, false), (filled.Value.Updated, filled.Value.HisUnavailable));
        Assert.Equal(saves + 1, s.Ctx.Store.SaveCount);
        Assert.Empty(filled.Value.Problems);
        Assert.Equal(("TN-0127-BN000127.pdf", "BN000127", false), (after.FileName, after.PatientCode, after.CanFillPatientCode));
        // Một lần tra theo CCCD cho đúng ngày tiếp nhận của lượt đã gắn; thấy rồi thì không tra theo họ tên.
        Assert.Equal(((string?)null, "036090000127", Today, Today), Assert.Single(s.Ctx.EncounterSource.Calls));
        Assert.Empty(s.Ctx.EncounterSource.NameCalls);
        Assert.Equal("{\"patientCode\":\"BN000127\",\"encounter\":\"TN-0127\",\"trigger\":\"pdfExport\"}", Assert.Single(Filled(s)).Details);
    }

    [Fact]
    public async Task PdfExport_WhenTheCitizenIdDoesNotFindTheEncounter_TheNameAndBirthYearSearchGivesItsCode()
    {
        var s = Scenario();
        // Lượt gắn từ gợi ý theo họ tên (quyết định 126) khi HIS chưa trả mã: một hồ sơ có CCCD (HIS không biết CCCD này), một hồ
        // sơ không có giấy tờ.
        var withCitizenId = NoCode(s, "Bùi Văn Gợi Ý (giả lập)", 1993, "036093000444");
        var withoutKeys = NoCode(s, "Cao Văn Không Giấy (giả lập)", 1970);
        s.Ctx.EncounterSource.AddByName("TN-0444", At(Today, 8, 30), null, "BUI VAN GOI Y (GIA LAP)", 1993);
        s.Ctx.EncounterSource.AddByName("TN-0445", At(Today, 9, 30), null, "CAO VAN KHONG GIAY (GIA LAP)", 1970);
        var first = await Completed(s, withCitizenId, "TN-0444");
        var second = await Completed(s, withoutKeys, "TN-0445");
        Assert.All([withCitizenId, withoutKeys], p => Assert.Null(p.PatientCode));
        s.Ctx.EncounterSource.ByName.Clear();
        s.Ctx.EncounterSource.AddByName("TN-0444", At(Today, 8, 30), "BN000444", "BUI VAN GOI Y (GIA LAP)", 1993);
        s.Ctx.EncounterSource.AddByName("TN-0445", At(Today, 9, 30), "BN000445", "CAO VAN KHONG GIAY (GIA LAP)", 1970);
        s.Ctx.EncounterSource.Calls.Clear();
        s.Ctx.EncounterSource.NameCalls.Clear();
        LogInAsExporter(s);

        var filled = await s.Ctx.CreatePdfExportService().FillPatientCodesAsync(new([first, second]), Ct);

        Assert.Equal(2, filled.Value.Updated);
        Assert.Equal(("BN000444", "BN000445"), (withCitizenId.PatientCode, withoutKeys.PatientCode));
        Assert.Equal(((string?)null, "036093000444", Today, Today), Assert.Single(s.Ctx.EncounterSource.Calls));
        Assert.Equal(
            [("Bùi Văn Gợi Ý (giả lập)", 1993, Today, Today), ("Cao Văn Không Giấy (giả lập)", 1970, Today, Today)],
            s.Ctx.EncounterSource.NameCalls);
    }

    [Fact]
    public async Task PdfExport_SaysWhyACodeCannotBeFilled_AndLeavesTheRecordsAsTheyAre()
    {
        var s = Scenario();
        var gone = NoCode(s, "Đinh Văn Không Thấy (giả lập)", 1981, "036081000101");
        var twoCodes = NoCode(s, "Lâm Văn Hai Mã (giả lập)", 1982, "036082000102");
        var taken = NoCode(s, "Phạm Văn Trùng (giả lập)", 1988, "036088000126");
        s.Ctx.EncounterSource.Add("036081000101", "TN-0101", At(Today, 7, 10));
        s.Ctx.EncounterSource.Add("036082000102", "TN-0102", At(Today, 7, 20));
        s.Ctx.EncounterSource.Add("036082000102", "TN-0103", At(Today, 7, 30));
        s.Ctx.EncounterSource.Add("036088000126", "TN-0125", At(Today, 7, 40));
        var goneForm = await Completed(s, gone, "TN-0101");
        var twoCodesForms = new[] { await Completed(s, twoCodes, "TN-0102"), await Completed(s, twoCodes, "TN-0103") };
        var takenForm = await Completed(s, taken, "TN-0125");
        // HIS không còn lượt TN-0101; hai lượt của cùng hồ sơ mang hai mã khác nhau; mã của TN-0125 đã thuộc hồ sơ BN000125.
        s.Ctx.EncounterSource.ByPatientKey["036081000101"] = [];
        s.Ctx.EncounterSource.ByPatientKey["036082000102"] =
        [
            new("TN-0102", At(Today, 7, 20), null, null, PatientCode: "BN000102"),
            new("TN-0103", At(Today, 7, 30), null, null, PatientCode: "BN000103"),
        ];
        s.Ctx.EncounterSource.ByPatientKey["036088000126"] = [new("TN-0125", At(Today, 7, 40), null, null, PatientCode: "BN000125")];
        LogInAsExporter(s);

        var filled = (await s.Ctx.CreatePdfExportService().FillPatientCodesAsync(new([goneForm, .. twoCodesForms, takenForm]), Ct)).Value;

        Assert.Equal((0, false), (filled.Updated, filled.HisUnavailable));
        var problems = filled.Problems.ToDictionary(p => p.FormId, p => p.Problem);
        Assert.Equal([goneForm, .. twoCodesForms, takenForm], problems.Keys);
        Assert.Contains("HIS không trả mã người bệnh của lượt tiếp nhận đã gắn", problems[goneForm], StringComparison.Ordinal);
        Assert.All(twoCodesForms, f => Assert.Contains("mang mã người bệnh khác nhau trên HIS", problems[f], StringComparison.Ordinal));
        Assert.Contains("đã thuộc một hồ sơ khác", problems[takenForm], StringComparison.Ordinal);
        Assert.All([gone, twoCodes, taken], p => Assert.Null(p.PatientCode));
        Assert.Empty(Filled(s));
    }

    [Fact]
    public async Task PdfExport_TakesOnlyTheEncounterOfTheLinkedDay_WhenItsNumberIsUsedAgainOnAnotherDay()
    {
        var s = Scenario();
        var yesterday = Today.AddDays(-1);
        var patient = NoCode(s, "Trịnh Văn Hai Ngày (giả lập)", 1979, "036079000301");
        // Số tiếp nhận đánh lại mỗi ngày: hôm qua và hôm nay đều có lượt TN-0001, mỗi lượt gắn một phiếu.
        s.Ctx.EncounterSource.Add("036079000301", "TN-0001", At(yesterday, 8, 0));
        s.Ctx.EncounterSource.Add("036079000301", "TN-0001", At(Today, 8, 0));
        var forms = new[] { await Completed(s, patient, "TN-0001", yesterday), await Completed(s, patient, "TN-0001") };
        Assert.Null(patient.PatientCode);
        // Sau khi cập nhật API: tra theo CCCD chỉ còn thấy lượt hôm nay; lượt hôm qua (hồ sơ HIS trùng, không có CCCD) tìm được theo
        // họ tên và mang mã khác. Lượt hôm nay không được nhận thay cho lượt hôm qua.
        s.Ctx.EncounterSource.ByPatientKey["036079000301"] = [new("TN-0001", At(Today, 8, 0), null, null, PatientCode: "BN000301")];
        s.Ctx.EncounterSource.AddByName("TN-0001", At(yesterday, 8, 0), "BN000302", "TRINH VAN HAI NGAY (GIA LAP)", 1979);
        s.Ctx.EncounterSource.Calls.Clear();
        LogInAsExporter(s);

        var filled = (await s.Ctx.CreatePdfExportService().FillPatientCodesAsync(new([.. forms]), Ct)).Value;

        Assert.Equal((0, false), (filled.Updated, filled.HisUnavailable));
        Assert.Equal(forms, filled.Problems.Select(p => p.FormId));
        Assert.All(filled.Problems, p => Assert.Contains("mang mã người bệnh khác nhau trên HIS", p.Problem, StringComparison.Ordinal));
        Assert.Null(patient.PatientCode);
        Assert.Equal(
            [((string?)null, "036079000301", yesterday, yesterday), (null, "036079000301", Today, Today)], s.Ctx.EncounterSource.Calls);
        Assert.Equal([("Trịnh Văn Hai Ngày (giả lập)", 1979, yesterday, yesterday)], s.Ctx.EncounterSource.NameCalls);
        Assert.Empty(Filled(s));
    }

    [Fact]
    public async Task PdfExport_AnEncounterFoundByName_GivesItsCodeOnlyWhenTheHisPatientHasTheNameAndBirthYearOfTheRecord()
    {
        var s = Scenario();
        // Hai hồ sơ không có giấy tờ, gắn lượt từ gợi ý theo họ tên (quyết định 126) khi HIS chưa trả mã.
        var renamed = NoCode(s, "Ngô Văn Đổi Tên (giả lập)", 1985);
        var otherYear = NoCode(s, "Vũ Văn Khác Năm (giả lập)", 1986);
        s.Ctx.EncounterSource.AddByName("TN-0501", At(Today, 8, 10), null, "NGO VAN DOI TEN (GIA LAP)", 1985);
        s.Ctx.EncounterSource.AddByName("TN-0502", At(Today, 8, 20), null, "VU VAN KHAC NAM (GIA LAP)", 1986);
        var forms = new[] { await Completed(s, renamed, "TN-0501"), await Completed(s, otherYear, "TN-0502") };
        // Sau đó người bệnh trên HIS của hai lượt không còn đúng họ tên, năm sinh của hồ sơ; nguồn trả về mà không tự lọc.
        s.Ctx.EncounterSource.ByName.Clear();
        s.Ctx.EncounterSource.AddByName("TN-0501", At(Today, 8, 10), "BN000501", "NGO VAN KHAC (GIA LAP)", 1985);
        s.Ctx.EncounterSource.AddByName("TN-0502", At(Today, 8, 20), "BN000502", "VU VAN KHAC NAM (GIA LAP)", 1966);
        LogInAsExporter(s);

        var filled = (await s.Ctx.CreatePdfExportService().FillPatientCodesAsync(new([.. forms]), Ct)).Value;

        Assert.Equal((0, false), (filled.Updated, filled.HisUnavailable));
        Assert.Equal(forms, filled.Problems.Select(p => p.FormId));
        Assert.All(
            filled.Problems,
            p => Assert.Contains("HIS không trả mã người bệnh của lượt tiếp nhận đã gắn", p.Problem, StringComparison.Ordinal));
        Assert.All([renamed, otherYear], p => Assert.Null(p.PatientCode));
        Assert.Empty(Filled(s));
    }

    [Fact]
    public async Task PdfExport_WhenHisDoesNotAnswer_StopsAndReportsTheRemainingForms()
    {
        var s = Scenario();
        var first = NoCode(s, "Mai Văn Thứ Nhất (giả lập)", 1983, "036083000201");
        var second = NoCode(s, "Mai Văn Thứ Hai (giả lập)", 1984, "036084000202");
        s.Ctx.EncounterSource.Add("036083000201", "TN-0201", At(Today, 7, 0));
        s.Ctx.EncounterSource.Add("036084000202", "TN-0202", At(Today, 8, 0));
        var forms = new[] { await Completed(s, first, "TN-0201"), await Completed(s, second, "TN-0202") };
        s.Ctx.EncounterSource.UnavailableKeys.Add("036083000201");
        s.Ctx.EncounterSource.Calls.Clear();
        LogInAsExporter(s);

        var filled = (await s.Ctx.CreatePdfExportService().FillPatientCodesAsync(new(forms), Ct)).Value;

        Assert.Equal((0, true), (filled.Updated, filled.HisUnavailable));
        Assert.Equal(forms, filled.Problems.Select(p => p.FormId));
        Assert.All(filled.Problems, p => Assert.Contains("HIS không phản hồi", p.Problem, StringComparison.Ordinal));
        // Người bệnh thứ hai không được tra nữa.
        Assert.Equal(((string?)null, "036083000201", Today, Today), Assert.Single(s.Ctx.EncounterSource.Calls));
        Assert.Empty(s.Ctx.EncounterSource.NameCalls);
    }

    [Fact]
    public async Task PdfExport_AFormCompletedWithoutAnEncounter_IsNotLookedUp()
    {
        // Đã kết nối API thông tin người bệnh nhưng quản trị chưa bật gắn lượt tiếp nhận: phiếu hoàn tất không có lượt.
        var s = ConsentScenario.Create();
        s.Ctx.EncounterSource.IsEnabled = true;
        var patient = NoCode(s, "Lý Văn Chưa Gắn (giả lập)", 1992, "036092000333");
        var formId = await PatientSigned(s, patient);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng), Ct);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        LogInAsExporter(s);
        var service = s.Ctx.CreatePdfExportService();

        var unlinked = Assert.Single((await service.ListAsync(new(), Ct)).Value.Items);
        var filled = (await service.FillPatientCodesAsync(new([formId]), Ct)).Value;

        Assert.Equal(((string?)null, false), (unlinked.FileName, unlinked.CanFillPatientCode));
        Assert.Equal((0, 0, false), (filled.Updated, filled.Problems.Count, filled.HisUnavailable));
        Assert.Empty(s.Ctx.EncounterSource.Calls);
        Assert.Null(patient.PatientCode);
    }

    [Fact]
    public async Task PdfExport_OnlyLooksUpLinkedFormsInScope_AndOnlyWhenTheRuleNeedsTheCodeAndHisIsConnected()
    {
        var s = Scenario();
        var patient = NoCode(s, "Hoàng Văn Chưa Mã (giả lập)", 1990, "036090000127");
        s.Ctx.EncounterSource.Add("036090000127", "TN-0127", At(Today, 9, 15));
        var formId = await Completed(s, patient, "TN-0127");
        s.Ctx.EncounterSource.ByPatientKey["036090000127"] = [new("TN-0127", At(Today, 9, 15), null, null, PatientCode: "BN000127")];
        s.Ctx.EncounterSource.Calls.Clear();

        // Người xuất của khoa khác: phiếu ngoài phạm vi bị bỏ qua, không tra HIS.
        s.LogIn(s.Noi, [Permissions.ExportsRun]);
        var outOfScope = (await s.Ctx.CreatePdfExportService().FillPatientCodesAsync(new([formId]), Ct)).Value;
        LogInAsExporter(s);
        var service = s.Ctx.CreatePdfExportService();
        var none = await service.FillPatientCodesAsync(new(null), Ct);
        var tooMany = await service.FillPatientCodesAsync(
            new([.. Enumerable.Range(0, PdfExportService.MaxPatientCodeForms + 1).Select(_ => Guid.NewGuid())]), Ct);
        // Quy tắc không dùng mã y tế: phiếu xuất được, không cần lấy mã.
        Assert.True((await service.UpdateRuleAsync(new("{SoTiepNhan}-{SoPhieu}"), Ct)).IsSuccess);
        var withoutCode = Assert.Single((await service.ListAsync(new(), Ct)).Value.Items);
        Assert.True((await service.UpdateRuleAsync(new(PdfFileNameRule.Default), Ct)).IsSuccess);
        // Chưa kết nối API thông tin người bệnh.
        s.Ctx.EncounterSource.IsEnabled = false;
        var notConnected = Assert.Single((await service.ListAsync(new(), Ct)).Value.Items);
        var disabled = await service.FillPatientCodesAsync(new([formId]), Ct);

        Assert.Equal((0, false), (outOfScope.Updated, outOfScope.HisUnavailable));
        Assert.Empty(outOfScope.Problems);
        Assert.Empty(s.Ctx.EncounterSource.Calls);
        Assert.All([none, tooMany], r => Assert.True(r.Error!.FieldErrors!.ContainsKey("formIds")));
        Assert.Equal((false, (string?)null), (withoutCode.CanFillPatientCode, withoutCode.Problem));
        Assert.Equal((false, MissingCode), (notConnected.CanFillPatientCode, notConnected.Problem));
        Assert.Equal((ErrorType.BusinessRule, "pdf_export.his_disabled"), (disabled.Error!.Type, disabled.Error.Code));
        Assert.Null(patient.PatientCode);
    }
}
