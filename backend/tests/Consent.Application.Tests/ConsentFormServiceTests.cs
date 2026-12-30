using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Shared;

namespace Consent.Application.Tests;

public sealed class ConsentFormServiceTests
{
    private static ConsentScenario Setup() => ConsentScenario.Create();

    private static JsonObject CompleteCk01() => ConsentScenario.CompleteCk01();

    [Fact]
    public async Task Create_UsesPublishedVersion_NumbersTheForm_AndPrefillsFromPatient()
    {
        var s = Setup();
        s.LogIn(s.Kkb);

        var result = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var form = result.Value;
        Assert.Equal(ConsentFormStatus.Draft, form.Status);
        Assert.Matches("^PDT-2026-\\d{6}$", form.FormNo);
        Assert.Equal(s.Ck01.PublishedVersion!.Id, form.TemplateVersionId);
        Assert.Equal(s.Kkb.Id, form.DepartmentId);
        Assert.Equal("GD4790000000125", form.Data["insuranceNumber"]!.GetValue<string>());
        Assert.True(form.Actions.CanEdit);
    }

    [Fact]
    public async Task Draft_ForPatientWithLegacyInsuranceNumber_CarriesNotice_UntilSubmitted()
    {
        var s = Setup();
        s.LogIn(s.Kkb);

        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        await s.Service.UpdateAsync(form.Id, new(CompleteCk01(), ConsentSignerKind.Patient, null), CancellationToken.None);
        var submitted = await s.Service.SubmitAsync(form.Id, CancellationToken.None);

        Assert.Equal([HealthInsuranceNumber.LegacyNotice], form.Notices);
        Assert.Empty(submitted.Value.Notices);
    }

    [Fact]
    public async Task Draft_ForPatientWithNewInsuranceNumber_HasNoNotice()
    {
        var s = Setup();
        s.Patient.Update(
            new PatientDetails(
                "Phạm Thị Dung (giả lập)", new DateOnly(1988, 4, 5), Gender.Female, "036188000125", null, null,
                "Số 9 Đường Thử Nghiệm", null, "0900000125", "Kinh", null, "Việt Nam", "GD479036188000125", "BN000125"),
            s.Ctx.Clock.UtcNow);
        s.LogIn(s.Kkb);

        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;

        Assert.Equal("GD479036188000125", form.Data["insuranceNumber"]!.GetValue<string>());
        Assert.Empty(form.Notices);
    }

    [Fact]
    public async Task Create_OutpatientInformation_PrefillsEthnicityOccupationAndAddresses()
    {
        var s = Setup();
        var template = s.AddHospitalTemplate("TTNB-NGOAITRU");
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);

