using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Consent.Application.ConsentForms;
using Consent.Application.Kiosk;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Quyết định 132: người bệnh điểm chỉ thay chữ ký trong phiên ký nhân viên mở ngay trên máy của mình ("Ký trên điện thoại"),
/// khi máy chủ bật công tắc riêng của chế độ ký. Người đại diện, và phiên ký mở bằng mã QR trên điện thoại của người bệnh, chỉ
/// ký tay. Ảnh vân tay trong test là ảnh tổng hợp (giả lập), không phải vân tay thật.
/// </summary>
public sealed class SigningFingerprintTests
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";

    private static readonly CancellationToken Ct = CancellationToken.None;

    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    private static readonly byte[] FingerprintBytes = TestPng.Fingerprint();

    private static readonly string FingerprintPng = Convert.ToBase64String(FingerprintBytes);

    private static FingerprintSignatureRequest LeftThumb(string? image = null) =>
        new(image ?? "data:image/png;base64," + FingerprintPng, "LeftThumb", FingerprintConsentTexts.Current.Version);

    /// <summary>Tiếp đón Khoa Khám bệnh lập và trình ký một phiếu CK-01; máy chủ bật điểm chỉ cho chế độ ký nếu không nói khác.</summary>
    private static async Task<(ConsentScenario S, Guid FormId)> PendingCk01(
        ConsentSignerKind signer = ConsentSignerKind.Patient, bool enabled = true)
    {
        var s = ConsentScenario.Create();
        s.Ctx.SigningFingerprint.Enabled = enabled;
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        var representativeId = signer == ConsentSignerKind.Representative ? s.Patient.Representatives.Single().Id : (Guid?)null;
        Assert.True((await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), signer, representativeId), Ct)).IsSuccess);
        var submitted = await s.Service.SubmitAsync(form.Id, Ct);
        Assert.True(submitted.IsSuccess, submitted.Error?.Message);
        return (s, form.Id);
    }

    /// <summary>Nhân viên mở phiên ký trên máy của mình rồi đưa máy cho người ký (yêu cầu sau đó dùng token phiên ký).</summary>
    private static async Task<SigningSessionDto> OpenOnStaffDevice(ConsentScenario s, Guid formId)
    {
        var session = await s.Signing.StartSigningAsync(formId, Ct);
        Assert.True(session.IsSuccess, session.Error?.Message);
        s.UseSigningToken();
        return session.Value;
    }

    private static Task<Result<PatientSignatureResultDto>> Fingerprints(
        ConsentScenario s, Guid formId, FingerprintSignatureRequest? fingerprint = null, string? image = null) =>
        s.Signing.SignAsPatientAsync(formId, new(ConsentDecision.Agreed, image, Statement, null, fingerprint ?? LeftThumb()), Ct);

    /// <summary>
    /// Bộ hai mẫu thật của bệnh viện (BM02 chỉ ký xác nhận; TUVAN-CONGTT hỏi Đồng ý/Không đồng ý), cả hai đã trình ký cho cùng
    /// một người ký.
    /// </summary>
    private static async Task<(ConsentScenario S, Guid BundleId, Guid Bm02Id, Guid TuvanId)> PendingBundle(
        ConsentSignerKind signer = ConsentSignerKind.Patient, bool enabled = true)
    {
        var s = ConsentScenario.Create();
        s.Ctx.SigningFingerprint.Enabled = enabled;
        ConsentTemplate bm02 = s.AddHospitalTemplate("QT-KNGT-BM02");
        ConsentTemplate tuvan = s.AddHospitalTemplate("TUVAN-CONGTT", ConsentScenario.WithConsultantStep);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var created = await s.Service.CreateBundleAsync(new(s.Patient.Id, [bm02.Id, tuvan.Id], null), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        var bm02Id = created.Value.Forms.Single(f => f.TemplateId == bm02.Id).Id;
        var tuvanId = created.Value.Forms.Single(f => f.TemplateId == tuvan.Id).Id;
        var representativeId = signer == ConsentSignerKind.Representative ? s.Patient.Representatives.Single().Id : (Guid?)null;
        Assert.True((await s.Service.UpdateAsync(
            bm02Id,
            new(new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "GD4790000000125" }, signer, representativeId),
            Ct)).IsSuccess);
        Assert.True((await s.Service.UpdateAsync(tuvanId, new([], signer, representativeId), Ct)).IsSuccess);
        foreach (var id in new[] { bm02Id, tuvanId })
        {
            var submitted = await s.Service.SubmitAsync(id, Ct);
            Assert.True(submitted.IsSuccess, submitted.Error?.Message);
        }

        return (s, created.Value.BundleId, bm02Id, tuvanId);
    }

    private static async Task<BundleSigningSessionDto> OpenBundleOnStaffDevice(ConsentScenario s, Guid bundleId)
    {
        var session = await s.Signing.StartBundleSigningAsync(bundleId, Ct);
        Assert.True(session.IsSuccess, session.Error?.Message);
        s.UseSigningToken();
        return session.Value;
    }

    private static Task<Result<BundlePatientSignatureResultDto>> FingerprintsBundle(
        ConsentScenario s, Guid tuvanId, FingerprintSignatureRequest? fingerprint = null, string? image = null) =>
        s.Signing.SignBundleAsPatientAsync(
            new(image, Statement, new Dictionary<Guid, ConsentDecision> { [tuvanId] = ConsentDecision.Agreed }, null, fingerprint ?? LeftThumb()),
            Ct);

    private static void AssertField<T>(Result<T> result, string field, string message)
    {
        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal([message], result.Error!.FieldErrors![field]);
    }

    private static void AssertRule<T>(Result<T> result, string code, string message)
    {
        Assert.Equal(ErrorType.BusinessRule, result.Error?.Type);
        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(message, result.Error.Message);
    }

    [Fact]
    public async Task StartSigning_OffersFingerprint_OnlyWhenItsOwnSwitchIsOn_AndThePatientSignsThemselves()
    {
        var (s, formId) = await PendingCk01(enabled: false);
        // Công tắc của kiosk không bật điểm chỉ cho chế độ ký.
        s.Ctx.KioskFingerprint.Enabled = true;
        var off = (await s.Signing.StartSigningAsync(formId, Ct)).Value;
        var offClaims = s.Ctx.Tokens.LastSigningClaims!;
        s.Ctx.SigningFingerprint.Enabled = true;
        var on = (await s.Signing.StartSigningAsync(formId, Ct)).Value;

        var (r, byRepresentative) = await PendingCk01(ConsentSignerKind.Representative);
        var representative = (await r.Signing.StartSigningAsync(byRepresentative, Ct)).Value;

        Assert.Null(off.Fingerprint);
        // Phiên ký nhân viên mở trên máy của mình luôn được đánh dấu trong token, dù công tắc đang bật hay tắt.
        Assert.True(offClaims.OnDevice);
        Assert.NotNull(on.Fingerprint);
        Assert.Equal("1", on.Fingerprint.ConsentVersion);
        Assert.Equal("Đồng ý lấy dấu vân tay để điểm chỉ", on.Fingerprint.ConsentTitle);
        Assert.Equal(FingerprintConsentTexts.Current.Paragraphs, on.Fingerprint.ConsentParagraphs);
        Assert.Equal(6, on.Fingerprint.ConsentParagraphs.Count);
        Assert.Null(representative.Fingerprint);
        Assert.True(r.Ctx.Tokens.LastSigningClaims!.OnDevice);
    }

    [Fact]
    public async Task StartBundleSigning_OffersFingerprint_OnlyWhenEveryFormIsSignedByThePatient()
    {
        var (s, bundleId, _, _) = await PendingBundle(enabled: false);
        var off = (await s.Signing.StartBundleSigningAsync(bundleId, Ct)).Value;
        s.Ctx.SigningFingerprint.Enabled = true;
        var on = (await s.Signing.StartBundleSigningAsync(bundleId, Ct)).Value;

        var (r, representativeBundle, _, _) = await PendingBundle(ConsentSignerKind.Representative);
        var representative = (await r.Signing.StartBundleSigningAsync(representativeBundle, Ct)).Value;

        Assert.Null(off.Fingerprint);
        Assert.Equal("1", on.Fingerprint?.ConsentVersion);
        Assert.Equal(FingerprintConsentTexts.Current.Paragraphs, on.Fingerprint!.ConsentParagraphs);
        Assert.True(s.Ctx.Tokens.LastSigningClaims!.OnDevice);
        Assert.Equal(2, representative.FormIds.Count);
        Assert.Null(representative.Fingerprint);
        Assert.True(r.Ctx.Tokens.LastSigningClaims!.OnDevice);
    }

    [Fact]
    public async Task PatientFingerprint_SignsAStaffCreatedForm_WithTheSameGrayImage_FingerAndConsentVersion()
    {
        var (s, formId) = await PendingCk01();
        await OpenOnStaffDevice(s, formId);

        var signed = await Fingerprints(s, formId);

        Assert.True(signed.IsSuccess, signed.Error?.Message);
        Assert.Equal(ConsentDecision.Agreed, signed.Value.Decision);
        var stored = s.Ctx.Store.ConsentForms.Single(f => f.Id == formId);
        var signature = stored.PatientSignature!;
        Assert.Null(stored.KioskIdentity);
        Assert.Equal(ConsentSignerRole.Patient, signature.Role);
        Assert.Equal(ConsentSignatureMethod.Fingerprint, signature.Method);
        Assert.Equal(FingerPosition.LeftThumb, signature.Finger);
        Assert.Equal("1", signature.FingerprintConsentVersion);
        Assert.Equal("Phạm Thị Dung (giả lập)", signature.SignerName);
        Assert.Equal("unit-test", signature.Device);
        Assert.Equal(ConsentDecision.Agreed, stored.Decision);
        Assert.Null(stored.SigningSessionId);
        Assert.True(stored.CanComplete);

        // Ảnh lưu đúng từng điểm ảnh xám của máy đọc (không cắt, không tô màu), không kèm dữ liệu nào khác.
        var image = signature.ImagePng!;
        Assert.Equal((300, 400, (byte)0), TestPng.ReadHeader(image));
        Assert.Equal(["IHDR", "IDAT", "IEND"], TestPng.Chunks(image));
        Assert.Equal(FingerprintImage.Normalize(FingerprintBytes).Value, image);

        // Nhật ký ghi ngón tay và phiên bản câu đồng ý, không bao giờ ghi ảnh.
        var audit = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormPatientSigned);
        Assert.Equal(
            """{"decision":"Agreed","signer":"Patient","fingerprint":{"finger":"LeftThumb","consentVersion":"1"}}""", audit.Details);
        Assert.DoesNotContain(s.Ctx.Store.AuditLogs, a => a.Details?.Contains("iVBOR", StringComparison.Ordinal) == true);

        // Phiên ký đã dùng xong: không ký lại được, kể cả bằng chữ ký tay.
        var again = await s.Signing.SignAsPatientAsync(formId, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);
        Assert.Equal("consent_forms.invalid_status", again.Error!.Code);
    }

    /// <summary>Chữ ký tay trong cùng loại phiên ký giữ nguyên như trước: ảnh cắt sát nét, nhật ký không có mục điểm chỉ.</summary>
    [Fact]
    public async Task HandSignature_IsUnchanged_WhenFingerprintIsAvailable()
    {
        var (s, formId) = await PendingCk01();
        await OpenOnStaffDevice(s, formId);

        var signed = await s.Signing.SignAsPatientAsync(formId, new(ConsentDecision.Refused, SignaturePng, Statement), Ct);

        Assert.True(signed.IsSuccess, signed.Error?.Message);
        var signature = s.Ctx.Store.ConsentForms.Single(f => f.Id == formId).PatientSignature!;
        Assert.Equal(ConsentSignatureMethod.Handwritten, signature.Method);
        Assert.Null(signature.Finger);
        Assert.Null(signature.FingerprintConsentVersion);
        var audit = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormPatientSigned);
        Assert.Equal("""{"decision":"Refused","signer":"Patient"}""", audit.Details);
    }

    [Fact]
    public async Task Fingerprint_IsRefused_InTheDocumentedOrder_AndTheSessionStillTakesAHandSignature()
    {
        var (s, formId) = await PendingCk01(enabled: false);
        await OpenOnStaffDevice(s, formId);
        var auditsBefore = s.Ctx.Store.AuditLogs.Count;

        // 1. Gửi cả chữ ký tay và điểm chỉ (kể cả khi máy chủ chưa bật điểm chỉ).
        AssertField(await Fingerprints(s, formId, image: SignaturePng), "image", "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.");

        // 2. Máy chủ chưa bật điểm chỉ cho chế độ ký (kể cả khi ngón tay sai, và dù kiosk đã bật điểm chỉ).
        s.Ctx.KioskFingerprint.Enabled = true;
        AssertRule(
            await Fingerprints(s, formId, LeftThumb() with { Finger = null }),
            "consent_forms.fingerprint_disabled",
            "Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.");

        // 3. Ngón tay thiếu hoặc không đúng từng chữ một trong mười tên, kể cả khi câu đồng ý đã cũ.
        s.Ctx.SigningFingerprint.Enabled = true;
        foreach (var finger in new string?[] { null, string.Empty, "2", "leftThumb", "LEFTTHUMB", " LeftThumb", "LeftThumb,RightThumb", "Thumb" })
        {
            AssertField(
                await Fingerprints(s, formId, LeftThumb() with { Finger = finger, ConsentVersion = "0" }),
                "fingerprint.finger",
                "Ngón tay không hợp lệ.");
        }

        // 4. Câu đồng ý không phải phiên bản đang dùng (kể cả khi ảnh hỏng).
        foreach (var version in new string?[] { "0", "2", " 1", string.Empty, null })
        {
            AssertRule(
                await Fingerprints(s, formId, LeftThumb("@@@") with { ConsentVersion = version }),
                "consent_forms.fingerprint_consent_outdated",
                "Nội dung đồng ý đã thay đổi. Vui lòng ký tay.");
        }

        // 5. Ảnh điểm chỉ: thiếu, không phải PNG xám của máy đọc, hoặc chưa có dấu.
        AssertField(await Fingerprints(s, formId, LeftThumb(" ")), FingerprintImage.Field, FingerprintImage.MissingMessage);
        AssertField(await Fingerprints(s, formId, LeftThumb("@@@")), FingerprintImage.Field, FingerprintImage.InvalidMessage);
        AssertField(await Fingerprints(s, formId, LeftThumb(SignaturePng)), FingerprintImage.Field, FingerprintImage.InvalidMessage);
        AssertRule(
            await Fingerprints(s, formId, LeftThumb(Convert.ToBase64String(TestPng.Gray(300, 400, (_, _) => 255)))),
            FingerprintImage.BlankCode,
            FingerprintImage.BlankMessage);

        // Yêu cầu sai không ký, không ghi nhật ký và không làm mất phiên ký: người bệnh ký tay ngay trong phiên đó.
        var stored = s.Ctx.Store.ConsentForms.Single(f => f.Id == formId);
        Assert.Null(stored.PatientSignature);
        Assert.NotNull(stored.SigningSessionId);
        Assert.Equal(auditsBefore, s.Ctx.Store.AuditLogs.Count);
        var byHand = await s.Signing.SignAsPatientAsync(formId, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);
        Assert.True(byHand.IsSuccess, byHand.Error?.Message);
        Assert.Equal(ConsentSignatureMethod.Handwritten, stored.PatientSignature!.Method);
    }

    [Fact]
    public async Task Representative_AlwaysSignsByHand_EvenWithAValidFingerprintRequest()
    {
        var (s, formId) = await PendingCk01(ConsentSignerKind.Representative);
        await OpenOnStaffDevice(s, formId);

        // Người đại diện bị từ chối trước khi xét ngón tay, câu đồng ý và ảnh.
        var refused = await Fingerprints(s, formId);
        var refusedFirst = await Fingerprints(s, formId, new FingerprintSignatureRequest("@@@", "Thumb", "0"));
        var byHand = await s.Signing.SignAsPatientAsync(formId, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);

        const string message = "Chỉ người bệnh tự ký mới điểm chỉ được. Người đại diện vui lòng ký tay.";
        AssertRule(refused, "consent_forms.fingerprint_patient_only", message);
        AssertRule(refusedFirst, "consent_forms.fingerprint_patient_only", message);
        Assert.True(byHand.IsSuccess, byHand.Error?.Message);
        var signature = s.Ctx.Store.ConsentForms.Single(f => f.Id == formId).PatientSignature!;
        Assert.Equal(ConsentSignerRole.Representative, signature.Role);
        Assert.Equal(ConsentSignatureMethod.Handwritten, signature.Method);
    }

    /// <summary>
    /// Phiên ký người bệnh tự mở trên điện thoại riêng bằng mã QR: token không có dấu "trên máy của nhân viên" nên điểm chỉ bị từ
    /// chối dù máy chủ đã bật, trước mọi kiểm tra khác về điểm chỉ; ký tay vẫn như trước.
    /// </summary>
    [Fact]
    public async Task QrSessionOnThePatientsPhone_NeverTakesAFingerprint()
    {
        var (s, formId) = await PendingCk01();
        var code = await s.Ctx.CreateRemoteSigningService().CreateForFormAsync(formId, Ct);
        Assert.True(code.IsSuccess, code.Error?.Message);
        var user = s.Ctx.CurrentUser;
        var (userId, userName, departmentId) = (user.UserId, user.UserName, user.DepartmentId);
        (user.UserId, user.UserName, user.DepartmentId) = (null, null, null);
        user.Roles.Clear();
        user.Permissions.Clear();
        var claimed = await s.Ctx.CreateRemoteSigningService().ClaimAsync(new(code.Value.Code, s.Patient.DateOfBirth, null), Ct);
        Assert.True(claimed.IsSuccess, claimed.Error?.Message);
        (user.UserId, user.UserName, user.DepartmentId) = (userId, userName, departmentId);

        Assert.False(s.Ctx.Tokens.LastSigningClaims!.OnDevice);
        s.UseSigningToken();
        var refused = await Fingerprints(s, formId);
        var refusedFirst = await Fingerprints(s, formId, new FingerprintSignatureRequest("@@@", "Thumb", "0"));
        var byHand = await s.Signing.SignAsPatientAsync(formId, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);

        const string message = "Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.";
        AssertRule(refused, "consent_forms.fingerprint_disabled", message);
        AssertRule(refusedFirst, "consent_forms.fingerprint_disabled", message);
        Assert.True(byHand.IsSuccess, byHand.Error?.Message);
        Assert.Equal(ConsentSignatureMethod.Handwritten, s.Ctx.Store.ConsentForms.Single(f => f.Id == formId).PatientSignature!.Method);
    }

    [Fact]
    public async Task OneFingerprint_SignsEveryFormOfTheBundle_AtTheSameTime_WithItsOwnDecision()
    {
        var (s, bundleId, bm02Id, tuvanId) = await PendingBundle();
        await OpenBundleOnStaffDevice(s, bundleId);

        var signed = await FingerprintsBundle(s, tuvanId);

        Assert.True(signed.IsSuccess, signed.Error?.Message);
        Assert.Equal(2, signed.Value.Forms.Count);
        var forms = s.Ctx.Store.ConsentForms;
        var signatures = forms.Select(f => f.PatientSignature!).ToList();
        Assert.All(signatures, x =>
        {
            Assert.Equal(ConsentSignerRole.Patient, x.Role);
            Assert.Equal(ConsentSignatureMethod.Fingerprint, x.Method);
            Assert.Equal(FingerPosition.LeftThumb, x.Finger);
            Assert.Equal("1", x.FingerprintConsentVersion);
            Assert.Equal(Statement, x.Statement);
            Assert.Equal(FingerprintImage.Normalize(FingerprintBytes).Value, x.ImagePng);
        });
        Assert.Single(signatures.Select(x => x.SignedAtUtc).Distinct());
        Assert.Equal(ConsentDecision.Agreed, forms.Single(f => f.Id == tuvanId).Decision);
        Assert.Null(forms.Single(f => f.Id == bm02Id).Decision);
        Assert.All(forms, f => Assert.Null(f.SigningSessionId));

        // Nhật ký từng phiếu: ký chung một lần, kèm ngón tay và phiên bản câu đồng ý, không có ảnh.
        var audits = s.Ctx.Store.AuditLogs.Where(a => a.Action == AuditActions.ConsentFormPatientSigned).ToList();
        Assert.Equal(2, audits.Count);
        Assert.All(audits, a =>
        {
            Assert.Contains("\"signedTogether\":[", a.Details, StringComparison.Ordinal);
            Assert.EndsWith(",\"fingerprint\":{\"finger\":\"LeftThumb\",\"consentVersion\":\"1\"}}", a.Details, StringComparison.Ordinal);
        });
        Assert.DoesNotContain(s.Ctx.Store.AuditLogs, a => a.Details?.Contains("iVBOR", StringComparison.Ordinal) == true);

        // Thanh bộ phiếu biết từng phiếu đã được điểm chỉ.
        s.Ctx.CurrentUser.SigningFormIds = [];
        s.Ctx.CurrentUser.SigningSessionId = null;
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var bundle = (await s.Service.GetBundleAsync(bundleId, Ct)).Value;
        Assert.All(bundle.Forms, f => Assert.Equal(ConsentSignatureMethod.Fingerprint, f.PatientSignatureMethod));
    }

    [Fact]
    public async Task BundleFingerprint_IsRefused_InTheDocumentedOrder_AndNoFormIsSigned()
    {
        var (s, bundleId, _, tuvanId) = await PendingBundle(enabled: false);
        await OpenBundleOnStaffDevice(s, bundleId);
        var auditsBefore = s.Ctx.Store.AuditLogs.Count;

        AssertField(await FingerprintsBundle(s, tuvanId, image: SignaturePng), "image", "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.");
        AssertRule(
            await FingerprintsBundle(s, tuvanId, LeftThumb() with { Finger = "Thumb" }),
            "consent_forms.fingerprint_disabled",
            "Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.");
        s.Ctx.SigningFingerprint.Enabled = true;
        AssertField(
            await FingerprintsBundle(s, tuvanId, LeftThumb() with { Finger = "leftThumb", ConsentVersion = "0" }),
            "fingerprint.finger",
            "Ngón tay không hợp lệ.");
        AssertRule(
            await FingerprintsBundle(s, tuvanId, LeftThumb("@@@") with { ConsentVersion = "2" }),
            "consent_forms.fingerprint_consent_outdated",
            "Nội dung đồng ý đã thay đổi. Vui lòng ký tay.");
        AssertField(await FingerprintsBundle(s, tuvanId, LeftThumb(string.Empty)), FingerprintImage.Field, FingerprintImage.MissingMessage);
        AssertField(await FingerprintsBundle(s, tuvanId, LeftThumb(SignaturePng)), FingerprintImage.Field, FingerprintImage.InvalidMessage);
        AssertRule(
            await FingerprintsBundle(s, tuvanId, LeftThumb(Convert.ToBase64String(TestPng.Gray(300, 400, (_, _) => 255)))),
            FingerprintImage.BlankCode,
            FingerprintImage.BlankMessage);

        Assert.All(s.Ctx.Store.ConsentForms, f =>
        {
            Assert.Null(f.PatientSignature);
            Assert.NotNull(f.SigningSessionId);
        });
        Assert.Equal(auditsBefore, s.Ctx.Store.AuditLogs.Count);

        // Phiên ký còn dùng được: ký tay cả bộ như trước, nhật ký không có mục điểm chỉ.
        var byHand = await s.Signing.SignBundleAsPatientAsync(
            new(SignaturePng, Statement, new Dictionary<Guid, ConsentDecision> { [tuvanId] = ConsentDecision.Refused }), Ct);
        Assert.True(byHand.IsSuccess, byHand.Error?.Message);
        Assert.All(s.Ctx.Store.ConsentForms, f => Assert.Equal(ConsentSignatureMethod.Handwritten, f.PatientSignature!.Method));
        Assert.DoesNotContain(
            s.Ctx.Store.AuditLogs,
            a => a.Action == AuditActions.ConsentFormPatientSigned && a.Details!.Contains("fingerprint", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BundleSignedByARepresentative_NeverTakesAFingerprint()
    {
        var (s, bundleId, _, tuvanId) = await PendingBundle(ConsentSignerKind.Representative);
        await OpenBundleOnStaffDevice(s, bundleId);

        var refused = await FingerprintsBundle(s, tuvanId);
        var refusedFirst = await FingerprintsBundle(s, tuvanId, new FingerprintSignatureRequest("@@@", "Thumb", "0"));

        const string message = "Chỉ người bệnh tự ký mới điểm chỉ được. Người đại diện vui lòng ký tay.";
        AssertRule(refused, "consent_forms.fingerprint_patient_only", message);
        AssertRule(refusedFirst, "consent_forms.fingerprint_patient_only", message);
        Assert.All(s.Ctx.Store.ConsentForms, f => Assert.Null(f.PatientSignature));
    }

    /// <summary>
    /// Thân yêu cầu ký đọc như API đọc (JSON kiểu web, enum dạng chuỗi): <c>fingerprint.finger</c> sai kiểu (số, true, đối tượng)
    /// được lấy nguyên văn thành chuỗi để máy chủ trả lỗi của trường đó, thay vì lỗi đọc dữ liệu gửi lên; yêu cầu ký tay cũ
    /// (không có <c>fingerprint</c>) đọc như trước.
    /// </summary>
    [Theory]
    [InlineData("2", "2")]
    [InlineData("true", "true")]
    [InlineData("{}", "{}")]
    [InlineData("\"LeftThumb\"", "LeftThumb")]
    [InlineData("null", null)]
    public void SignatureRequests_ReadFingerOfAnyJsonTypeAsText_AndOldBodiesAsBefore(string finger, string? expected)
    {
        var api = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var fingerprint = $$$"""{"image":"","finger":{{{finger}}},"consentVersion":"1"}""";

        var single = JsonSerializer.Deserialize<PatientSignatureRequest>($$$"""{"decision":"Agreed","fingerprint":{{{fingerprint}}}}""", api)!;
        var bundle = JsonSerializer.Deserialize<BundlePatientSignatureRequest>($$$"""{"statement":"x","fingerprint":{{{fingerprint}}}}""", api)!;
        var byHand = JsonSerializer.Deserialize<PatientSignatureRequest>("""{"decision":"Refused","image":"AAAA"}""", api)!;

        Assert.Equal(expected, single.Fingerprint!.Finger);
        Assert.Equal("1", single.Fingerprint.ConsentVersion);
        Assert.Null(single.Image);
        Assert.Equal(expected, bundle.Fingerprint!.Finger);
        Assert.Null(byHand.Fingerprint);
        Assert.Equal("AAAA", byHand.Image);
    }

    /// <summary>Mỗi tên trong mười tên ngón tay (đúng từng chữ) được nhận và lưu đúng ngón đó.</summary>
    [Theory]
    [MemberData(nameof(KioskServiceTests.FingerNames), MemberType = typeof(KioskServiceTests))]
    public async Task EveryFingerName_IsAccepted_AndStoredAsThatFinger(string name, FingerPosition finger)
    {
        var (s, formId) = await PendingCk01();
        await OpenOnStaffDevice(s, formId);

        var signed = await Fingerprints(s, formId, LeftThumb() with { Finger = name });

        Assert.True(signed.IsSuccess, signed.Error?.Message);
        Assert.Equal(finger, s.Ctx.Store.ConsentForms.Single(f => f.Id == formId).PatientSignature!.Finger);
    }
}
