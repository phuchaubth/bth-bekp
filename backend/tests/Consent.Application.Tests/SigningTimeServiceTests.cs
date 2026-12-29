using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.SigningTimes;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;

namespace Consent.Application.Tests;

/// <summary>Đề xuất thời gian ký, Trưởng khoa rồi Phòng KHTH duyệt (quyết định 176). Dữ liệu giả lập.</summary>
public sealed class SigningTimeServiceTests
{
    private const string Reason = "Quên ký do cấp cứu đông";
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Đăng nhập lại đúng tài khoản đã có (người đề xuất quay lại ký).</summary>
    private static void LogInAgain(ConsentScenario s, User user, Department department, string role)
    {
        s.LogInAs(department, role, Permissions.AssessmentsRecord, Permissions.SigningTimePropose);
        (s.Ctx.CurrentUser.UserId, s.Ctx.CurrentUser.UserName) = (user.Id, user.UserName);
    }

    private static User LogInApprover(ConsentScenario s, Department department, params string[] permissions)
    {
        var user = s.LogInAs(department, SystemRoles.DepartmentHead);
        s.Ctx.CurrentUser.Permissions.Clear();
        s.Ctx.CurrentUser.Permissions.UnionWith(permissions);
        return user;
    }

    private static User LogInHead(ConsentScenario s, Department? department = null) =>
        LogInApprover(s, department ?? s.Kkb, Permissions.SigningTimeApproveDepartment);

    private static User LogInPlanning(ConsentScenario s) => LogInApprover(s, s.Noi, Permissions.SigningTimeApprovePlanning);

    /// <summary>Người bệnh ký phiếu lúc 08:00 UTC, đến 11:00 UTC nhân viên tiếp đón vẫn chưa ký.</summary>
    private static async Task<(ConsentScenario S, Guid FormId, User Staff, DateTimeOffset SignedAt)> WaitingForm()
    {
        var s = ConsentScenario.Create();
        var staff = s.LogInAs(s.Kkb, SystemRoles.Receptionist, Permissions.SigningTimePropose);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        await PatientSigns(s, form.Id);
        var signedAt = s.Ctx.Clock.UtcNow;
        s.Ctx.Clock.Advance(TimeSpan.FromHours(3));
        return (s, form.Id, staff, signedAt);
    }

    private static async Task PatientSigns(ConsentScenario s, Guid formId, ConsentDecision? decision = ConsentDecision.Agreed)
    {
        Assert.True((await s.Signing.StartSigningAsync(formId, Ct)).IsSuccess);
        var back = s.UseSigningToken();
        var signed = await s.Signing.SignAsPatientAsync(formId, new(decision, SignaturePng, "Tôi đã nghe, hiểu và đồng ý"), Ct);
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        back();
    }

