using Consent.Application.ConsentTemplates;
using Consent.Application.Reports;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.Tests;

/// <summary>Thống kê theo mốc thời gian của phiếu ngoại trú trên trang Tổng quan (quyết định 180). Dữ liệu giả lập.</summary>
public sealed class OutpatientTimelineServiceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateOnly Day = new(2026, 11, 11);
    private static readonly DateTimeOffset Now = At(12, 0);

    private static DateTimeOffset At(int hour, int minute, int second = 0) => new(2026, 11, 11, hour, minute, second, TimeSpan.FromHours(7));

    private static OutpatientTimelineRecord Form(
        string number, DateTimeOffset? received, DateTimeOffset created, DateTimeOffset? signed = null, DateTimeOffset? completed = null) =>
        new(Guid.NewGuid(), number, received, created, signed, completed);

    private static OutpatientTimelineDto Build(int limit, params OutpatientTimelineRecord[] records) =>
        OutpatientTimelineService.Build(OutpatientFormKind.Registration, Day, Day, records, limit, Now);

    [Fact]
    public void Dem_phieu_qua_tung_moc_phieu_dang_cho_va_trung_vi_so_phut()
    {
        var result = Build(
            60,
            Form("P1", At(7, 0), At(7, 4), At(7, 10), At(7, 20)),
            Form("P2", At(8, 0), At(8, 6), At(8, 14), At(9, 30)),
            Form("P3", null, At(11, 30), At(11, 40)),
            Form("P4", null, At(10, 0)));

        Assert.Equal(
            [
                new(OutpatientMilestone.Created, 4, 0, 5),
                new(OutpatientMilestone.PatientSigned, 3, 1, 8),
                new(OutpatientMilestone.Completed, 2, 1, 43),
            ],
            result.Steps);
        Assert.Equal((4, 55, 90), (result.Total, result.MedianMinutes!.Value, result.MaxMinutes!.Value));
        // P2 hoàn tất sau 90 phút; P4 chưa gắn lượt, lập đã 2 giờ; P3 mới 30 phút.
        Assert.Equal(["P2", "P4"], result.Items.Where(i => i.Overdue).Select(i => i.Number).Order());
        Assert.Equal(2, result.Overdue);
        Assert.Equal(["P3", "P4", "P2", "P1"], result.Items.Select(i => i.Number));
        Assert.Equal(new OutpatientTimelineHour(7, 1, 1), result.Hours[7]);
        Assert.Equal(new OutpatientTimelineHour(9, 0, 1), result.Hours[9]);
        Assert.Equal(24, result.Hours.Count);
    }

    [Fact]
    public void Lam_phieu_tren_kiosk_truoc_khi_tiep_nhan_thi_khong_tinh_so_phut_am()
    {
        var result = Build(0, Form("P1", At(7, 30), At(7, 20), At(7, 25), At(7, 40)));

        Assert.Null(result.Steps[0].MedianMinutes);
        Assert.Equal(10, result.MedianMinutes);
        Assert.Equal(0, result.Overdue);
    }

    [Fact]
    public void So_phut_khop_gio_phut_hien_tren_man_hinh_va_chi_liet_ke_10_phieu()
    {
        var forms = Enumerable.Range(0, 12).Select(i => Form($"P{i:00}", null, At(7, i, 50), At(7, i + 3, 5))).ToArray();

        var result = Build(0, forms);

        Assert.Equal(3, result.Steps[1].MedianMinutes);
        Assert.Equal(12, result.Total);
        Assert.Equal(OutpatientTimelineService.ItemCount, result.Items.Count);
    }

    [Fact]
    public void Khong_co_phieu_thi_khong_co_so_phut()
    {
        var result = Build(60);

        Assert.All(result.Steps, step => Assert.Equal((0, 0, null), (step.Reached, step.Waiting, step.MedianMinutes)));
        Assert.Null(result.MedianMinutes);
        Assert.Null(result.MaxMinutes);
    }

    [Fact]
    public async Task Chi_tinh_phieu_dung_mau_trong_pham_vi_khoa_va_trong_khoang_ngay()
    {
        var s = ConsentScenario.Create();
        var template = ConsentTemplate.Create(
            DefaultConsentTemplates.OutpatientRegistrationCode, "Phiếu đăng ký khám bệnh ngoại trú", SystemRoles.Receptionist, null,
            s.Ck01.Versions.First().ContentJson, s.Ctx.Clock.UtcNow);
        template.Publish(1, s.Ctx.Clock.UtcNow);
        s.Ctx.Store.ConsentTemplates.Add(template);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).Value;
        await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct);
        var cancelled = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).Value;
        s.Ctx.Store.ConsentForms.Single(f => f.Id == cancelled.Id).Cancel("Lập nhầm (giả lập)", s.Ctx.Clock.UtcNow);

        var mine = await s.Ctx.CreateOutpatientTimelineService().GetAsync(OutpatientFormKind.Registration, 1, Ct);
        Assert.Equal(form.FormNo, Assert.Single(mine.Value.Items).Number);
        Assert.Equal(1, mine.Value.Total);

        s.Ctx.Clock.Advance(TimeSpan.FromDays(3));
        Assert.Equal(0, (await s.Ctx.CreateOutpatientTimelineService().GetAsync(OutpatientFormKind.Registration, 1, Ct)).Value.Total);
        Assert.Equal(1, (await s.Ctx.CreateOutpatientTimelineService().GetAsync(OutpatientFormKind.Registration, 7, Ct)).Value.Total);

        s.LogIn(s.Noi);
        Assert.Equal(0, (await s.Ctx.CreateOutpatientTimelineService().GetAsync(OutpatientFormKind.Registration, 7, Ct)).Value.Total);
    }

    [Fact]
    public async Task Phieu_nhan_dinh_tach_dieu_duong_va_bac_si()
    {
        var s = ConsentScenario.Create();
        s.LogInAs(s.Kkb, SystemRoles.Nurse);
        s.Ctx.CurrentUser.Permissions.UnionWith([Permissions.AssessmentsRecord, Permissions.AssessmentsRead]);
        var created = await s.Ctx.CreateOutpatientAssessmentService().CreateAsync(new(s.Patient.Id, null, null, null, null, OutpatientAssessmentKind.Nurse), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        var service = s.Ctx.CreateOutpatientTimelineService();

        var nurse = (await service.GetAsync(OutpatientFormKind.Nurse, 1, Ct)).Value;
        var doctor = (await service.GetAsync(OutpatientFormKind.Doctor, 1, Ct)).Value;

        Assert.Equal([new(OutpatientMilestone.Created, 1, 0, null), new(OutpatientMilestone.Completed, 0, 1, null)], nurse.Steps);
        Assert.Equal(0, doctor.Total);
    }

    [Fact]
    public async Task Thieu_quyen_hoac_tham_so_sai_thi_tu_choi()
    {
        var s = ConsentScenario.Create();
        s.LogInAs(s.Kkb, SystemRoles.Nurse);
        s.Ctx.CurrentUser.Permissions.Clear();
        s.Ctx.CurrentUser.Permissions.Add(Permissions.ConsentsRead);
        var service = s.Ctx.CreateOutpatientTimelineService();

        Assert.Equal("dashboard.outpatient_forbidden", (await service.GetAsync(OutpatientFormKind.Doctor, 1, Ct)).Error!.Code);
        Assert.Contains("days", (await service.GetAsync(OutpatientFormKind.Registration, 5, Ct)).Error!.FieldErrors!.Keys);

        s.Ctx.CurrentUser.Permissions.Clear();
        s.Ctx.CurrentUser.Permissions.Add(Permissions.AssessmentsRead);
        Assert.Equal("dashboard.outpatient_forbidden", (await service.GetAsync(OutpatientFormKind.Registration, 1, Ct)).Error!.Code);
        Assert.True((await service.GetAsync(OutpatientFormKind.Nurse, 1, Ct)).IsSuccess);
    }
}