        var form = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), CancellationToken.None)).Value;

        Assert.Equal("Kinh", form.Data["ethnicity"]!.GetValue<string>());
        Assert.Equal("Số 9 Đường Thử Nghiệm", form.Data["permanentAddress"]!.GetValue<string>());
        // Chưa có chỗ ở hiện nay: dùng địa chỉ thường trú.
        Assert.Equal("Số 9 Đường Thử Nghiệm", form.Data["currentAddress"]!.GetValue<string>());
        // Hồ sơ chưa có nghề nghiệp: để trống cho người khai điền.
        Assert.Null(form.Data["occupation"]);
    }

    [Fact]
    public async Task Form_KeepsItsTemplateVersion_WhenANewVersionIsPublished()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var version1 = s.Ck01.PublishedVersion!;
        var before = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None);

        // Phiên bản 2 đổi tiêu đề rồi được phát hành (phiên bản 1 chuyển sang ngừng dùng).
        var definition = JsonNode.Parse(version1.ContentJson)!.AsObject();
        definition["title"] = "Giấy cam kết (phiên bản 2)";
        var draft = s.Ck01.CreateDraftFromLatest(s.Ctx.Clock.UtcNow);
        s.Ck01.UpdateDraft(draft.VersionNo, definition.ToJsonString(), s.Ctx.Clock.UtcNow);
        s.Ck01.Publish(draft.VersionNo, s.Ctx.Clock.UtcNow);

        var reopened = await s.Service.GetAsync(before.Value.Id, CancellationToken.None);
        var after = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None);

        Assert.Equal(TemplateVersionStatus.Retired, version1.Status);
        Assert.Equal(version1.Id, reopened.Value.TemplateVersionId);
        Assert.Equal(1, reopened.Value.TemplateVersionNo);
        Assert.NotEqual("Giấy cam kết (phiên bản 2)", reopened.Value.Definition.Title);
        Assert.Equal(2, after.Value.TemplateVersionNo);
        Assert.Equal("Giấy cam kết (phiên bản 2)", after.Value.Definition.Title);
    }

    [Fact]
    public async Task Create_ForAnotherDepartment_IsVisibleToCreatorAndThatDepartment_NotToOthers()
    {
        var s = Setup();
        var other = s.Ctx.AddDepartment("NGOAI", "Khoa Ngoại");
        s.LogIn(s.Kkb);

        // Tiếp đón (khoa Khám bệnh) lập phiếu cho khoa Nội, nơi điều dưỡng sẽ xác nhận.
        var created = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, s.Noi.Id), CancellationToken.None);
        var byCreator = await s.Service.GetAsync(created.Value.Id, CancellationToken.None);
        s.LogIn(s.Noi);
        var byTargetDepartment = await s.Service.GetAsync(created.Value.Id, CancellationToken.None);
        s.LogIn(other);
        var byOtherDepartment = await s.Service.GetAsync(created.Value.Id, CancellationToken.None);

        Assert.Equal(s.Noi.Id, created.Value.DepartmentId);
        Assert.True(byCreator.IsSuccess);
        Assert.True(byTargetDepartment.IsSuccess);
        Assert.Equal(ErrorType.NotFound, byOtherDepartment.Error!.Type);
    }

    [Fact]
    public async Task Create_ForInactiveDepartment_IsRejected()
    {
        var s = Setup();
        var closed = s.Ctx.AddDepartment("DONG", "Khoa đã đóng", active: false);
        s.LogIn(s.Kkb);

        var result = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, closed.Id), CancellationToken.None);

        Assert.Contains("departmentId", result.Error!.FieldErrors!.Keys);
    }

    // Quyết định 164: hồ sơ ngưng sử dụng không lập phiếu mới; hồ sơ đã có phiếu không xóa được.
    [Fact]
    public async Task InactivePatient_CannotGetNewForms_AndAPatientWithFormsCannotBeDeleted()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        Assert.True((await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).IsSuccess);
        var patients = s.Ctx.CreatePatientService();

        var deleted = await patients.DeleteAsync(s.Patient.Id, new("Thử xóa"), CancellationToken.None);
        Assert.True((await patients.DeactivateAsync(s.Patient.Id, new("Hồ sơ trùng"), CancellationToken.None)).IsSuccess);
        var single = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None);
        var batch = await s.Service.CreateBundleAsync(new(s.Patient.Id, [s.Ck01.Id, Guid.CreateVersion7()], null), CancellationToken.None);

        Assert.Equal("patients.has_forms", deleted.Error?.Code);
        Assert.Equal("patients.inactive", single.Error?.Code);
        Assert.Equal("patients.inactive", batch.Error?.Code);
        Assert.Single(s.Ctx.Store.ConsentForms);
    }

    [Fact]
    public async Task Forms_OfOtherDepartments_AreInvisible()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;

        s.LogIn(s.Noi);
        var fromOtherDepartment = await s.Service.GetAsync(form.Id, CancellationToken.None);
        var listOther = await s.Service.SearchAsync(new ConsentFormQuery(), CancellationToken.None);

        s.LogIn(s.Noi, Permissions.ScopeAllDepartments);
        var hospitalWide = await s.Service.GetAsync(form.Id, CancellationToken.None);
        var listAll = await s.Service.SearchAsync(new ConsentFormQuery(), CancellationToken.None);

        Assert.Equal(ErrorType.NotFound, fromOtherDepartment.Error!.Type);
        Assert.Equal(0, listOther.TotalCount);
        Assert.True(hospitalWide.IsSuccess);
        Assert.Equal(1, listAll.TotalCount);
        Assert.Contains(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormViewed && a.EntityId == form.Id.ToString());
    }

    // Quyết định 197: khung chép thông tin ở danh sách phiếu cùng phạm vi khoa như xem phiếu, nhật ký ghi hành động riêng.
    [Fact]
    public async Task OpeningAForm_ToCopyItsInformation_IsAuditedSeparately_AndKeepsTheDepartmentScope()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        await s.Service.UpdateAsync(form.Id, new(CompleteCk01(), ConsentSignerKind.Patient, null), CancellationToken.None);
        IEnumerable<AuditLog> Entries(string action) => s.Ctx.Store.AuditLogs.Where(a => a.Action == action && a.EntityId == form.Id.ToString());

        var opened = await s.Service.GetForCopyAsync(form.Id, CancellationToken.None);

        Assert.Equal(form.FormNo, opened.Value.FormNo);
        Assert.Equal("036188000125", opened.Value.Patient.CitizenId);
        Assert.Equal("GD4790000000125", opened.Value.Data["insuranceNumber"]!.GetValue<string>());
        var entry = Assert.Single(Entries("ConsentForms.CopyOpened"));
        Assert.Equal(s.Ctx.CurrentUser.UserId, entry.UserId);
        // Chỉ ghi lần mở: không ghi nội dung phiếu, không ghi thêm một lần xem.
        Assert.Null(entry.Details);
        Assert.Empty(Entries(AuditActions.ConsentFormViewed));

        s.LogIn(s.Noi);
        var fromOtherDepartment = await s.Service.GetForCopyAsync(form.Id, CancellationToken.None);

        Assert.Equal(ErrorType.NotFound, fromOtherDepartment.Error!.Type);
        Assert.Single(Entries("ConsentForms.CopyOpened"));
    }

    private static PatientDetails Profile(string fullName, string citizenId, string? patientCode) => new(
        fullName, new DateOnly(1988, 4, 5), Gender.Female, citizenId, null, new DateOnly(2022, 6, 15),
        "Số 9 Đường Thử Nghiệm", null, "0900000125", "Kinh", null, "Việt Nam", "GD4790000000125", patientCode);

    /// <summary>
    /// Phiếu đã trình ký: thông tin chép là thông tin trên phiếu (đã đóng băng), riêng mã người bệnh theo hồ sơ hiện nay. Ngày cấp CCCD
    /// chỉ có khi số CCCD của hồ sơ vẫn là số trên phiếu.
    /// </summary>
    [Theory]
    [InlineData("036188000125", true)]
    [InlineData("036188000999", false)]
    public async Task CopyInformation_OfASubmittedForm_KeepsWhatIsOnTheForm_WithTheCurrentPatientCode(string citizenIdNow, bool hasIssueDate)
    {
        var s = Setup();
        s.LogIn(s.Kkb, Permissions.PatientsRead);
        s.Patient.Update(Profile("Phạm Thị Dung (giả lập)", "036188000125", null), s.Ctx.Clock.UtcNow);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        await s.Service.UpdateAsync(form.Id, new(CompleteCk01(), ConsentSignerKind.Patient, null), CancellationToken.None);
        Assert.True((await s.Service.SubmitAsync(form.Id, CancellationToken.None)).IsSuccess);

        s.Patient.Update(Profile("Phạm Thị Dung sửa sau (giả lập)", citizenIdNow, "BN000999"), s.Ctx.Clock.UtcNow);
        var copy = (await s.Service.GetForCopyAsync(form.Id, CancellationToken.None)).Value;

        Assert.Equal(ConsentFormStatus.PendingSignature, copy.Status);
        Assert.Equal("Phạm Thị Dung (giả lập)", copy.Patient.FullName);
        Assert.Equal("036188000125", copy.Patient.CitizenId);
        Assert.Equal("BN000999", copy.Patient.PatientCode);
        Assert.Equal(hasIssueDate ? new DateOnly(2022, 6, 15) : null, copy.CitizenIdIssueDate);
    }

    // Người xem được phiếu mà không xem được hồ sơ người bệnh (vai trò Quản lý mẫu phiếu) thì không có ngày cấp CCCD.
    [Fact]
    public async Task CopyInformation_LeavesOutTheCardIssueDate_ForThoseWhoCannotReadPatientProfiles()
    {
        var s = Setup();
        s.LogIn(s.Kkb, Permissions.PatientsRead);
        s.Patient.Update(Profile("Phạm Thị Dung (giả lập)", "036188000125", null), s.Ctx.Clock.UtcNow);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        Assert.NotNull((await s.Service.GetForCopyAsync(form.Id, CancellationToken.None)).Value.CitizenIdIssueDate);

        s.LogInAs(s.Kkb, SystemRoles.TemplateManager);

        Assert.Null((await s.Service.GetForCopyAsync(form.Id, CancellationToken.None)).Value.CitizenIdIssueDate);
    }

    [Fact]
    public async Task CopyInformation_LeavesOutAnswersThatTheFormNoLongerShows()
    {
        var s = Setup();
        var template = s.AddHospitalTemplate("QT-KNGT-BM03");
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), CancellationToken.None)).Value;
        var data = form.Data.DeepClone().AsObject();
        data["nationality"] = "vietnam";
        data["nationalityOther"] = "Quốc tịch giả lập";
        await s.Service.UpdateAsync(form.Id, new(data, ConsentSignerKind.Patient, null), CancellationToken.None);

        var copy = (await s.Service.GetForCopyAsync(form.Id, CancellationToken.None)).Value;

        Assert.Equal("vietnam", copy.Data["nationality"]!.GetValue<string>());
        Assert.False(copy.Data.ContainsKey("nationalityOther"));
        // Trang sửa phiếu nháp thì vẫn giữ câu trả lời đang ẩn, để đổi lựa chọn lại là còn.
        Assert.True((await s.Service.GetAsync(form.Id, CancellationToken.None)).Value.Data.ContainsKey("nationalityOther"));
    }

    // Quyết định 41: tài khoản thuộc nhiều khoa thấy phiếu của mọi khoa của mình, không thấy phiếu khoa khác.
    [Fact]
    public async Task User_WithSeveralDepartments_SeesFormsOfEachOfThem_ButNotOfOtherDepartments()
    {
        var s = Setup();
        var ngoai = s.Ctx.AddDepartment("NGOAI", "Khoa Ngoại");
        s.LogIn(s.Noi);
        var noiForm = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        s.LogIn(s.Kkb);
        var kkbForm = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;

        s.LogIn(ngoai);
        s.Ctx.CurrentUser.AdditionalDepartmentIds.Add(s.Noi.Id);
        var list = await s.Service.SearchAsync(new ConsentFormQuery(), CancellationToken.None);
        var noiDetail = await s.Service.GetAsync(noiForm.Id, CancellationToken.None);
        var kkbDetail = await s.Service.GetAsync(kkbForm.Id, CancellationToken.None);
        var filteredToKkb = await s.Service.SearchAsync(new ConsentFormQuery() with { DepartmentId = s.Kkb.Id }, CancellationToken.None);

        Assert.Equal([noiForm.Id], list.Items.Select(i => i.Id));
        Assert.True(noiDetail.IsSuccess);
        Assert.Equal(ErrorType.NotFound, kkbDetail.Error!.Type);
        Assert.Equal(0, filteredToKkb.TotalCount);
    }

    /// <summary>
    /// Quyết định 130: PDF in số phiếu ở dòng "Ký chung một lần cho N phiếu: …" bằng gạch nối không ngắt dòng U+2011. Số phiếu chép
    /// từ đó vào ô tìm kiếm (hay gõ bằng gạch ngang, dấu trừ, gạch toàn khổ) vẫn ra đúng phiếu đó.
    /// </summary>
    [Theory]
    [InlineData("PDT-2026-000008")]
    [InlineData("PDT\u20102026\u2010000008")]
    [InlineData("PDT\u20112026\u2011000008")]
    [InlineData("PDT\u20122026\u2012000008")]
    [InlineData("PDT\u20132026\u2013000008")]
    [InlineData("PDT\u20142026\u2014000008")]
    [InlineData("PDT\u20152026\u2015000008")]
    [InlineData("PDT\u22122026\u2212000008")]
    [InlineData("PDT\uFE632026\uFE63000008")]
    [InlineData("PDT\uFF0D2026\uFF0D000008")]
    [InlineData(" PDT\u20112026\u2013000008 ")]
    public async Task Search_FormNumberWithAnyKindOfDash_FindsThatForm(string keyword)
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var created = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            created.Add((await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value.Id);
        }

        var found = await s.Service.SearchAsync(new ConsentFormQuery(Keyword: keyword), CancellationToken.None);

        Assert.Equal("PDT-2026-000008", s.Ctx.Store.ConsentForms.Single(f => f.Id == created[^1]).FormNo);
        Assert.Equal([created[^1]], found.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task Submit_Incomplete_ReturnsFieldErrors_AndStaysDraft()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;

        var result = await s.Service.SubmitAsync(form.Id, CancellationToken.None);

        Assert.Equal("consent_forms.incomplete", result.Error!.Code);
        Assert.Contains("examType", result.Error!.FieldErrors!.Keys);
        Assert.Contains("acknowledged", result.Error!.FieldErrors!.Keys);
        Assert.Equal(ConsentFormStatus.Draft, s.Ctx.Store.ConsentForms.Single().Status);
    }

    [Fact]
    public async Task Submit_Complete_FreezesPatientInfo_ThenOnlyReturnOrCancelAllowed()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var service = s.Service;
        var form = (await service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        await service.UpdateAsync(form.Id, new(CompleteCk01(), ConsentSignerKind.Patient, null), CancellationToken.None);

        var submitted = await service.SubmitAsync(form.Id, CancellationToken.None);
        // Hồ sơ đổi sau khi trình ký không làm thay đổi nội dung đem ký.
        s.Patient.Update(
            new PatientDetails(
                "Tên đã đổi (giả lập)", new DateOnly(1988, 4, 5), Gender.Female, "036188000125", null, null,
                "Địa chỉ mới", null, "0900000125", "Kinh", null, "Việt Nam", "GD4790000000125", "BN000125"),
            s.Ctx.Clock.UtcNow);
        var reloaded = await service.GetAsync(form.Id, CancellationToken.None);
        var edit = await service.UpdateAsync(form.Id, new(CompleteCk01(), ConsentSignerKind.Patient, null), CancellationToken.None);

        Assert.Equal(ConsentFormStatus.PendingSignature, submitted.Value.Status);
        Assert.Equal("Phạm Thị Dung (giả lập)", reloaded.Value.Patient.FullName);
        Assert.Equal(
            new ConsentFormActions(false, false, true, true, CanStartSigning: true, CanConfirmStep: false, CanConfirm: false, CanRevoke: false, CanReplace: false),
            reloaded.Value.Actions);
        Assert.Equal("consent_forms.invalid_status", edit.Error!.Code);

        var back = await service.ReturnToDraftAsync(form.Id, CancellationToken.None);
        Assert.Equal(ConsentFormStatus.Draft, back.Value.Status);
        Assert.Equal("Tên đã đổi (giả lập)", back.Value.Patient.FullName);
    }

    [Fact]
    public async Task Representative_MustBelongToPatient_AndIsShownAsSigner()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var service = s.Service;
        var form = (await service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;

        var stranger = await service.UpdateAsync(
            form.Id, new(CompleteCk01(), ConsentSignerKind.Representative, Guid.NewGuid()), CancellationToken.None);
        var spouse = await service.UpdateAsync(
            form.Id, new(CompleteCk01(), ConsentSignerKind.Representative, s.Patient.Representatives.Single().Id), CancellationToken.None);

        Assert.Contains("representativeId", stranger.Error!.FieldErrors!.Keys);
        Assert.Equal("Phạm Văn Chồng (giả lập)", spouse.Value.Representative!.FullName);
        Assert.Equal(RepresentativeRelationship.Spouse, spouse.Value.Representative.Relationship);
        Assert.Equal(spouse.Value.Representative, (await service.GetForCopyAsync(form.Id, CancellationToken.None)).Value.Representative);
    }

    [Fact]
    public async Task Draft_ShowsMorseScore_AndIssues()
    {
        var s = Setup();
        s.LogIn(s.Noi);
        var service = s.Service;
        var form = (await service.CreateAsync(new(s.Patient.Id, s.Tn01.Id, null), CancellationToken.None)).Value;
        var data = new JsonObject
        {
            ["assessmentReason"] = "initial",
            ["morseFallHistory"] = "yes",
            ["morseSecondaryDiagnosis"] = "yes",
            ["morseAmbulatoryAid"] = "crutches",
            ["morseIntravenous"] = "no",
            ["morseGait"] = "normal",
            ["morseMentalStatus"] = "oriented",
            ["measuresStandard"] = new JsonArray("callBell", "lowBed"),
        };

        var saved = await service.UpdateAsync(form.Id, new(data, ConsentSignerKind.Patient, null), CancellationToken.None);

        Assert.Equal(55, saved.Value.Scores["morseTotal"].Total);
        Assert.Equal("Nguy cơ cao", saved.Value.Scores["morseTotal"].LevelLabel);
        Assert.Equal(55, (await service.GetForCopyAsync(form.Id, CancellationToken.None)).Value.Scores["morseTotal"].Total);
        Assert.Equal(["measuresHigh", "measuresMedium", "reassessAt"], saved.Value.Issues.Keys.Order());
    }

    [Fact]
    public async Task Cancel_RequiresReason()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var service = s.Service;
        var form = (await service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;

        var noReason = await service.CancelAsync(form.Id, new(" "), CancellationToken.None);
        var cancelled = await service.CancelAsync(form.Id, new("Lập nhầm mẫu phiếu"), CancellationToken.None);
        var again = await service.CancelAsync(form.Id, new("Lập nhầm mẫu phiếu"), CancellationToken.None);

        Assert.Contains("reason", noReason.Error!.FieldErrors!.Keys);
        Assert.Equal(ConsentFormStatus.Cancelled, cancelled.Value.Status);
        Assert.Equal("Lập nhầm mẫu phiếu", cancelled.Value.CancelReason);
        Assert.Equal("consent_forms.invalid_status", again.Error!.Code);
    }

    [Fact]
    public async Task Create_WithUnpublishedTemplate_IsRejected()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        s.Ck01.Retire(1, s.Ctx.Clock.UtcNow);

        var result = await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None);

        Assert.Contains("templateId", result.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Submit_KeepsOnlyVisibleContent()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var service = s.Service;
        var form = (await service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        var data = new JsonObject { ["examType"] = "service", ["insuranceNumber"] = "GD4790000000125", ["acknowledged"] = true };

        var draft = await service.UpdateAsync(form.Id, new(data, ConsentSignerKind.Patient, null), CancellationToken.None);
        var submitted = await service.SubmitAsync(form.Id, CancellationToken.None);

        Assert.NotNull(draft.Value.Data["insuranceNumber"]);
        Assert.Null(submitted.Value.Data["insuranceNumber"]);
        Assert.Equal("service", submitted.Value.Data["examType"]!.GetValue<string>());
    }

    [Fact]
    public async Task Pdf_IsPreviewUntilCompleted_PrintsOnlyVisibleFields_AndIsAudited()
    {
        var s = Setup();
        s.LogIn(s.Kkb);
        var service = s.Service;
        var form = (await service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), CancellationToken.None)).Value;
        var data = new JsonObject { ["examType"] = "service", ["insuranceNumber"] = "GD4790000000125", ["acknowledged"] = true };
        await service.UpdateAsync(form.Id, new(data, ConsentSignerKind.Patient, null), CancellationToken.None);

        var pdf = await service.GetPdfAsync(form.Id, CancellationToken.None);

        Assert.Equal($"{form.FormNo}.pdf", pdf.Value.FileName);
        var printed = s.Ctx.Pdf.Last!;
        Assert.False(printed.IsFinal);
        Assert.Null(printed.Data["insuranceNumber"]);
        Assert.Equal("CK-01", printed.TemplateCode);
        Assert.Equal("Khoa Khám bệnh", printed.DepartmentName);
        Assert.Contains(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormPdfViewed);
    }
}
