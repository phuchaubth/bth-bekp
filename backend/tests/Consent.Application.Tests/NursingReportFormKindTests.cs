using Consent.Application.NursingReports;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.NursingReports;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Mẫu báo cáo điều dưỡng riêng của khoa Khám bệnh và khoa Điều trị ban ngày (quyết định 131); các khoa khác giữ mẫu Lâm sàng.
/// Dữ liệu giả lập.
/// </summary>
public sealed class NursingReportFormKindTests
{
    /// <summary>Ngày hiện tại theo giờ Việt Nam của đồng hồ giả lập (08:00 UTC ngày 11/11/2026).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private readonly AppTestContext _ctx = new();
    private readonly Department _clinic;
    private readonly Department _dayCare;
    private readonly Department _wardA;
    private readonly Department _wardB;
    private readonly Department _wardC;
    private readonly User _clinicNurse;
    private readonly User _dayNurse;
    private readonly User _wardNurse;
    private readonly User _office;

    public NursingReportFormKindTests()
    {
        _clinic = _ctx.AddDepartment("KKB", "Khoa Khám bệnh (giả lập)");
        _dayCare = _ctx.AddDepartment("DTBN", "Khoa Điều trị ban ngày (giả lập)");
        _wardA = _ctx.AddDepartment("KA", "Khoa A (giả lập)");
        _wardB = _ctx.AddDepartment("KBE", "Khoa B (giả lập)");
        _wardB.SetShortName("B (giả lập)");
        _wardC = _ctx.AddDepartment("KC", "Khoa C (giả lập)");
        _clinicNurse = _ctx.AddUser("dieuduong.kkb", SystemRoles.Nurse, departmentId: _clinic.Id);
        _dayNurse = _ctx.AddUser("dieuduong.dtbn", SystemRoles.Nurse, departmentId: _dayCare.Id);
        _wardNurse = _ctx.AddUser("dieuduong.ka", SystemRoles.Nurse, departmentId: _wardA.Id);
        _office = _ctx.AddUser("phong.dieuduong", SystemRoles.NursingOffice);

        // Khoa B xếp trước khoa A trên bảng tổng hợp; khoa C không có trong bảng của mẫu Khám bệnh.
        var now = _ctx.Clock.UtcNow;
        _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(_clinic.Id, 0, now, 1, NursingReportFormKind.Outpatient));
        _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(_dayCare.Id, 10, now, 2, NursingReportFormKind.DayTreatment));
        _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(_wardB.Id, 20, now, 3, listedInOutpatientTables: true));
        _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(_wardA.Id, 30, now, 4, listedInOutpatientTables: true));
        _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(_wardC.Id, 40, now, 5));
        ActAs(_clinicNurse, Permissions.NursingReportsSubmit);
    }

    private NursingReportDepartment Config(Department department) =>
        _ctx.Store.NursingDepartments.Single(d => d.DepartmentId == department.Id);

    private static Dictionary<string, string?> AllOk(NursingReportFormKind kind) =>
        NursingReportForms.For(kind).Checks.ToDictionary(c => c.Key, _ => (string?)NursingReportForm.CheckOk);

    private static SaveNursingReportRequest Save(
        Department department,
        Dictionary<string, int?>? values = null,
        Dictionary<string, string?>? checks = null,
        bool submit = false,
        NursingReportFormKind? kind = null,
        IReadOnlyList<SaveNursingReportWard>? wards = null,
        DateOnly? date = null) =>
        new(department.Id, date ?? Today, values, checks, null, submit, kind, wards);

    private void ActAs(User user, params string[] permissions)
    {
        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.UserName = user.UserName;
        _ctx.CurrentUser.DepartmentId = user.DepartmentId;
        _ctx.CurrentUser.AdditionalDepartmentIds.Clear();
        _ctx.CurrentUser.AdditionalDepartmentIds.AddRange(user.AdditionalDepartmentIds);
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in permissions)
        {
            _ctx.CurrentUser.Permissions.Add(permission);
        }
    }

    private async Task<NursingReportDto> OkAsync(SaveNursingReportRequest request)
    {
        var result = await _ctx.CreateNursingReportService().SaveAsync(request, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private async Task<Error> FailAsync(SaveNursingReportRequest request)
    {
        var result = await _ctx.CreateNursingReportService().SaveAsync(request, CancellationToken.None);
        Assert.False(result.IsSuccess);
        return result.Error!;
    }

    private async Task<NursingReportDto> GetAsync(Department department, DateOnly? date = null) =>
        (await _ctx.CreateNursingReportService().GetAsync(department.Id, date ?? Today, CancellationToken.None)).Value;

    private void AddSubmitted(Department department, DateOnly date, NursingReportFigures figures, User by)
    {
        var report = NursingDailyReport.Create(department.Id, date, figures.ToJson(), null, by.Id, _ctx.Clock.UtcNow);
        report.Submit(by.Id, _ctx.Clock.UtcNow);
        _ctx.Store.NursingReports.Add(report);
    }

    private static NursingReportFigures Figures(
        NursingReportFormKind kind, Dictionary<string, int> values, Dictionary<string, string>? checks = null) =>
        new(values, checks ?? new Dictionary<string, string>(StringComparer.Ordinal)) { Kind = kind };

    [Fact]
    public void ClinicalForm_IsUnchanged_AndTheOtherFormsNeverAddToIt()
    {
        var clinical = NursingReportForms.Clinical;

        Assert.Same(NursingReportForm.Sections, clinical.Sections);
        Assert.Same(NursingReportForm.Checks, clinical.Checks);
        Assert.Equal(NursingReportForm.ValueKeys.Order(StringComparer.Ordinal), clinical.ValueKeys.Order(StringComparer.Ordinal));
        Assert.Equal(NursingReportForm.CarryOverKeys, clinical.CarryOverKeys);
        Assert.Equal(NursingReportForm.FormulaItems, clinical.FormulaItems);
        Assert.Empty(clinical.SumItems);
        Assert.Empty(clinical.WardTables);
        Assert.All(clinical.Items, i => Assert.Null(i.SumOf));
        Assert.All(clinical.Sections, s => Assert.Null(s.WardTables));
        Assert.Equal("Khoa Lâm sàng", clinical.Category);
        Assert.Equal(NursingReportFormKind.Clinical, clinical.Dto.Kind);
        Assert.Equal(NursingReportFormKind.Clinical, NursingReportService.Form.Kind);
        Assert.Same(clinical.Dto, NursingReportService.FormFor(NursingReportFormKind.Clinical));
        // Nhãn mẫu Lâm sàng giữ nguyên; các dòng mới của hai mẫu riêng không có ở mẫu này.
        Assert.Equal("NB còn sau 16h00", clinical.LabelOf("after16h"));
        Assert.Equal("NB còn sau 16h00 (TT)", clinical.LabelOf("after16hTt"));
        Assert.Equal("NB còn sau 16h00 (TM)", clinical.LabelOf("after16hTm"));
        Assert.Equal("NB truyền hóa chất", clinical.LabelOf("chemicalInfusion"));
        Assert.All(
            (string[])["after16hHtl", "after16hPhlebotomy", "visits", "after1530"],
            key => Assert.DoesNotContain(key, clinical.ValueKeys));
        // Loại không biết (bản sau thêm loại, dữ liệu hỏng) đọc như mẫu Lâm sàng.
        Assert.Same(clinical, NursingReportForms.For((NursingReportFormKind)99));
        Assert.Equal([NursingReportFormKind.Clinical, NursingReportFormKind.Outpatient, NursingReportFormKind.DayTreatment, NursingReportFormKind.Procedure], NursingReportForms.All.Select(d => d.Kind));
        // Phần tick của mọi mẫu vẫn là 8 dòng của mẫu Lâm sàng, đúng thứ tự (mục E bảng tổng hợp, dashboard).
        Assert.Equal(NursingReportForm.Checks, NursingReportForms.AllChecks);
    }

    /// <summary>Mẫu Thủ thuật (quyết định 168): mục II, III chỉ có các dòng đánh dấu trên bản giấy, dùng chung khóa và nhãn mẫu Lâm sàng.</summary>
    [Fact]
    public void ProcedureForm_HasOnlyTheMarkedRows_AndIsReadBackFromSavedReports()
    {
        var form = NursingReportForms.Procedure;
        var clinical = NursingReportForms.Clinical;

        Assert.Same(form, NursingReportForms.For(NursingReportFormKind.Procedure));
        Assert.Equal(["I. NHÂN SỰ", "II. NHÂN VIÊN TRONG NGÀY", "III. TÌNH HÌNH NGƯỜI BỆNH"], form.Sections.Select(s => s.Title));
        Assert.Equal([4, 6, 17], form.Sections.Select(s => s.Items.Count));
        Assert.Equal(
            ["Hành chánh", "Nghỉ phép, bù", "Ốm", "Hậu sản", "Đi học", "Công tác"],
            form.Sections[1].Items.Select(i => i.Label));
        Assert.Equal(
            [
                "NB thở oxy (Nhánh, Mask)", "NB theo dõi bằng monitor", "NB chiết tách BC", "NB chiết tách TBG", "NB chiết tách TB Lympho",
                "Tủy xương", "Sinh thiết tủy", "Sinh thiết hạch", "Sinh thiết da", "DNT", "Đặt sonde Hickman", "Đặt sonde BTDD", "Rút sonde",
                "Gây mê", "Đặt catheter tĩnh mạch cảnh ngoài (CVP)", "Chọc dịch màng bụng", "Chọc dò dịch màng phổi",
            ],
            form.Sections[2].Items.Select(i => i.Label));
        Assert.All(form.Items, i => Assert.Same(clinical.Items.Single(c => c.Key == i.Key), i));
        Assert.All(NursingReportForm.ProcedureLines, l => Assert.Contains(l.Key, form.ValueKeys));
        Assert.Empty(form.WardTables);
        Assert.Empty(form.FormulaItems);
        Assert.Equal(
            ["Vấn đề chuyên môn", "Tình hình cung cấp thuốc", "Tình hình viện phí", "Phản ánh, phê bình của NB", "An ninh trật tự", "Cơ sở vật chất"],
            form.Checks.Select(c => c.Label));

        var json = new NursingReportFigures(new Dictionary<string, int> { ["boneMarrow"] = 9 }, new Dictionary<string, string>())
        {
            Kind = NursingReportFormKind.Procedure,
        }.ToJson();
        Assert.Contains("\"kind\":\"Procedure\"", json, StringComparison.Ordinal);
        Assert.Same(form, NursingReportFigures.Parse(json).Definition);
    }

    [Fact]
    public void DayTreatmentForm_IsTheClinicalForm_WithTheTotalAfter16hSplitInFour()
    {
        var form = NursingReportForms.DayTreatment;
        var clinical = NursingReportForms.Clinical;

        Assert.Equal(NursingReportFormKind.DayTreatment, form.Dto.Kind);
        Assert.Equal("Khoa Lâm sàng", form.Category);
        Assert.Equal(clinical.Sections.Select(s => s.Title), form.Sections.Select(s => s.Title));
        Assert.Equal([4, 8, 37, 0, 4, 13], form.Sections.Select(s => s.Items.Count));
        Assert.Equal("adr", form.Sections[3].ValueKey);
        Assert.Same(NursingReportForm.Checks, form.Checks);
        Assert.Equal(67, form.ValueKeys.Count);

        // Mục III: như mẫu Lâm sàng, thêm hai dòng con ngay sau "(TM)".
        var expectedKeys = clinical.Sections[2].Items.Select(i => i.Key).ToList();
        expectedKeys.InsertRange(expectedKeys.IndexOf("after16hTm") + 1, ["after16hHtl", "after16hPhlebotomy"]);
        Assert.Equal(expectedKeys, form.Sections[2].Items.Select(i => i.Key));
        Assert.Equal(
            ["NB còn sau 16h00:", "1/ NB còn sau 16h00 (TT)", "2/ NB còn sau 16h00 (TM)", "3/ NB còn sau 16h00 (HTL)", "4/ NB còn sau 16h00 (Rút máu)"],
            form.Sections[2].Items.SkipWhile(i => i.Key != "after16h").Take(5).Select(i => i.Label));
        var total = Assert.Single(form.SumItems);
        Assert.Equal("after16h", total.Key);
        Assert.Equal(["after16hTt", "after16hTm", "after16hHtl", "after16hPhlebotomy"], total.SumOf);
        Assert.Null(total.Formula);
        Assert.Equal("NB tiêm truyền hóa chất", form.LabelOf("chemicalInfusion"));

        // Mọi dòng khác giữ nguyên nhãn, công thức, phiên bản và điền sẵn của mẫu Lâm sàng.
        string[] changed = ["after16h", "after16hTt", "after16hTm", "after16hHtl", "after16hPhlebotomy", "chemicalInfusion"];
        Assert.Equal(
            clinical.Items.Where(i => !changed.Contains(i.Key)),
            form.Items.Where(i => !changed.Contains(i.Key)));
        Assert.Equal(clinical.FormulaItems, form.FormulaItems);
        Assert.Equal(clinical.CarryOverKeys, form.CarryOverKeys);
        Assert.Equal(4, form.Since("privateRoomPatients"));
        Assert.Empty(form.WardTables);
    }

    [Fact]
    public void OutpatientForm_FollowsItsPaperForm()
    {
        var form = NursingReportForms.Outpatient;

        Assert.Equal(NursingReportFormKind.Outpatient, form.Dto.Kind);
        Assert.Equal("Khoa Khám bệnh", form.Category);
        Assert.Equal("BÁO CÁO CÔNG TÁC ĐIỀU DƯỠNG", form.Dto.Title);
        // Không có mục IV (ADR) và mục VI (số lượng NB nội trú); số mục nhảy từ III sang V như bản giấy.
        Assert.Equal(
            ["I. NHÂN SỰ", "II. NHÂN VIÊN TRONG NGÀY", "III. TÌNH HÌNH NGƯỜI BỆNH", "V. SỐ CA ĐI NGOẠI VIỆN"],
            form.Sections.Select(s => s.Title));
        Assert.All(form.Sections, s => Assert.Null(s.ValueKey));
        Assert.Equal(["nurses", "technicians", "medicalSecretaries", "orderlies"], form.Sections[0].Items.Select(i => i.Key));
        Assert.Equal(
            ["administrative", "leave", "sick", "maternity", "training", "businessTrip"],
            form.Sections[1].Items.Select(i => i.Key));
        Assert.Equal(
            [
                ("transfusedToday", "NB truyền CP máu (Trong ngày)"),
                ("bloodProductsToday", "Số CP máu (Trong ngày)"),
                ("visits", "TSNB đến khám"),
                ("phlebotomy", "Rút máu đa hồng cầu"),
                ("injections", "Số NB tiêm thuốc"),
                ("after1530", "NB còn sau 15h30"),
                ("chemicalInfusion", "NB truyền hóa chất"),
            ],
            form.Sections[2].Items.Select(i => (i.Key, i.Label)));
        Assert.Equal(
            [("waiting", "Số lượng BN chờ nhập viện:"), ("noBed", "Số lượng người bệnh chưa có giường")],
            form.Sections[2].WardTables!.Select(t => (t.Key, t.Title)));
        Assert.Equal(form.Sections[2].WardTables, form.WardTables);
        Assert.All(form.Sections.Where(s => s != form.Sections[2]), s => Assert.Null(s.WardTables));
        Assert.Equal(["outsideExams", "consultations", "specialistExams", "transfers"], form.Sections[3].Items.Select(i => i.Key));
        Assert.Equal(21, form.ValueKeys.Count);
        // Tên bảng theo khoa không phải dòng số liệu.
        Assert.DoesNotContain("noBed", form.ValueKeys);
        Assert.DoesNotContain("waiting", form.ValueKeys);

        // Dòng dùng chung giữ khóa và nhãn của mẫu Lâm sàng.
        var clinical = NursingReportForms.Clinical.Items.ToDictionary(i => i.Key);
        Assert.All(
            form.Items.Where(i => i.Key is not ("visits" or "after1530")),
            i => Assert.Equal(clinical[i.Key], i));

        Assert.Equal(
            [
                ("professional", "Vấn đề chuyên môn"),
                ("patientFeedback", "Phản ánh, phê bình của NB"),
                ("security", "An ninh trật tự"),
                ("facilities", "Cơ sở vật chất"),
                ("speakers", "Tình hình loa"),
            ],
            form.Checks.Select(c => (c.Key, c.Label)));
        Assert.Empty(form.FormulaItems);
        Assert.Empty(form.SumItems);
        Assert.Equal(["nurses", "technicians", "medicalSecretaries", "orderlies"], form.CarryOverKeys);
    }

    [Fact]
    public void Figures_WriteTheFormAndWardRows_OnlyForTheOwnForms()
    {
        var wardId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        var otherId = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

        // Mẫu Lâm sàng ghi đúng như trước (không có "kind", "wards"), kể cả khi lỡ có dòng bảng theo khoa.
        Assert.Equal(
            """{"values":{"nurses":1},"checks":{"security":"issue"},"form":6}""",
            (Figures(NursingReportFormKind.Clinical, new() { ["nurses"] = 1 }, new() { ["security"] = "issue" }) with
            {
                Wards = [new(wardId, "KA", 1, 2)],
            }).ToJson());

        var dayTreatment = Figures(NursingReportFormKind.DayTreatment, new() { ["after16hHtl"] = 2, ["after16h"] = 5 });
        Assert.Equal("""{"values":{"after16h":5,"after16hHtl":2},"checks":{},"form":6,"kind":"DayTreatment"}""", dayTreatment.ToJson());

        var outpatient = Figures(NursingReportFormKind.Outpatient, new() { ["visits"] = 320 }, new() { ["speakers"] = "ok" }) with
        {
            Wards = [new(wardId, "B (giả lập)", 3, null), new(otherId, "KA", null, null), new(Guid.Empty, "KC", null, 0)],
        };
        var json = outpatient.ToJson();
        Assert.Equal(
            """{"values":{"visits":320},"checks":{"speakers":"ok"},"form":6,"kind":"Outpatient","wards":["""
            + """{"id":"0f8fad5b-d9cb-469f-a165-70867728950e","name":"B (gi\u1EA3 l\u1EADp)","waiting":3},"""
            + """{"id":"7c9e6679-7425-40de-944b-e07fc1f90ae7","name":"KA"},"""
            + """{"id":"00000000-0000-0000-0000-000000000000","name":"KC","noBed":0}]}""",
            json);

        var read = NursingReportFigures.Parse(json);
        Assert.Equal(NursingReportFormKind.Outpatient, read.Kind);
        Assert.Equal(outpatient.Values, read.Values);
        Assert.Equal(outpatient.Checks, read.Checks);
        Assert.Equal(outpatient.Wards, read.Wards);
        Assert.Equal(NursingReportFormKind.DayTreatment, NursingReportFigures.Parse(dayTreatment.ToJson()).Kind);
        Assert.Equal(dayTreatment.Values, NursingReportFigures.Parse(dayTreatment.ToJson()).Values);

        // Không ghi mẫu, ghi mẫu không biết hoặc sai kiểu: mẫu Lâm sàng; chỉ giữ dòng của mẫu đó.
        foreach (var kind in (string[])["", ",\"kind\":\"KhongCo\"", ",\"kind\":1", ",\"kind\":\"outpatient\""])
        {
            var clinical = NursingReportFigures.Parse(
                $$"""{"values":{"nurses":1,"visits":9,"after16hHtl":2},"checks":{"drugSupply":"ok"},"form":4{{kind}},"wards":[{"id":"{{wardId}}","name":"KA","waiting":1}]}""");
            Assert.Equal(NursingReportFormKind.Clinical, clinical.Kind);
            Assert.Equal(new Dictionary<string, int> { ["nurses"] = 1 }, clinical.Values);
            Assert.Equal(new Dictionary<string, string> { ["drugSupply"] = "ok" }, clinical.Checks);
            Assert.Empty(clinical.Wards);
        }

        // Mẫu Khám bệnh bỏ dòng và dòng tick chỉ mẫu Lâm sàng có; bỏ dòng bảng theo khoa hỏng (mã khoa sai, trùng, tên hoặc số sai kiểu).
        var broken = NursingReportFigures.Parse(
            $$"""
            {"values":{"visits":9,"careLevel1":4,"adr":1},"checks":{"drugSupply":"ok","security":"issue"},"form":4,"kind":"Outpatient","wards":[
              {"id":"{{wardId}}","name":"KA","waiting":1,"noBed":null},
              {"id":"{{wardId}}","name":"Trùng","waiting":9},
              {"id":"khong-phai-ma","name":"Sai mã"},
              {"id":"{{otherId}}","name":7},
              {"id":"{{Guid.Empty}}","name":"Sai số","noBed":"hai"},
              "khong-phai-dong", null]}
            """);
        Assert.Equal(new Dictionary<string, int> { ["visits"] = 9 }, broken.Values);
        Assert.Equal(new Dictionary<string, string> { ["security"] = "issue" }, broken.Checks);
        Assert.Equal([new NursingReportWardFigures(wardId, "KA", 1, null)], broken.Wards);
        Assert.Empty(NursingReportFigures.Parse("""{"values":{},"checks":{},"form":4,"kind":"Outpatient","wards":"khong"}""").Wards);
    }

    [Fact]
    public async Task NewReport_UsesTheDepartmentsForm_AndASavedReportKeepsItsOwn()
    {
        Assert.Equal(NursingReportFormKind.Outpatient, (await GetAsync(_clinic)).FormKind);
        ActAs(_dayNurse, Permissions.NursingReportsSubmit);
        Assert.Equal(NursingReportFormKind.DayTreatment, (await GetAsync(_dayCare)).FormKind);
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        Assert.Equal(NursingReportFormKind.Clinical, (await GetAsync(_wardA)).FormKind);
        // Khoa chưa có trong danh sách khoa báo cáo: mẫu Lâm sàng.
        var outside = _ctx.AddDepartment("KD", "Khoa D (giả lập)");
        ActAs(_office, Permissions.NursingReportsRead);
        var notListed = await GetAsync(outside);
        Assert.False(notListed.IsReportingDepartment);
        Assert.Equal(NursingReportFormKind.Clinical, notListed.FormKind);

        ActAs(_dayNurse, Permissions.NursingReportsSubmit);
        var draft = await OkAsync(Save(_dayCare, new() { ["after16hHtl"] = 2 }));
        Assert.Equal(NursingReportFormKind.DayTreatment, draft.FormKind);

        // Phòng Điều dưỡng đổi mẫu của khoa: báo cáo đã lập giữ mẫu cũ (xem, lưu, gửi), báo cáo lập sau dùng mẫu mới.
        Config(_dayCare).SetFormKind(NursingReportFormKind.Clinical, _ctx.Clock.UtcNow);

        var kept = await GetAsync(_dayCare);
        Assert.Equal(NursingReportFormKind.DayTreatment, kept.FormKind);
        Assert.Equal(2, kept.Values["after16hHtl"]);
        var sent = await OkAsync(Save(
            _dayCare,
            new() { ["after16hHtl"] = 3, ["previousDayPatients"] = 0 },
            AllOk(NursingReportFormKind.DayTreatment),
            submit: true,
            kind: NursingReportFormKind.DayTreatment));
        Assert.Equal(NursingReportFormKind.DayTreatment, sent.FormKind);
        Assert.Equal(3, sent.Values["after16h"]);
        Assert.Contains("\"kind\":\"DayTreatment\"", _ctx.Store.NursingReports.Single().FiguresJson, StringComparison.Ordinal);

        var yesterday = Today.AddDays(-1);
        Assert.Equal(NursingReportFormKind.Clinical, (await GetAsync(_dayCare, yesterday)).FormKind);
        var wrongLine = await FailAsync(Save(_dayCare, new() { ["after16hHtl"] = 1 }, date: yesterday));
        Assert.Equal(["values.after16hHtl"], wrongLine.FieldErrors!.Keys);
        var clinical = await OkAsync(Save(_dayCare, new() { ["after16hTt"] = 1 }, date: yesterday));
        Assert.Equal(NursingReportFormKind.Clinical, clinical.FormKind);
        Assert.DoesNotContain("kind", _ctx.Store.NursingReports.Single(r => r.ReportDate == yesterday).FiguresJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_RefusesAScreenShowingAnotherForm_WithAConflict()
    {
        // Màn hình còn hiện mẫu Lâm sàng sau khi Phòng Điều dưỡng đổi khoa sang mẫu Khám bệnh.
        var stale = await FailAsync(Save(_clinic, new() { ["nurses"] = 5 }, kind: NursingReportFormKind.Clinical));

        Assert.Equal(ErrorType.Conflict, stale.Type);
        Assert.Equal("nursing_reports.form_changed", stale.Code);
        Assert.Equal("Mẫu báo cáo của khoa vừa được đổi. Vui lòng tải lại trang rồi nhập lại.", stale.Message);
        Assert.Empty(_ctx.Store.NursingReports);

        // Đúng mẫu, hoặc không gửi mẫu (không kiểm tra): lưu được.
        Assert.Equal(NursingReportFormKind.Outpatient, (await OkAsync(Save(_clinic, new() { ["nurses"] = 5 }, kind: NursingReportFormKind.Outpatient))).FormKind);
        Assert.Equal(6, (await OkAsync(Save(_clinic, new() { ["nurses"] = 6 }))).Values["nurses"]);

        // Báo cáo đã có: so với mẫu của báo cáo, không phải mẫu khoa đang cài.
        Config(_clinic).SetFormKind(NursingReportFormKind.Clinical, _ctx.Clock.UtcNow);
        var afterChange = await FailAsync(Save(_clinic, new() { ["nurses"] = 7 }, kind: NursingReportFormKind.Clinical));
        Assert.Equal(ErrorType.Conflict, afterChange.Type);
        Assert.Equal(7, (await OkAsync(Save(_clinic, new() { ["nurses"] = 7 }, kind: NursingReportFormKind.Outpatient))).Values["nurses"]);
    }

    [Fact]
    public async Task EachForm_AcceptsOnlyItsOwnLines()
    {
        var outpatient = await FailAsync(Save(
            _clinic,
            new() { ["visits"] = 1, ["careLevel1"] = 1, ["adr"] = 1, ["noBed"] = 1, ["currentPatients"] = 1, ["shift1"] = 1, ["after16h"] = null },
            new() { ["drugSupply"] = "ok", ["speakers"] = "ok" }));
        Assert.Equal(ErrorType.Validation, outpatient.Type);
        Assert.Equal(
            ["checks.drugSupply", "values.adr", "values.after16h", "values.careLevel1", "values.currentPatients", "values.noBed", "values.shift1"],
            outpatient.FieldErrors!.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["Dòng số liệu không có trong mẫu báo cáo."], outpatient.FieldErrors["values.careLevel1"]);
        Assert.Equal(["Dòng không có trong phần tick."], outpatient.FieldErrors["checks.drugSupply"]);

        ActAs(_dayNurse, Permissions.NursingReportsSubmit);
        var dayTreatment = await FailAsync(Save(_dayCare, new() { ["after16hPhlebotomy"] = 1, ["visits"] = 1, ["after1530"] = 1 }));
        Assert.Equal(["values.after1530", "values.visits"], dayTreatment.FieldErrors!.Keys.Order(StringComparer.Ordinal));

        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        var clinical = await FailAsync(Save(
            _wardA, new() { ["nurses"] = 1, ["visits"] = 1, ["after1530"] = 1, ["after16hHtl"] = 1, ["after16hPhlebotomy"] = 1 }));
        Assert.Equal(
            ["values.after1530", "values.after16hHtl", "values.after16hPhlebotomy", "values.visits"],
            clinical.FieldErrors!.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(_ctx.Store.NursingReports);
    }

    [Fact]
    public async Task Outpatient_SubmitsWithItsFiveTickLines_AndWithoutTheInpatientCount()
    {
        var missing = AllOk(NursingReportFormKind.Outpatient);
        missing["facilities"] = null;
        var incomplete = await FailAsync(Save(_clinic, new() { ["visits"] = 320 }, missing, submit: true));
        Assert.Equal(["checks"], incomplete.FieldErrors!.Keys);

        // Không cần "Số NB ngày hôm trước" (mẫu Lâm sàng bắt buộc khi gửi), không tính "Số NB hiện tại".
        var sent = await OkAsync(Save(
            _clinic, new() { ["visits"] = 320, ["nurses"] = 12, ["after1530"] = 4 }, AllOk(NursingReportFormKind.Outpatient), submit: true));

        Assert.Equal(NursingReportState.Submitted, sent.Status);
        Assert.Equal(NursingReportFormKind.Outpatient, sent.FormKind);
        Assert.Equal(new Dictionary<string, int> { ["after1530"] = 4, ["nurses"] = 12, ["visits"] = 320 }, sent.Values);
        Assert.Equal(5, sent.Checks.Count);
        Assert.Equal(
            """{"values":{"after1530":4,"nurses":12,"visits":320},"checks":{"facilities":"ok","patientFeedback":"ok","professional":"ok","""
            + """ "security":"ok","speakers":"ok"},"form":6,"kind":"Outpatient","wards":[""".TrimStart()
            + $$"""{"id":"{{_wardB.Id}}","name":"B (gi\u1EA3 l\u1EADp)"},{"id":"{{_wardA.Id}}","name":"KA"}]}""",
            _ctx.Store.NursingReports.Single().FiguresJson);

        // Khoa lâm sàng vẫn như cũ: đủ 8 dòng tick và phải có Số NB ngày hôm trước.
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        var fiveTicks = await FailAsync(Save(
            _wardA, new() { ["previousDayPatients"] = 1 }, AllOk(NursingReportFormKind.Outpatient), submit: true));
        Assert.Equal(["checks"], fiveTicks.FieldErrors!.Keys);
        var noBase = await FailAsync(Save(_wardA, new() { ["nurses"] = 1 }, AllOk(NursingReportFormKind.Clinical), submit: true));
        Assert.Equal(["values.previousDayPatients"], noBase.FieldErrors!.Keys);
    }

    [Fact]
    public async Task DayTreatment_TotalAfter16h_IsAddedUpWhenLeftBlank_AndKeptWhenTyped()
    {
        ActAs(_dayNurse, Permissions.NursingReportsSubmit);

        // Để trống dòng tổng: máy chủ cộng các dòng con có số.
        var summed = await OkAsync(Save(
            _dayCare, new() { ["after16hTt"] = 1, ["after16hTm"] = 2, ["after16hHtl"] = 3, ["after16hPhlebotomy"] = 4 }));
        Assert.Equal(10, summed.Values["after16h"]);
        var partial = await OkAsync(Save(_dayCare, new() { ["after16h"] = null, ["after16hTm"] = 5, ["after16hHtl"] = 0 }));
        Assert.Equal(5, partial.Values["after16h"]);

        // Khoa nhập số ở dòng tổng (kể cả 0): giữ số khoa nhập.
        var typed = await OkAsync(Save(_dayCare, new() { ["after16h"] = 7, ["after16hTt"] = 1, ["after16hTm"] = 2 }));
        Assert.Equal(7, typed.Values["after16h"]);
        var zero = await OkAsync(Save(_dayCare, new() { ["after16h"] = 0, ["after16hTt"] = 1 }));
        Assert.Equal(0, zero.Values["after16h"]);

        // Không dòng con nào có số: dòng tổng để trống.
        var blank = await OkAsync(Save(_dayCare, new() { ["nurses"] = 3 }));
        Assert.False(blank.Values.ContainsKey("after16h"));

        // Tổng vượt số lớn nhất của một ô: báo ở dòng tổng, ghi rõ các dòng con.
        var overflow = await FailAsync(Save(
            _dayCare, new() { ["after16hTt"] = NursingReportForm.MaxValue, ["after16hPhlebotomy"] = NursingReportForm.MaxValue }));
        Assert.Equal(["values.after16h"], overflow.FieldErrors!.Keys);
        Assert.Equal(
            ["NB còn sau 16h00 cộng ra 199998, phải từ 0 đến 99999: kiểm tra lại 1/ NB còn sau 16h00 (TT), 2/ NB còn sau 16h00 (TM), "
             + "3/ NB còn sau 16h00 (HTL), 4/ NB còn sau 16h00 (Rút máu)."],
            overflow.FieldErrors["values.after16h"]);
        Assert.False((await GetAsync(_dayCare)).Values.ContainsKey("after16h"));

        // Khoa lâm sàng: "NB còn sau 16h00" vẫn là dòng khoa tự nhập, không tự cộng.
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        var clinical = await OkAsync(Save(_wardA, new() { ["after16hTt"] = 3, ["after16hTm"] = 4 }));
        Assert.False(clinical.Values.ContainsKey("after16h"));
    }

    [Fact]
    public async Task Outpatient_WardTables_ListTheChosenDepartments_InSummaryOrder()
    {
        // Khoa được chọn nhưng đã ngừng sử dụng, và khoa không được chọn: không có trong bảng.
        var closed = _ctx.AddDepartment("KE", "Khoa E (giả lập)", active: false);
        _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(closed.Id, 5, _ctx.Clock.UtcNow, 0, listedInOutpatientTables: true));

        var report = await GetAsync(_clinic);

        Assert.Equal(NursingReportState.New, report.Status);
        Assert.Equal(
            [new NursingReportWardDto(_wardB.Id, "B (giả lập)", null, null), new NursingReportWardDto(_wardA.Id, "KA", null, null)],
            report.Wards);

        // Khoa Điều trị ban ngày cũng chọn được (không phải khoa dùng mẫu Khám bệnh).
        Config(_dayCare).SetListedInOutpatientTables(true, _ctx.Clock.UtcNow);
        Assert.Equal(["DTBN", "B (giả lập)", "KA"], (await GetAsync(_clinic)).Wards.Select(w => w.Name));

        // Mẫu khác không có bảng theo khoa.
        ActAs(_dayNurse, Permissions.NursingReportsSubmit);
        Assert.Empty((await GetAsync(_dayCare)).Wards);
        Assert.Empty((await OkAsync(Save(_dayCare, new() { ["nurses"] = 1 }, wards: []))).Wards);
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        Assert.Empty((await GetAsync(_wardA)).Wards);
    }

    [Fact]
    public async Task Outpatient_WardNumbers_AreSavedPerDepartment_AndChecked()
    {
        var saved = await OkAsync(Save(
            _clinic,
            new() { ["visits"] = 300 },
            wards: [new(_wardA.Id, 2, 0), new(_wardB.Id, null, 5)]));

        // Thứ tự theo bảng tổng hợp, không theo thứ tự gửi lên.
        Assert.Equal(
            [new NursingReportWardDto(_wardB.Id, "B (giả lập)", null, 5), new NursingReportWardDto(_wardA.Id, "KA", 2, 0)],
            saved.Wards);
        Assert.Equal(saved.Wards, (await GetAsync(_clinic)).Wards);
        Assert.Equal(2, saved.Wards[1].Value(NursingReportForms.WaitingWardTable));
        Assert.Equal(0, saved.Wards[1].Value(NursingReportForms.NoBedWardTable));
        Assert.Null(saved.Wards[1].Value("khongCo"));

        // Khoa không gửi lên là để trống; không gửi bảng nào thì mọi dòng để trống.
        var cleared = await OkAsync(Save(_clinic, new() { ["visits"] = 300 }, wards: [new(_wardA.Id, 1, null)]));
        Assert.Equal(
            [new NursingReportWardDto(_wardB.Id, "B (giả lập)", null, null), new NursingReportWardDto(_wardA.Id, "KA", 1, null)],
            cleared.Wards);
        Assert.All((await OkAsync(Save(_clinic, new() { ["visits"] = 300 }))).Wards, w => Assert.Null(w.Waiting ?? w.NoBed));

        var invalid = await FailAsync(Save(
            _clinic,
            wards:
            [
                new(_wardC.Id, 1, 1),
                new(_wardA.Id, -1, NursingReportForm.MaxValue + 1),
                new(_wardA.Id, 1, 1),
                new(_clinic.Id, 1, 1),
                null!,
                new(_wardB.Id, NursingReportForm.MaxValue, 0),
            ]));
        Assert.Equal(ErrorType.Validation, invalid.Type);
        Assert.Equal(
            ["wards[0].departmentId", "wards[1].noBed", "wards[1].waiting", "wards[2].departmentId", "wards[3].departmentId", "wards[4]"],
            invalid.FieldErrors!.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["Khoa không có trong bảng của mẫu Khám bệnh."], invalid.FieldErrors["wards[0].departmentId"]);
        Assert.Equal(["Khoa bị lặp."], invalid.FieldErrors["wards[2].departmentId"]);
        Assert.Equal(["Nhập số từ 0 đến 99999."], invalid.FieldErrors["wards[1].waiting"]);

        // Mẫu khác: gửi số bảng theo khoa là lỗi.
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        var clinical = await FailAsync(Save(_wardA, new() { ["nurses"] = 1 }, wards: [new(_wardB.Id, 1, 1)]));
        Assert.Equal(["wards"], clinical.FieldErrors!.Keys);
        Assert.Equal(["Mẫu báo cáo này không có bảng theo khoa."], clinical.FieldErrors["wards"]);
    }

    [Fact]
    public async Task Outpatient_WardRows_FollowTheCurrentList_UntilTheReportIsSent()
    {
        await OkAsync(Save(_clinic, new() { ["visits"] = 300 }, wards: [new(_wardA.Id, 2, 1), new(_wardB.Id, 4, null)]));

        // Phòng Điều dưỡng bỏ khoa A khỏi bảng, thêm khoa C, đổi tên viết tắt khoa B: báo cáo nháp theo danh sách mới, khoa A còn số
        // nên vẫn hiện ở cuối với tên lúc lưu.
        Config(_wardA).SetListedInOutpatientTables(false, _ctx.Clock.UtcNow);
        Config(_wardC).SetListedInOutpatientTables(true, _ctx.Clock.UtcNow);
        _wardB.SetShortName("B mới");
        _wardA.SetShortName("A mới");

        var draft = await GetAsync(_clinic);
        Assert.Equal(
            [
                new NursingReportWardDto(_wardB.Id, "B mới", 4, null),
                new NursingReportWardDto(_wardC.Id, "KC", null, null),
                new NursingReportWardDto(_wardA.Id, "KA", 2, 1),
            ],
            draft.Wards);

        // Khoa A vẫn nhập được khi còn hiện; gửi báo cáo thì các dòng được giữ nguyên như lúc gửi.
        var sent = await OkAsync(Save(
            _clinic,
            new() { ["visits"] = 300 },
            AllOk(NursingReportFormKind.Outpatient),
            submit: true,
            wards: [new(_wardA.Id, 3, null), new(_wardC.Id, 0, 6)]));
        NursingReportWardDto[] frozen =
        [
            new(_wardB.Id, "B mới", null, null),
            new(_wardC.Id, "KC", 0, 6),
            new(_wardA.Id, "KA", 3, null),
        ];
        Assert.Equal(frozen, sent.Wards);

        Config(_wardC).SetListedInOutpatientTables(false, _ctx.Clock.UtcNow);
        Config(_wardA).SetListedInOutpatientTables(true, _ctx.Clock.UtcNow);
        _wardB.SetShortName("B sau khi gửi");
        Assert.Equal(frozen, (await GetAsync(_clinic)).Wards);
        await _ctx.CreateNursingReportService().RenderPdfAsync(sent.Id!.Value, CancellationToken.None);
        var printed = _ctx.NursingDocuments.Report!;
        Assert.Equal(frozen, printed.Wards);
        Assert.Equal(NursingReportFormKind.Outpatient, printed.Form!.Kind);
        Assert.Same(NursingReportForms.Outpatient.Dto, printed.Form);

        // Trả lại khoa: báo cáo lại theo danh sách đang chọn; khoa C còn số nên còn hiện, khoa bỏ ra mà hết số thì không lưu nữa.
        ActAs(_office, Permissions.NursingReportsRead, Permissions.NursingReportsManage);
        await _ctx.CreateNursingReportService().ReopenAsync(sent.Id.Value, new ReopenNursingReportRequest("Sửa số (giả lập)"), CancellationToken.None);
        ActAs(_clinicNurse, Permissions.NursingReportsSubmit);
        Assert.Equal(
            [
                new NursingReportWardDto(_wardB.Id, "B sau khi gửi", null, null),
                new NursingReportWardDto(_wardA.Id, "A mới", 3, null),
                new NursingReportWardDto(_wardC.Id, "KC", 0, 6),
            ],
            (await GetAsync(_clinic)).Wards);
        var withoutC = await OkAsync(Save(_clinic, new() { ["visits"] = 300 }, wards: [new(_wardA.Id, 3, null), new(_wardC.Id, null, null)]));
        Assert.Equal(["B sau khi gửi", "A mới"], withoutC.Wards.Select(w => w.Name));
        // Khoa C không còn dòng: không nhập lại được.
        var gone = await FailAsync(Save(_clinic, wards: [new(_wardC.Id, 1, null)]));
        Assert.Equal(["wards[0].departmentId"], gone.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Outpatient_TooManyWardRows_AreRefusedWithAMessage_NotAServerError()
    {
        var wards = new List<SaveNursingReportWard>();
        for (var i = 0; i < 230; i++)
        {
            var ward = _ctx.AddDepartment($"GL{i:000}", $"Khoa giả lập {i:000}");
            _ctx.Store.NursingDepartments.Add(NursingReportDepartment.Create(ward.Id, 1, _ctx.Clock.UtcNow, 10 + i, listedInOutpatientTables: true));
            wards.Add(new(ward.Id, NursingReportForm.MaxValue, NursingReportForm.MaxValue));
        }

        var tooLong = await FailAsync(Save(_clinic, new() { ["visits"] = 1 }, wards: wards));

        Assert.Equal(ErrorType.Validation, tooLong.Type);
        Assert.Equal(["wards"], tooLong.FieldErrors!.Keys);
        Assert.Contains("quá nhiều khoa", tooLong.FieldErrors["wards"][0], StringComparison.Ordinal);
        Assert.Empty(_ctx.Store.NursingReports);
    }

    [Fact]
    public async Task NewReport_CarriesOverOnlyTheLinesOfItsOwnForm()
    {
        // Hai khoa vừa được đổi mẫu: báo cáo đã gửi gần nhất còn là mẫu Lâm sàng.
        var previous = Figures(
            NursingReportFormKind.Clinical,
            new() { ["nurses"] = 9, ["orderlies"] = 2, ["quotaPatients"] = 30, ["previousDayPatients"] = 10, ["currentPatients"] = 12, ["careLevel1"] = 4 });
        AddSubmitted(_clinic, Today.AddDays(-1), previous, _clinicNurse);
        AddSubmitted(_dayCare, Today.AddDays(-1), previous, _dayNurse);

        var outpatient = await GetAsync(_clinic);
        Assert.Equal(new Dictionary<string, int> { ["nurses"] = 9, ["orderlies"] = 2 }, outpatient.Values);
        Assert.Equal(["nurses", "orderlies"], outpatient.CarriedOverKeys.Order(StringComparer.Ordinal));
        Assert.Equal(Today.AddDays(-1), outpatient.CarriedOverFrom);

        ActAs(_dayNurse, Permissions.NursingReportsSubmit);
        var dayTreatment = await GetAsync(_dayCare);
        Assert.Equal(
            new Dictionary<string, int> { ["nurses"] = 9, ["orderlies"] = 2, ["quotaPatients"] = 30, ["previousDayPatients"] = 12, ["currentPatients"] = 12 },
            dayTreatment.Values);
        Assert.Equal(
            ["nurses", "orderlies", "previousDayPatients", "quotaPatients"],
            dayTreatment.CarriedOverKeys.Order(StringComparer.Ordinal));

        // Từ báo cáo mẫu Khám bệnh sang mẫu Lâm sàng (khoa đổi lại mẫu): không có Số NB hiện tại để điền Số NB ngày hôm trước.
        AddSubmitted(_wardA, Today.AddDays(-1), Figures(NursingReportFormKind.Outpatient, new() { ["nurses"] = 4, ["visits"] = 100 }), _wardNurse);
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        var clinical = await GetAsync(_wardA);
        Assert.Equal(new Dictionary<string, int> { ["nurses"] = 4 }, clinical.Values);
        Assert.Equal(NursingReportFormKind.Clinical, clinical.FormKind);
    }

    [Fact]
    public async Task Summary_LeavesInpatientColumnsBlank_ForTheOutpatientForm_AndCountsDayTreatmentAsBefore()
    {
        await OkAsync(Save(
            _clinic,
            new() { ["visits"] = 320, ["transfers"] = 2, ["outsideExams"] = 1 },
            new() { ["professional"] = "ok", ["patientFeedback"] = "ok", ["security"] = "issue", ["facilities"] = "ok", ["speakers"] = "ok" },
            submit: true,
            wards: [new(_wardA.Id, 7, 9)]));
        ActAs(_dayNurse, Permissions.NursingReportsSubmit);
        await OkAsync(Save(
            _dayCare,
            new() { ["previousDayPatients"] = 8, ["admissionsFromClinic"] = 2, ["after16hHtl"] = 1, ["boneMarrow"] = 3 },
            AllOk(NursingReportFormKind.DayTreatment),
            submit: true));
        _ctx.Store.NursingStatistics.Add(NursingDailyStatistics.Create(
            Today,
            new NursingStatisticsValues(
                new Dictionary<string, int> { [NursingHisIndicators.OutpatientVisits] = 686 },
                new Dictionary<Guid, int> { [_clinic.Id] = 5, [_wardA.Id] = 3 }).ToJson(),
            NursingStatisticsSource.His,
            _office.Id,
            _ctx.Clock.UtcNow));

        ActAs(_office, Permissions.NursingReportsRead);
        var summary = await _ctx.CreateNursingSummaryService().GetAsync(Today, CancellationToken.None);

        Assert.Equal(["KKB", "DTBN", "B (giả lập)", "KA", "KC"], summary.Rows.Select(r => r.DepartmentCode));
        // Khoa Khám bệnh: chỉ còn số giường, số HIS và tổng mục V; các cột nội trú để trống (không ghi 0). Cột "*Chưa có
        // giường" của khoa A lấy từ bảng của Khoa Khám bệnh dù khoa A chưa gửi báo cáo (quyết định 191); số chờ nhập viện vẫn từ HIS.
        var clinic = summary.Rows[0];
        Assert.Equal(NursingReportState.Submitted, clinic.Status);
        Assert.Equal(0, clinic.Cells["beds"]);
        Assert.Equal(5, clinic.Cells["waitingAdmission"]);
        Assert.Equal(3, clinic.Cells["outsideVisits"]);
        Assert.All(
            clinic.Cells.Where(c => c.Key is not ("beds" or "waitingAdmission" or "outsideVisits")),
            c => Assert.Null(c.Value));
        Assert.Equal(NursingReportState.New, summary.Rows[3].Status);
        Assert.Equal(9, summary.Rows[3].Cells["noBed"]);
        Assert.Equal(9, summary.Totals["noBed"]);
        Assert.Equal(3, summary.Rows[3].Cells["waitingAdmission"]);

        // Khoa Điều trị ban ngày: như khoa lâm sàng, ô để trống tính 0.
        var dayCare = summary.Rows[1];
        Assert.Equal(8, dayCare.Cells["previousDayPatients"]);
        Assert.Equal(10, dayCare.Cells["currentPatients"]);
        // Khoa không có trong bảng của Khoa Khám bệnh: để trống.
        Assert.Null(dayCare.Cells["noBed"]);
        Assert.Equal(0, dayCare.Cells["adr"]);
        Assert.Equal(0, dayCare.Cells["outsideVisits"]);

        Assert.Equal(10, summary.Totals["currentPatients"]);
        Assert.Equal(0, summary.Totals["adr"]);
        Assert.Equal(3, summary.Totals["outsideVisits"]);
        Assert.Equal(8, summary.Totals["waitingAdmission"]);
        // Mục B vẫn lấy từ HIS, không lấy "TSNB đến khám" khoa Khám bệnh báo cáo.
        Assert.Equal(686, Assert.Single(summary.Outpatient).Value);
        Assert.Equal(3, summary.Procedures.Single(p => p.Key == "boneMarrow").Value);
        // Mục E: đủ 7 dòng như bản giấy; khoa Khám bệnh không có dòng "Tình hình cung cấp thuốc" nên không tính ở dòng đó.
        Assert.Equal(
            ["professional", "drugSupply", "hospitalFees", "patientFeedback", "security", "facilities", "speakers"],
            summary.Situation.Select(c => c.Key));
        Assert.Equal("Không ổn: KKB", summary.Situation.Single(c => c.Key == "security").Text);
        Assert.Equal("Ổn", summary.Situation.Single(c => c.Key == "drugSupply").Text);
        Assert.Equal(2, summary.SubmittedCount);
    }

    /// <summary>
    /// Bộ phận Thủ thuật (quyết định 168) gửi được mà không nhập Số NB ngày hôm trước; thủ thuật cộng vào mục C, các cột người bệnh
    /// nội trú để trống như mẫu Khám bệnh, dòng của mẫu Lâm sàng không có trong mẫu thì bị từ chối.
    /// </summary>
    [Fact]
    public async Task ProcedureForm_SubmitsWithoutInpatientFigures_AndCountsInTheProcedureLines()
    {
        Config(_wardA).SetFormKind(NursingReportFormKind.Procedure, _ctx.Clock.UtcNow);
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        Assert.Equal(NursingReportFormKind.Procedure, (await GetAsync(_wardA)).FormKind);

        var rejected = await FailAsync(Save(_wardA, new() { ["currentPatients"] = 5 }, new() { ["speakers"] = "ok" }));
        Assert.Equal(["checks.speakers", "values.currentPatients"], rejected.FieldErrors!.Keys.Order());

        var sent = await OkAsync(Save(
            _wardA,
            new() { ["nurses"] = 6, ["boneMarrow"] = 4, ["lymphNodeBiopsy"] = 2, ["apheresisStemCell"] = 1 },
            AllOk(NursingReportFormKind.Procedure),
            submit: true));
        Assert.Equal(NursingReportState.Submitted, sent.Status);

        ActAs(_office, Permissions.NursingReportsRead);
        var summary = await _ctx.CreateNursingSummaryService().GetAsync(Today, CancellationToken.None);
        Assert.Equal(4, summary.Procedures.Single(p => p.Key == "boneMarrow").Value);
        Assert.Equal(2, summary.Procedures.Single(p => p.Key == "lymphNodeBiopsy").Value);
        Assert.Equal(0, summary.Procedures.Single(p => p.Key == "skinBiopsy").Value);
        var row = summary.Rows.Single(r => r.DepartmentCode == "KA");
        Assert.All(row.Cells.Where(c => c.Key is not ("beds" or "waitingAdmission")), c => Assert.Null(c.Value));

        // Hôm sau điền sẵn nhân sự.
        ActAs(_wardNurse, Permissions.NursingReportsSubmit);
        _ctx.Clock.UtcNow = _ctx.Clock.UtcNow.AddDays(1);
        Assert.Equal(new Dictionary<string, int> { ["nurses"] = 6 }, (await GetAsync(_wardA, Today.AddDays(1))).Values);
    }

    /// <summary>
    /// Quyết định 191: số chưa có giường của một ngày lấy từ báo cáo đã gửi của Khoa Khám bệnh; ngày gửi bằng mẫu cũ giữ số khoa tự nhập.
    /// </summary>
    [Fact]
    public void NoBed_ComesFromTheOutpatientReport_AndOldDaysKeepTheirOwnNumbers()
    {
        var clinic = Guid.NewGuid();
        var listed = Guid.NewGuid();
        var blank = Guid.NewGuid();
        var notListed = Guid.NewGuid();
        var notSubmitted = Guid.NewGuid();
        NursingReportFigures Ward(int? own, int version) =>
            Figures(NursingReportFormKind.Clinical, own is { } n ? new() { ["noBed"] = n } : new()) with { Version = version };
        NursingReportFigures Clinic(int version) => Figures(NursingReportFormKind.Outpatient, new()) with
        {
            Version = version,
            Wards = [new(listed, "KA", 1, 7), new(blank, "KB", 2, null), new(notSubmitted, "KD", null, 3)],
        };

        var today = NursingNoBed.ByDepartment(
            [(clinic, Clinic(6)), (listed, Ward(5, 6)), (blank, Ward(null, 6)), (notListed, Ward(null, 6))]);
        Assert.Equal(7, today[listed]);
        Assert.Equal(0, today[blank]);
        Assert.Equal(3, today[notSubmitted]);
        Assert.Null(today[notListed]);
        Assert.Null(today[clinic]);

        // Khoa Khám bệnh chưa gửi: để trống, không ghi 0.
        Assert.Null(NursingNoBed.ByDepartment([(listed, Ward(null, 6))])[listed]);

        var before = NursingNoBed.ByDepartment([(clinic, Clinic(5)), (listed, Ward(5, 5)), (blank, Ward(null, 5))]);
        Assert.Equal(5, before[listed]);
        Assert.Equal(0, before[blank]);
        Assert.False(before.ContainsKey(notSubmitted));
        Assert.Null(before[clinic]);
    }

    [Fact]
    public void Dashboard_CountsNoBed_FromTheOutpatientReport()
    {
        var clinic = Guid.NewGuid();
        var ward = Guid.NewGuid();
        var waiting = Guid.NewGuid();
        IReadOnlyList<NursingSummaryDepartment> departments =
        [
            new(clinic, "KKB", "Khoa Khám bệnh (giả lập)", true, 0, 1),
            new(ward, "KA", "Khoa A (giả lập)", true, 30, 2),
            new(waiting, "KB", "Khoa B (giả lập)", true, 20, 3),
        ];
        var outpatient = Figures(NursingReportFormKind.Outpatient, new()) with { Wards = [new(ward, "KA", null, 4), new(waiting, "KB", null, 2)] };

        var dashboard = NursingDashboardBuilder.Build(
            Today,
            Today,
            departments,
            [new(clinic, Today, outpatient.ToJson(), false), new(ward, Today, Figures(NursingReportFormKind.Clinical, new()).ToJson(), false)]);

        Assert.Equal(4, dashboard.Departments[1].Values["noBed"]);
        Assert.Equal(6, Assert.Single(dashboard.Days).Values["noBed"]);
    }

    [Fact]
    public void Dashboard_DoesNotCountInpatientFigures_OfTheOutpatientForm()
    {
        var clinic = Guid.NewGuid();
        var ward = Guid.NewGuid();
        NursingSummaryDepartment[] departments =
        [
            new(clinic, "KKB", "Khoa Khám bệnh (giả lập)", IsReporting: true, BedCount: 0, SortOrder: 1),
            new(ward, "KA", "Khoa A (giả lập)", IsReporting: true, BedCount: 30, SortOrder: 2),
        ];
        NursingSubmittedFigures[] reports =
        [
            new(
                clinic,
                Today,
                Figures(NursingReportFormKind.Outpatient, new() { ["visits"] = 320 }, new() { ["security"] = "issue", ["speakers"] = "ok" }).ToJson(),
                false),
            new(
                ward,
                Today,
                Figures(
                    NursingReportFormKind.Clinical,
                    new() { ["previousDayPatients"] = 20, ["currentPatients"] = 22, ["admissionsFromClinic"] = 2, ["careLevel1"] = 3 }).ToJson(),
                false),
        ];

        var dashboard = NursingDashboardBuilder.Build(Today, Today, departments, reports);

        var clinicRow = dashboard.Departments[0];
        Assert.True(clinicRow.Submitted);
        Assert.Equal(NursingDashboardBuilder.ValueKeys, clinicRow.Values.Keys);
        Assert.All(clinicRow.Values.Values, Assert.Null);
        Assert.Equal(["security"], clinicRow.Issues);
        Assert.Equal(22, dashboard.Departments[1].Values["currentPatients"]);
        // Chưa có giường: Khoa Khám bệnh chưa nhập cho khoa này thì để trống (quyết định 191).
        Assert.Null(dashboard.Departments[1].Values["noBed"]);

        // Tổng theo ngày chỉ cộng báo cáo có dòng đó; số NB tăng giảm và công suất giường không tính khoa Khám bệnh.
        var day = Assert.Single(dashboard.Days);
        Assert.Equal(2, day.Submitted);
        Assert.Equal(22, day.Values["currentPatients"]);
        Assert.Equal(2, day.Values[NursingDashboardBuilder.AdmissionsKey]);
        Assert.Equal(3, day.Values["careLevel1"]);
        Assert.Equal(2, day.PatientChange);
        Assert.Equal(30, day.Beds);
        Assert.Equal(22, day.BedPatients);
        Assert.Equal(1, day.IssueDepartments);
        Assert.Equal(1, dashboard.Checks.Single(c => c.Key == "security").IssueCount);
        Assert.Equal(8, dashboard.Checks.Count);
    }

    [Fact]
    public async Task ReportingDepartments_KeepTheirFormWhenNotSent_AndStoreTheChosenFormAndTableMembership()
    {
        ActAs(_office, Permissions.NursingReportsRead, Permissions.NursingReportsManage);
        var service = _ctx.CreateNursingSummaryService();
        var added = _ctx.AddDepartment("KD", "Khoa D (giả lập)");

        var listed = await service.ListDepartmentsAsync(CancellationToken.None);
        Assert.Equal(
            [
                ("KKB", NursingReportFormKind.Outpatient, false),
                ("DTBN", NursingReportFormKind.DayTreatment, false),
                ("KBE", NursingReportFormKind.Clinical, true),
                ("KA", NursingReportFormKind.Clinical, true),
                ("KC", NursingReportFormKind.Clinical, false),
                ("KD", NursingReportFormKind.Clinical, false),
            ],
            listed.Select(d => (d.Code, d.FormKind, d.ListedInOutpatientTables)));

        // Yêu cầu kiểu cũ (không gửi mẫu, không gửi bảng): giữ nguyên; khoa mới thêm là mẫu Lâm sàng, không có trong bảng.
        var unchanged = await service.UpdateDepartmentsAsync(
            new UpdateNursingReportDepartmentsRequest(
                [new(_clinic.Id, 0), new(_dayCare.Id, 12), new(_wardB.Id, 20), new(_wardA.Id, 30), new(_wardC.Id, 40), new(added.Id, 6)]),
            CancellationToken.None);
        Assert.True(unchanged.IsSuccess, unchanged.Error?.Message);
        Assert.Equal(listed.Select(d => (d.Code, d.FormKind, d.ListedInOutpatientTables)), unchanged.Value.Select(d => (d.Code, d.FormKind, d.ListedInOutpatientTables)));
        Assert.Equal(12, Config(_dayCare).BedCount);

        // Đổi mẫu và bảng: khoa A sang mẫu Khám bệnh (tự ra khỏi bảng dù không gửi ô "có trong bảng"), khoa Khám bệnh cũ về mẫu
        // Lâm sàng và vào bảng, khoa C vào bảng, khoa B ra khỏi bảng, khoa D dùng mẫu Điều trị ban ngày.
        var changed = await service.UpdateDepartmentsAsync(
            new UpdateNursingReportDepartmentsRequest(
            [
                new(_clinic.Id, 0, NursingReportFormKind.Clinical, true),
                new(_dayCare.Id, 12),
                new(_wardB.Id, 20, null, false),
                new(_wardA.Id, 30, NursingReportFormKind.Outpatient),
                new(_wardC.Id, 40, NursingReportFormKind.Clinical, true),
                new(added.Id, 6, NursingReportFormKind.DayTreatment, false),
            ]),
            CancellationToken.None);
        Assert.True(changed.IsSuccess, changed.Error?.Message);
        Assert.Equal(
            [
                ("KKB", NursingReportFormKind.Clinical, true),
                ("DTBN", NursingReportFormKind.DayTreatment, false),
                ("KBE", NursingReportFormKind.Clinical, false),
                ("KA", NursingReportFormKind.Outpatient, false),
                ("KC", NursingReportFormKind.Clinical, true),
                ("KD", NursingReportFormKind.DayTreatment, false),
            ],
            changed.Value.Select(d => (d.Code, d.FormKind, d.ListedInOutpatientTables)));
        Assert.Equal(NursingReportFormKind.Outpatient, Config(_wardA).FormKind);
        Assert.False(Config(_wardA).ListedInOutpatientTables);

        // Khoa bỏ khỏi danh sách báo cáo: hiện lại là mẫu Lâm sàng, không có trong bảng.
        var removed = await service.UpdateDepartmentsAsync(
            new UpdateNursingReportDepartmentsRequest([new(_wardC.Id, 40)]), CancellationToken.None);
        Assert.All(
            removed.Value.Where(d => d.Code != "KC"),
            d => Assert.Equal((false, NursingReportFormKind.Clinical, false), (d.IsReporting, d.FormKind, d.ListedInOutpatientTables)));
    }

    [Fact]
    public async Task ReportingDepartments_RejectAnUnknownForm_AndAnOutpatientDepartmentInItsOwnTables()
    {
        ActAs(_office, Permissions.NursingReportsRead, Permissions.NursingReportsManage);

        var result = await _ctx.CreateNursingSummaryService().UpdateDepartmentsAsync(
            new UpdateNursingReportDepartmentsRequest(
            [
                // Khoa đang dùng mẫu Khám bệnh, không gửi mẫu: vẫn là mẫu Khám bệnh.
                new(_clinic.Id, 0, null, true),
                new(_dayCare.Id, 10, (NursingReportFormKind)9, true),
                new(_wardA.Id, 30, NursingReportFormKind.Outpatient, true),
                new(_wardB.Id, 20, NursingReportFormKind.Outpatient, false),
                new(_wardC.Id, 40, NursingReportFormKind.DayTreatment, true),
            ]),
            CancellationToken.None);

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal(
            ["items[0].listedInOutpatientTables", "items[1].formKind", "items[2].listedInOutpatientTables"],
            result.Error!.FieldErrors!.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["Mẫu báo cáo không hợp lệ."], result.Error.FieldErrors["items[1].formKind"]);
        Assert.Equal(
            ["Khoa dùng mẫu Khám bệnh không nằm trong bảng của chính mẫu này."],
            result.Error.FieldErrors["items[0].listedInOutpatientTables"]);
        // Không lưu gì khi có lỗi.
        Assert.Equal(NursingReportFormKind.Clinical, Config(_wardB).FormKind);
        Assert.False(Config(_wardC).ListedInOutpatientTables);
    }
}