    private static async Task<SigningTimeDto> Propose(ConsentScenario s, Guid id, DateTimeOffset at, SigningTimeSubject subject = SigningTimeSubject.ConsentForm)
    {
        var created = await s.Ctx.CreateSigningTimeService().CreateAsync(new(subject, id, at, Reason), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value;
    }

    private static async Task ApproveBoth(ConsentScenario s, Guid id)
    {
        LogInHead(s);
        Assert.Equal(SigningTimeStatus.PendingPlanning, (await s.Ctx.CreateSigningTimeService().DecideAsync(id, new(true, null), Ct)).Value.Status);
        LogInPlanning(s);
        Assert.Equal(SigningTimeStatus.Approved, (await s.Ctx.CreateSigningTimeService().DecideAsync(id, new(true, null), Ct)).Value.Status);
    }

    private static Task<Shared.Result<ConsentFormDetailDto>> Complete(ConsentScenario s, Guid id) => s.Signing.CompleteAsync(id, new(SignaturePng), Ct);

    [Fact]
    public async Task Dang_cho_duyet_thi_chua_ky_duoc_duyet_du_hai_buoc_thi_ky_voi_gio_duoc_duyet_va_van_luu_gio_thuc()
    {
        var (s, formId, staff, signedAt) = await WaitingForm();
        var proposed = signedAt.AddMinutes(10);
        var created = await Propose(s, formId, proposed.AddSeconds(42));

        var tooEarly = await Complete(s, formId);
        LogInHead(s);
        await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        LogInAgain(s, staff, s.Kkb, SystemRoles.Receptionist);
        var afterHead = await Complete(s, formId);
        LogInPlanning(s);
        await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        LogInAgain(s, staff, s.Kkb, SystemRoles.Receptionist);
        var done = await Complete(s, formId);

        Assert.Equal("signing_times.pending", tooEarly.Error!.Code);
        Assert.Equal("signing_times.pending", afterHead.Error!.Code);
        Assert.True(done.IsSuccess, done.Error?.Message);
        var hospital = done.Value.Signatures.Single(x => x.Role == ConsentSignerRole.Hospital);
        Assert.Equal(proposed, hospital.ApprovedAtUtc);
        Assert.Equal(s.Ctx.Clock.UtcNow, hospital.SignedAtUtc);
        Assert.Equal(s.Ctx.Clock.UtcNow, done.Value.CompletedAtUtc);
        var printed = s.Ctx.Pdf.Last!.HospitalConfirmation!;
        Assert.Equal(proposed, printed.ConfirmedAt);
        var request = Assert.Single(s.Ctx.Store.SigningTimeRequests);
        Assert.Equal((SigningTimeStatus.Used, (DateTimeOffset?)s.Ctx.Clock.UtcNow), (request.Status, request.UsedAtUtc));
        Assert.Contains(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormCompleted && a.Details!.Contains("approvedAtUtc", StringComparison.Ordinal));
        Assert.Equal(2, s.Ctx.Store.AuditLogs.Count(a => a.Action == AuditActions.SigningTimeApproved));
    }

    [Fact]
    public async Task Khong_co_quyen_de_xuat_thi_khong_gui_duoc_nhung_van_ky_binh_thuong()
    {
        var (s, formId, _, signedAt) = await WaitingForm();
        s.Ctx.CurrentUser.Permissions.Remove(Permissions.SigningTimePropose);
        var service = s.Ctx.CreateSigningTimeService();

        var seen = await service.GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct);
        var created = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt.AddMinutes(10), Reason), Ct);

        Assert.False(seen.Value.CanPropose);
        Assert.Equal("signing_times.propose_forbidden", created.Error!.Code);
        Assert.Empty(s.Ctx.Store.SigningTimeRequests);
        Assert.True((await Complete(s, formId)).IsSuccess);
    }

    [Fact]
    public async Task Khong_de_xuat_thi_ky_nhu_cu_va_nhat_ky_khong_co_gio_duyet()
    {
        var (s, formId, _, _) = await WaitingForm();

        var done = await Complete(s, formId);

        Assert.Null(done.Value.Signatures.Single(x => x.Role == ConsentSignerRole.Hospital).ApprovedAtUtc);
        Assert.Equal(s.Ctx.Clock.UtcNow, s.Ctx.Pdf.Last!.HospitalConfirmation!.ConfirmedAt);
        Assert.DoesNotContain("approvedAtUtc", s.Ctx.Store.AuditLogs.Single(a => a.Action == AuditActions.ConsentFormCompleted).Details!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gio_de_xuat_phai_sau_khi_nguoi_benh_ky_khong_o_tuong_lai_va_phai_co_ly_do()
    {
        var (s, formId, _, signedAt) = await WaitingForm();
        var service = s.Ctx.CreateSigningTimeService();

        var beforePatient = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt.AddMinutes(-1), Reason), Ct);
        var future = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, s.Ctx.Clock.UtcNow.AddMinutes(1), Reason), Ct);
        var noReason = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt, "abc"), Ct);
        var first = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt, Reason), Ct);
        var second = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt, Reason), Ct);

        Assert.Contains("proposedAt", beforePatient.Error!.FieldErrors!.Keys);
        Assert.Contains("proposedAt", future.Error!.FieldErrors!.Keys);
        Assert.Contains("reason", noReason.Error!.FieldErrors!.Keys);
        Assert.True(first.IsSuccess, first.Error?.Message);
        Assert.Equal("signing_times.already_open", second.Error!.Code);
    }

    [Fact]
    public async Task Chi_nguoi_dang_den_luot_ky_moi_de_xuat_duoc()
    {
        var (s, formId, _, signedAt) = await WaitingForm();

        s.LogInAs(s.Kkb, SystemRoles.Nurse, Permissions.SigningTimePropose);
        var view = await s.Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct);
        var wrongRole = await s.Ctx.CreateSigningTimeService().CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt, Reason), Ct);
        s.LogInAs(s.Noi, SystemRoles.Receptionist, Permissions.SigningTimePropose);
        var otherDepartment = await s.Ctx.CreateSigningTimeService().CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt, Reason), Ct);

        Assert.False(view.Value.CanPropose);
        Assert.Equal("signing_times.not_your_turn", wrongRole.Error!.Code);
        Assert.Equal("signing_times.subject_not_found", otherDepartment.Error!.Code);
    }

    [Fact]
    public async Task Khong_tu_duyet_khong_duyet_ca_hai_buoc_truong_khoa_khac_khong_thay()
    {
        var (s, formId, staff, signedAt) = await WaitingForm();
        var created = await Propose(s, formId, signedAt);
        string[] both = [Permissions.SigningTimeApproveDepartment, Permissions.SigningTimeApprovePlanning];

        s.Ctx.CurrentUser.Permissions.UnionWith(both);
        var own = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        var noPermission = await NoPermission();
        LogInHead(s, s.Noi);
        var otherHead = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        var otherList = await s.Ctx.CreateSigningTimeService().ListAsync(true, Ct);
        LogInPlanning(s);
        var planningFirst = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        LogInApprover(s, s.Kkb, both);
        var first = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        var again = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);

        Assert.Equal("signing_times.own_request", own.Error!.Code);
        Assert.Equal("signing_times.forbidden", noPermission.Error!.Code);
        Assert.Equal("signing_times.not_found", otherHead.Error!.Code);
        Assert.Empty(otherList.Value);
        Assert.Equal("signing_times.forbidden", planningFirst.Error!.Code);
        Assert.True(first.IsSuccess, first.Error?.Message);
        Assert.False(first.Value.CanDecide);
        Assert.Equal("signing_times.same_approver", again.Error!.Code);
        Assert.NotEqual(staff.Id, s.Ctx.CurrentUser.UserId);

        async Task<Shared.Result<SigningTimeDto>> NoPermission()
        {
            s.LogInAs(s.Kkb, SystemRoles.Nurse, Permissions.SigningTimePropose);
            return await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        }
    }

    [Fact]
    public async Task Khong_duyet_phai_co_ly_do_nguoi_de_xuat_ky_theo_gio_thuc_hoac_de_xuat_lai()
    {
        var (s, formId, staff, signedAt) = await WaitingForm();
        var created = await Propose(s, formId, signedAt);
        LogInHead(s);
        var noReason = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(false, " "), Ct);
        var rejected = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(false, "Giờ này chưa đúng"), Ct);
        LogInAgain(s, staff, s.Kkb, SystemRoles.Receptionist);
        var view = await s.Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct);
        var again = await Propose(s, formId, signedAt.AddMinutes(5));
        var withdrawn = await s.Ctx.CreateSigningTimeService().WithdrawAsync(again.Id, Ct);
        var done = await Complete(s, formId);

        Assert.Contains("reason", noReason.Error!.FieldErrors!.Keys);
        Assert.Equal((SigningTimeStatus.Rejected, "Giờ này chưa đúng"), (rejected.Value.Status, rejected.Value.RejectReason));
        Assert.True(view.Value.CanPropose);
        Assert.Null(view.Value.Current);
        Assert.Equal(SigningTimeStatus.Closed, withdrawn.Value.Status);
        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Null(done.Value.Signatures.Single(x => x.Role == ConsentSignerRole.Hospital).ApprovedAtUtc);
    }

    [Fact]
    public async Task Nguoi_benh_ky_lai_sau_gio_duoc_duyet_thi_gio_do_khong_con_dung_duoc()
    {
        var (s, formId, staff, signedAt) = await WaitingForm();
        var created = await Propose(s, formId, signedAt.AddMinutes(5));
        await ApproveBoth(s, created.Id);
        LogInAgain(s, staff, s.Kkb, SystemRoles.Receptionist);
        Assert.True((await s.Service.ReturnToDraftAsync(formId, Ct)).IsSuccess);
        Assert.True((await s.Service.SubmitAsync(formId, Ct)).IsSuccess);
        await PatientSigns(s, formId);

        var outdated = await Complete(s, formId);
        await s.Ctx.CreateSigningTimeService().WithdrawAsync(created.Id, Ct);
        var done = await Complete(s, formId);

        Assert.Equal("signing_times.outdated", outdated.Error!.Code);
        Assert.True(done.IsSuccess, done.Error?.Message);
    }

    [Fact]
    public async Task Phieu_da_do_nguoi_khac_ky_thi_duyet_se_dong_de_xuat()
    {
        var (s, formId, _, signedAt) = await WaitingForm();
        var created = await Propose(s, formId, signedAt);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist, Permissions.SigningTimePropose);
        Assert.True((await Complete(s, formId)).IsSuccess);

        LogInHead(s);
        var decided = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);

        Assert.Equal("signing_times.subject_changed", decided.Error!.Code);
        Assert.Equal(SigningTimeStatus.Closed, Assert.Single(s.Ctx.Store.SigningTimeRequests).Status);
    }

    [Fact]
    public async Task Buoc_xac_nhan_trung_gian_dung_gio_duyet_va_buoc_sau_khong_duoc_som_hon()
    {
        var s = ConsentScenario.Create();
        var template = s.AddHospitalTemplate("CK-01", ConsentScenario.WithConsultantStep);
        var staff = s.LogInAs(s.Kkb, SystemRoles.Receptionist, Permissions.SigningTimePropose);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).Value;
        await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        await PatientSigns(s, form.Id);
        var signedAt = s.Ctx.Clock.UtcNow;
        s.Ctx.Clock.Advance(TimeSpan.FromHours(1));

        var created = await Propose(s, form.Id, signedAt.AddMinutes(20));
        await ApproveBoth(s, created.Id);
        LogInAgain(s, staff, s.Kkb, SystemRoles.Receptionist);
        var confirmed = await s.Signing.ConfirmStepAsync(form.Id, new("consultant", SignaturePng), Ct);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist, Permissions.SigningTimePropose);
        var view = await s.Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.ConsentForm, form.Id, Ct);
        await Complete(s, form.Id);

        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
        Assert.Equal("Người tư vấn (Consultant)", created.StepLabel);
        Assert.Equal(signedAt.AddMinutes(20), view.Value.EarliestAtUtc);
        var step = Assert.Single(s.Ctx.Pdf.Last!.StepConfirmations!)!;
        Assert.Equal(signedAt.AddMinutes(20), step.ConfirmedAt);
    }

    [Fact]
    public async Task Phieu_nhan_dinh_ky_voi_gio_duyet_mo_lai_thi_bo_gio_cu()
    {
        var s = ConsentScenario.Create();
        var nurse = s.LogInAs(s.Kkb, SystemRoles.Nurse, Permissions.AssessmentsRecord, Permissions.SigningTimePropose);
        var service = s.Ctx.CreateOutpatientAssessmentService();
        var created = await service.CreateAsync(new(s.Patient.Id, null, null, null, null), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        var id = created.Value.Id;
        var createdAt = s.Ctx.Clock.UtcNow;
        s.Ctx.Clock.Advance(TimeSpan.FromHours(2));
        var data = new JsonObject
        {
            ["fallUnsteady"] = "no", ["fallHistory"] = "no", ["fallWorried"] = "no", ["infectionSymptoms"] = "no", ["visitReason"] = "followUp",
            ["allergies"] = "yes", ["allergiesDetail"] = "Thuốc X (giả lập)", ["mentalStatusAppropriate"] = "yes", ["barrierLanguage"] = "no", ["barrierCognitive"] = "no",
            ["barrierSensory"] = "no", ["barrierReligious"] = "no", ["barrierCultural"] = "no", ["barrierMobility"] = "no",
            ["livingStatus"] = "withFamily", ["currentPain"] = "no", ["height"] = "160", ["weight"] = "55", ["nutritionGroup"] = "adult",
            ["adultWeightLossScore"] = "below5", ["adultAcuteIllnessScore"] = "no", ["nurseEduFall"] = "notNeeded", ["nurseEduWound"] = "notNeeded",
        };

        await SetLimits(s, 60);
        var overdue = await service.CompleteAsync(id, new(data, SignaturePng, false), Ct);
        var request = await Propose(s, id, createdAt.AddMinutes(15), SigningTimeSubject.Assessment);
        var waiting = await service.CompleteAsync(id, new(data, SignaturePng, false), Ct);
        await ApproveBoth(s, request.Id);
        LogInAgain(s, nurse, s.Kkb, SystemRoles.Nurse);
        var done = await service.CompleteAsync(id, new(data, SignaturePng, false), Ct);
        await service.PrintAsync(id, Ct);
        var printed = s.Ctx.Pdf.Last!;
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(30));
        await SetLimits(s, 0);
        var reopened = await service.ReopenAsync(id, new("Ghi nhầm cân nặng"), Ct);
        var tooEarly = await s.Ctx.CreateSigningTimeService().CreateAsync(new(SigningTimeSubject.Assessment, id, createdAt.AddMinutes(15), Reason), Ct);
        var resigned = await service.CompleteAsync(id, new(data, SignaturePng, false), Ct);

        Assert.Equal("signing_times.overdue", overdue.Error!.Code);
        Assert.True("signing_times.pending" == waiting.Error!.Code, string.Join(",", waiting.Error.FieldErrors?.Keys ?? []));
        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Equal((createdAt.AddMinutes(15), createdAt.AddHours(2)), (done.Value.ApprovedSigningAtUtc!.Value, done.Value.CompletedAtUtc!.Value));
        Assert.Equal(createdAt.AddMinutes(15), printed.HospitalConfirmation!.ConfirmedAt);
        Assert.Null(reopened.Value.ApprovedSigningAtUtc);
        Assert.Contains("proposedAt", tooEarly.Error!.FieldErrors!.Keys);
        Assert.Equal(OutpatientAssessmentStatus.Completed, resigned.Value.Status);
        Assert.Null(resigned.Value.ApprovedSigningAtUtc);
    }

    [Fact]
    public async Task Bao_cho_truong_khoa_roi_phong_KHTH_roi_nguoi_de_xuat()
    {
        var (s, formId, staff, signedAt) = await WaitingForm();
        s.Ctx.PushSender.IsEnabled = true;
        var head = s.Ctx.AddUser("truongkhoa.kkb", SystemRoles.DepartmentHead, departmentId: s.Kkb.Id);
        var otherHead = s.Ctx.AddUser("truongkhoa.noi", SystemRoles.DepartmentHead, departmentId: s.Noi.Id);
        var planning = s.Ctx.AddUser("khth", SystemRoles.DutyOffice, departmentId: s.Noi.Id);

        var created = await Propose(s, formId, signedAt);
        var toHead = Assert.Single(s.Ctx.DrainPushQueue());
        LogInHead(s);
        await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        var toPlanning = Assert.Single(s.Ctx.DrainPushQueue());
        LogInPlanning(s);
        await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);
        var toStaff = Assert.Single(s.Ctx.DrainPushQueue());

        Assert.Contains(head.Id, toHead.UserIds);
        Assert.DoesNotContain(otherHead.Id, toHead.UserIds);
        Assert.Contains(planning.Id, toPlanning.UserIds);
        Assert.Equal([staff.Id], toStaff.UserIds);
        Assert.All([toHead, toPlanning, toStaff], p => Assert.DoesNotContain(s.Patient.FullName, p.Payload.Title + p.Payload.Body, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Da_nhan_tin_Trao_doi_noi_bo_thi_khong_bao_dien_thoai_hai_lan()
    {
        var (s, formId, _, signedAt) = await WaitingForm();
        s.Ctx.PushSender.IsEnabled = true;
        var head = s.Ctx.AddUser("truongkhoa.kkb", SystemRoles.DepartmentHead, departmentId: s.Kkb.Id);
        var second = s.Ctx.AddUser("truongkhoa.hai", SystemRoles.DepartmentHead, departmentId: s.Kkb.Id);
        var planning = s.Ctx.AddUser("khth", SystemRoles.DutyOffice, departmentId: s.Noi.Id);
        s.Ctx.SigningTimeChat.Reaches.UnionWith([head.Id, planning.Id]);

        var created = await Propose(s, formId, signedAt);
        var others = Assert.Single(s.Ctx.DrainPushQueue()).UserIds;
        LogInHead(s);
        await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, null), Ct);

        Assert.Contains(second.Id, others);
        Assert.DoesNotContain(head.Id, others);
        Assert.DoesNotContain(s.Ctx.DrainPushQueue(), p => p.UserIds.Contains(planning.Id));
        Assert.Equal([SigningTimeStatus.PendingDepartment, SigningTimeStatus.PendingPlanning], s.Ctx.SigningTimeChat.Notified);
    }

    private static async Task SetLimits(ConsentScenario s, int limit, int backdate = 0) =>
        Assert.True((await s.Ctx.CreateSigningTimeSettingsService().UpdateAsync(new(limit, backdate), Ct)).IsSuccess);

    [Theory]
    [InlineData(180, true)]
    [InlineData(179, false)]
    [InlineData(0, true)]
    public async Task Qua_han_ky_thi_khong_ky_duoc_khong_gan_luot_thi_tinh_tu_luc_lap_phieu(int limit, bool canSign)
    {
        var (s, formId, _, _) = await WaitingForm();
        await SetLimits(s, limit);

        var view = (await s.Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct)).Value.Limit;
        var done = await Complete(s, formId);

        Assert.Equal(limit == 0 ? null : (!canSign, !canSign, false), view is null ? null : ((bool, bool, bool)?)(view.Overdue, view.Blocked, view.FromEncounter));
        Assert.Equal(canSign, done.IsSuccess);
        if (!canSign)
        {
            Assert.Equal("signing_times.overdue", done.Error!.Code);
            Assert.Contains("179 phút kể từ lúc lập phiếu", done.Error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormCompleted);
        }
    }

    [Fact]
    public async Task Qua_han_thi_phai_duyet_du_hai_buoc_moi_ky_duoc_kem_y_kien()
    {
        var (s, formId, staff, signedAt) = await WaitingForm();
        await SetLimits(s, 60);
        var created = await Propose(s, formId, signedAt.AddMinutes(10));
        LogInHead(s);
        var tooLong = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, new string('a', 501)), Ct);
        await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, "  Đồng ý, ca đông  "), Ct);
        LogInPlanning(s);
        var approved = await s.Ctx.CreateSigningTimeService().DecideAsync(created.Id, new(true, "ok"), Ct);
        LogInAgain(s, staff, s.Kkb, SystemRoles.Receptionist);
        var view = await s.Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct);
        var done = await Complete(s, formId);

        Assert.Contains("reason", tooLong.Error!.FieldErrors!.Keys);
        Assert.Equal(("Đồng ý, ca đông", "ok", (string?)null), (approved.Value.DepartmentNote, approved.Value.PlanningNote, approved.Value.RejectReason));
        Assert.Equal((true, false), (view.Value.Limit!.Overdue, view.Value.Limit.Blocked));
        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Equal(signedAt.AddMinutes(10), done.Value.Signatures.Single(x => x.Role == ConsentSignerRole.Hospital).ApprovedAtUtc);
        Assert.Contains(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.SigningTimeApproved && a.Details!.Contains("note", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(-10, false)]
    [InlineData(-5, true)]
    public async Task Han_ky_tinh_theo_gio_tiep_nhan_cua_luot_duoc_chon(int receivedOffset, bool canSign)
    {
        var (s, formId, _, _) = await WaitingForm();
        await SetLimits(s, 7);
        s.Ctx.TurnOnEncounters();
        // Lượt tiếp nhận mới hơn lúc lập phiếu (lập trên kiosk trước khi tiếp nhận).
        var received = s.Ctx.Clock.UtcNow.AddMinutes(receivedOffset).ToOffset(TimeSpan.FromHours(7));
        s.Ctx.EncounterSource.Add(s.Patient.PatientCode!, "TN-0001", received.DateTime, "Phòng khám 1", null);

        var view = (await s.Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct)).Value.Limit!;
        var done = await s.Signing.CompleteAsync(
            formId, new(SignaturePng, EncounterNo: "TN-0001", EncounterDate: DateOnly.FromDateTime(received.DateTime)), Ct);

        Assert.Equal((true, false), (view.Overdue, view.Blocked));
        Assert.True(canSign == done.IsSuccess, done.Error?.Message);
        if (!canSign)
        {
            Assert.Contains("kể từ lúc tiếp nhận", done.Error!.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Buoc_xac_nhan_trung_gian_cung_theo_han_ky()
    {
        var s = ConsentScenario.Create();
        var template = s.AddHospitalTemplate("CK-01", ConsentScenario.WithConsultantStep);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).Value;
        await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        await PatientSigns(s, form.Id);
        await SetLimits(s, 30);
        s.Ctx.Clock.Advance(TimeSpan.FromHours(1));

        var overdue = await s.Signing.ConfirmStepAsync(form.Id, new("consultant", SignaturePng), Ct);
        await SetLimits(s, 0);
        var confirmed = await s.Signing.ConfirmStepAsync(form.Id, new("consultant", SignaturePng), Ct);

        Assert.Equal("signing_times.overdue", overdue.Error!.Code);
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
    }

    [Fact]
    public async Task Gio_de_xuat_khong_lui_qua_so_phut_quan_tri_dat()
    {
        var (s, formId, _, signedAt) = await WaitingForm();
        await SetLimits(s, 0, backdate: 30);
        var service = s.Ctx.CreateSigningTimeService();
        var now = s.Ctx.Clock.UtcNow;

        var view = await service.GetForSubjectAsync(SigningTimeSubject.ConsentForm, formId, Ct);
        var tooFar = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt, Reason), Ct);
        var allowed = await service.CreateAsync(new(SigningTimeSubject.ConsentForm, formId, now.AddMinutes(-30), Reason), Ct);

        Assert.Equal((30, SigningTimeRequest.ToMinute(now.AddMinutes(-30))), (view.Value.BackdateMinutes, view.Value.EarliestAtUtc!.Value));
        Assert.Contains("30 phút", tooFar.Error!.FieldErrors!["proposedAt"][0], StringComparison.Ordinal);
        Assert.True(allowed.IsSuccess, allowed.Error?.Message);
    }

    [Theory]
    [InlineData(null, 0, "limitMinutes")]
    [InlineData(-1, 0, "limitMinutes")]
    [InlineData(0, 43201, "backdateMinutes")]
    [InlineData(0, null, "backdateMinutes")]
    public async Task Tham_so_ngoai_khoang_thi_khong_luu(int? limit, int? backdate, string field)
    {
        var s = ConsentScenario.Create();
        var service = s.Ctx.CreateSigningTimeSettingsService();

        var result = await service.UpdateAsync(new(limit, backdate), Ct);

        Assert.Contains(field, result.Error!.FieldErrors!.Keys);
        Assert.Equal(new SigningTimeSettingsDto(0, 0, null), await service.GetAsync(Ct));
    }
}
