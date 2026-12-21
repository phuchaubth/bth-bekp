using System.Text.Json;
using System.Text.Json.Serialization;
using Consent.Application.ConsentForms;
using Consent.Application.Kiosk;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.ConsentForms;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Quyết định 130: người bệnh điểm chỉ thay chữ ký tại kiosk. Ảnh vân tay trong test là ảnh tổng hợp (giả lập), không phải
/// vân tay thật.
/// </summary>
public sealed partial class KioskServiceTests
{
    private static readonly byte[] FingerprintBytes = TestPng.Fingerprint();

    private static readonly string FingerprintPng = Convert.ToBase64String(FingerprintBytes);

    /// <summary>Mười tên ngón tay API nhận (quyết định 130), viết tay để không suy ra từ enum đang kiểm tra.</summary>
    public static TheoryData<string, FingerPosition> FingerNames() => new()
    {
        { "RightThumb", FingerPosition.RightThumb },
        { "RightIndex", FingerPosition.RightIndex },
        { "RightMiddle", FingerPosition.RightMiddle },
        { "RightRing", FingerPosition.RightRing },
        { "RightLittle", FingerPosition.RightLittle },
        { "LeftThumb", FingerPosition.LeftThumb },
        { "LeftIndex", FingerPosition.LeftIndex },
        { "LeftMiddle", FingerPosition.LeftMiddle },
        { "LeftRing", FingerPosition.LeftRing },
        { "LeftLittle", FingerPosition.LeftLittle },
    };

    private static KioskFingerprintRequest RightIndex(string? image = null) =>
        new(image ?? "data:image/png;base64," + FingerprintPng, "RightIndex", FingerprintConsentTexts.Current.Version);

    private static KioskSubmitRequest Fingerprinted(
        Kiosk k, KioskIdentityRequest identity, KioskFingerprintRequest? fingerprint = null, string? phone = "0900000555") =>
        k.Submit(identity, phone) with { Image = null, Fingerprint = fingerprint ?? RightIndex() };

    private static async Task<Kiosk> NewFingerprintKiosk()
    {
        var k = await NewKiosk();
        k.S.Ctx.KioskFingerprint.Enabled = true;
        return k;
    }

    [Fact]
    public async Task Config_OffersFingerprints_OnlyWhenTheServerSwitchIsOn_WithTheCurrentConsentText()
    {
        var k = await NewKiosk();

        var off = (await k.Service.GetConfigAsync(CancellationToken.None)).Value;
        k.S.Ctx.KioskFingerprint.Enabled = true;
        var on = (await k.Service.GetConfigAsync(CancellationToken.None)).Value;

        Assert.Null(off.Fingerprint);
        Assert.NotNull(on.Fingerprint);
        Assert.Equal("1", on.Fingerprint.ConsentVersion);
        Assert.Equal("Đồng ý lấy dấu vân tay để điểm chỉ", on.Fingerprint.ConsentTitle);
        Assert.Equal(FingerprintConsentTexts.Current.Paragraphs, on.Fingerprint.ConsentParagraphs);
        Assert.Equal(6, on.Fingerprint.ConsentParagraphs.Count);
    }

    /// <summary>
    /// Quyết định 132: công tắc điểm chỉ của chế độ ký trên máy nhân viên là công tắc riêng, không bật điểm chỉ cho kiosk.
    /// </summary>
    [Fact]
    public async Task SigningModeSwitch_DoesNotTurnOnKioskFingerprints()
    {
        var k = await NewKiosk();
        k.S.Ctx.SigningFingerprint.Enabled = true;

        var config = (await k.Service.GetConfigAsync(CancellationToken.None)).Value;
        var submitted = await k.Service.SubmitAsync(Fingerprinted(k, NewCard), CancellationToken.None);

        Assert.Null(config.Fingerprint);
        Assert.Equal("kiosk.fingerprint_disabled", submitted.Error?.Code);
        Assert.Empty(k.Store.ConsentForms);
    }

    [Fact]
    public async Task FingerprintSubmit_SignsEveryFormOfTheBundle_WithTheSameGrayImage_FingerAndConsentVersion()
    {
        var k = await NewFingerprintKiosk();

        var submitted = await k.Service.SubmitAsync(Fingerprinted(k, NewCard), CancellationToken.None);

        Assert.True(submitted.IsSuccess, submitted.Error?.Message);
        var forms = k.Store.ConsentForms.ToList();
        Assert.Equal(3, forms.Count);
        Assert.Single(forms.Select(f => f.BundleId).Distinct());
        var image = forms[0].PatientSignature!.ImagePng!;
        Assert.All(forms, f =>
        {
            var signature = f.PatientSignature!;
            Assert.Equal(ConsentSignerRole.Patient, signature.Role);
            Assert.Equal(ConsentSignatureMethod.Fingerprint, signature.Method);
            Assert.Equal(FingerPosition.RightIndex, signature.Finger);
            Assert.Equal("1", signature.FingerprintConsentVersion);
            Assert.Equal(image, signature.ImagePng);
            Assert.Equal("Nguyễn Văn An (giả lập)", signature.SignerName);
            Assert.Equal(Statement, signature.Statement);
            Assert.Equal(ConsentFormStatus.PendingSignature, f.Status);
            Assert.True(f.CanComplete);
        });
        Assert.Single(forms.Select(f => f.PatientSignature!.SignedAtUtc).Distinct());
        Assert.Equal(ConsentDecision.Agreed, forms.Single(f => f.TemplateId == k.Tuvan.Id).Decision);

        // Ảnh lưu đúng từng điểm ảnh xám của máy đọc (không cắt, không tô màu), không kèm dữ liệu nào khác.
        Assert.Equal((300, 400, (byte)0), TestPng.ReadHeader(image));
        Assert.Equal(["IHDR", "IDAT", "IEND"], TestPng.Chunks(image));
        Assert.Equal(FingerprintImage.Normalize(FingerprintBytes).Value, image);
        Assert.Equal(3, submitted.Value.Forms.Count);
    }

    [Fact]
    public async Task FingerprintChecks_RunBeforeTheLookup_InTheirOrder_SoMalformedRequestsNeverCountAsWrongTries()
    {
        var k = await NewKiosk();
        // Ngày sinh sai: nếu máy chủ tra cứu thì đã tính một lần sai.
        var wrongBirthDate = ByCode(dateOfBirth: new DateOnly(2000, 1, 1));
        var ct = CancellationToken.None;
        var auditsBefore = k.Store.AuditLogs.Count;
        var patientsBefore = k.Store.Patients.Count;

        // 1. Gửi cả chữ ký tay và điểm chỉ (kể cả khi chưa bật điểm chỉ).
        var both = await k.Service.SubmitAsync(Fingerprinted(k, wrongBirthDate) with { Image = SignaturePng }, ct);
        AssertField(both, "image", "Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.");

        // 2. Máy chủ chưa bật điểm chỉ (kể cả khi ngón tay sai).
        var disabled = await k.Service.SubmitAsync(Fingerprinted(k, wrongBirthDate, RightIndex() with { Finger = null }), ct);
        Assert.Equal(ErrorType.BusinessRule, disabled.Error?.Type);
        Assert.Equal("kiosk.fingerprint_disabled", disabled.Error!.Code);
        Assert.Equal("Kiosk chưa bật điểm chỉ. Vui lòng ký tay.", disabled.Error.Message);

        // 3. Ngón tay thiếu hoặc không đúng từng chữ một trong mười tên (số, chữ thường, nhiều tên, tên lạ), kể cả khi câu
        // đồng ý đã cũ. Số trong JSON tới đây dưới dạng chữ số (xem JsonValueTextConverter).
        k.S.Ctx.KioskFingerprint.Enabled = true;
        string?[] wrongFingers =
        [
            null, string.Empty, " ", "0", "2", "11", "99", "-1", "true", "{}", "Thumb", "rightindex", "RIGHTINDEX", "rightIndex",
            " RightIndex", "RightIndex ", "Right Index", "RightThumb,RightIndex", "RightIndex, LeftThumb", "RightIndex,RightIndex",
            "RightThumb|RightIndex", "\"RightIndex\"",
        ];
        foreach (var finger in wrongFingers)
        {
            var badFinger = await k.Service.SubmitAsync(
                Fingerprinted(k, wrongBirthDate, RightIndex() with { Finger = finger, ConsentVersion = "0" }), ct);
            AssertField(badFinger, "fingerprint.finger", "Ngón tay không hợp lệ.");
        }

        // 4. Câu đồng ý không phải phiên bản đang dùng.
        foreach (var version in new string?[] { "0", "2", " 1", string.Empty, null })
        {
            var outdated = await k.Service.SubmitAsync(Fingerprinted(k, wrongBirthDate, RightIndex() with { ConsentVersion = version }), ct);
            Assert.Equal(ErrorType.BusinessRule, outdated.Error?.Type);
            Assert.Equal("kiosk.fingerprint_consent_outdated", outdated.Error!.Code);
            Assert.Equal("Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.", outdated.Error.Message);
        }

        // Không lưu, không ghi nhật ký gì cho các yêu cầu sai.
        Assert.Equal(0, k.Account.KioskLookupFailures);
        Assert.Null(k.Account.KioskLookupLockedUntilUtc);
        Assert.Empty(k.Store.ConsentForms);
        Assert.Equal(patientsBefore, k.Store.Patients.Count);
        Assert.Equal(auditsBefore, k.Store.AuditLogs.Count);

        // Yêu cầu hợp lệ thì mới tra cứu (và ngày sinh sai vẫn bị tính như trước).
        var lookup = await k.Service.SubmitAsync(Fingerprinted(k, wrongBirthDate), ct);
        Assert.Equal("kiosk.lookup_failed", lookup.Error?.Code);
        Assert.Equal(1, k.Account.KioskLookupFailures);
    }

    /// <summary>
    /// Thân yêu cầu có <c>fingerprint.finger</c> sai kiểu (số, true, đối tượng, mảng) vẫn đọc được như API đọc (JSON kiểu web, enum
    /// dạng chuỗi): JsonValueTextConverter lấy nguyên văn JSON thành chuỗi, để máy chủ trả lỗi của trường <c>fingerprint.finger</c>
    /// (test trên) thay vì lỗi đọc dữ liệu gửi lên. Chuỗi JSON lấy nội dung; null vẫn là null.
    /// </summary>
    [Theory]
    [InlineData("2", "2")]
    [InlineData("-1", "-1")]
    [InlineData("2.5", "2.5")]
    [InlineData("true", "true")]
    [InlineData("{}", "{}")]
    [InlineData("[]", "[]")]
    [InlineData("""{"finger":["RightIndex"]}""", """{"finger":["RightIndex"]}""")]
    [InlineData("\"RightIndex\"", "RightIndex")]
    [InlineData("\"2\"", "2")]
    [InlineData("null", null)]
    public void FingerOfAnyJsonType_IsReadAsText_NotAsARequestBodyError(string finger, string? expected)
    {
        var api = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var body = $$$"""{"statement":"Tôi đồng ý (giả lập)","fingerprint":{"image":"","finger":{{{finger}}},"consentVersion":"1"}}""";

        var request = JsonSerializer.Deserialize<KioskSubmitRequest>(body, api)!;

        Assert.Equal(expected, request.Fingerprint!.Finger);
        Assert.Equal("1", request.Fingerprint.ConsentVersion);
    }

    /// <summary>Mỗi tên trong mười tên ngón tay (đúng từng chữ) được nhận, lưu đúng ngón đó và ghi đúng tên vào nhật ký.</summary>
    [Theory]
    [MemberData(nameof(FingerNames))]
    public async Task EveryFingerName_IsAccepted_AndStoredAsThatFinger(string name, FingerPosition finger)
    {
        var k = await NewFingerprintKiosk();

        var submitted = await k.Service.SubmitAsync(Fingerprinted(k, NewCard, RightIndex() with { Finger = name }), CancellationToken.None);

        Assert.True(submitted.IsSuccess, submitted.Error?.Message);
        Assert.Equal(3, k.Store.ConsentForms.Count);
        Assert.All(k.Store.ConsentForms, f => Assert.Equal(finger, f.PatientSignature!.Finger));
        var signed = k.Store.AuditLogs.Where(a => a.Action == AuditActions.ConsentFormPatientSigned).ToList();
        Assert.Equal(3, signed.Count);
        Assert.All(signed, a => Assert.Contains($"\"fingerprint\":{{\"finger\":\"{name}\",", a.Details, StringComparison.Ordinal));
    }

    /// <summary>
    /// Ô ảnh chữ ký tay rỗng hoặc chỉ có dấu cách gửi kèm điểm chỉ coi như không gửi chữ ký: phiếu điểm chỉ vẫn được nhận
    /// (không báo "không gửi cả hai").
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task AnEmptyHandwrittenImage_SentWithAFingerprint_CountsAsNoSignature(string image)
    {
        var k = await NewFingerprintKiosk();

        var submitted = await k.Service.SubmitAsync(Fingerprinted(k, NewCard) with { Image = image }, CancellationToken.None);

        Assert.True(submitted.IsSuccess, submitted.Error?.Message);
        Assert.Equal(3, k.Store.ConsentForms.Count);
        Assert.All(k.Store.ConsentForms, f => Assert.Equal(ConsentSignatureMethod.Fingerprint, f.PatientSignature!.Method));
    }

    /// <summary>
    /// Mỗi phiếu chỉ ghi lời xác nhận khi mẫu của phiếu có ô lời xác nhận, như nhau với ký tay và điểm chỉ: mẫu TTNB bỏ ô này
    /// thì chữ ký trên phiếu TTNB không có lời xác nhận, hai phiếu kia vẫn có.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheStatement_IsKeptOnlyOnFormsWhoseTemplateAsksForIt(bool fingerprint)
    {
        var k = await NewKiosk(adjustTtnb: definition => definition["signatures"]!.AsObject().Remove("statement"));
        k.S.Ctx.KioskFingerprint.Enabled = true;

        var submitted = await k.Service.SubmitAsync(fingerprint ? Fingerprinted(k, NewCard) : k.Submit(NewCard), CancellationToken.None);

        Assert.True(submitted.IsSuccess, submitted.Error?.Message);
        var forms = k.Store.ConsentForms;
        Assert.Equal(3, forms.Count);
        var method = fingerprint ? ConsentSignatureMethod.Fingerprint : ConsentSignatureMethod.Handwritten;
        Assert.All(forms, f => Assert.Equal(method, f.PatientSignature!.Method));
        Assert.Null(forms.Single(f => f.TemplateId == k.Ttnb.Id).PatientSignature!.Statement);
        Assert.All(forms.Where(f => f.TemplateId != k.Ttnb.Id), f => Assert.Equal(Statement, f.PatientSignature!.Statement));
    }

    [Fact]
    public async Task FingerprintImage_IsCheckedWhereTheSignatureIsChecked_AndBadImagesSaveNothing()
    {
        var k = await NewFingerprintKiosk();
        var ct = CancellationToken.None;
        var patientsBefore = k.Store.Patients.Count;
        var white = Convert.ToBase64String(TestPng.Gray(300, 400, (_, _) => 255));
        var rgb = Convert.ToBase64String(TestPng.Signature());

        AssertField(
            await k.Service.SubmitAsync(Fingerprinted(k, NewCard, RightIndex(image: " ")), ct),
            FingerprintImage.Field,
            "Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại.");
        AssertField(
            await k.Service.SubmitAsync(Fingerprinted(k, NewCard, RightIndex(image: rgb)), ct),
            FingerprintImage.Field,
            "Ảnh điểm chỉ không hợp lệ.");
        var blank = await k.Service.SubmitAsync(Fingerprinted(k, NewCard, RightIndex(image: white)), ct);
        Assert.Equal(ErrorType.BusinessRule, blank.Error?.Type);
        Assert.Equal("consent_forms.fingerprint_blank", blank.Error!.Code);
        Assert.Equal("Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.", blank.Error.Message);

        // Thứ tự kiểm tra cũ giữ nguyên: thiếu số điện thoại, thiếu lời xác nhận báo trước khi xét ảnh.
        Assert.Equal(
            KioskService.PhoneNumberField,
            (await k.Service.SubmitAsync(Fingerprinted(k, NewCard, RightIndex(image: white), phone: null), ct)).Error?.FieldErrors?.Keys.Single());
        Assert.Equal(
            "statement",
            (await k.Service.SubmitAsync(Fingerprinted(k, NewCard, RightIndex(image: white)) with { Statement = " " }, ct))
                .Error?.FieldErrors?.Keys.Single());
        // Lời xác nhận quá dài bị từ chối trước mọi kiểm tra điểm chỉ.
        k.S.Ctx.KioskFingerprint.Enabled = false;
        Assert.Equal(
            "statement",
            (await k.Service.SubmitAsync(Fingerprinted(k, NewCard) with { Statement = new string('a', 301) }, ct)).Error?.FieldErrors?.Keys.Single());

        Assert.Equal(patientsBefore, k.Store.Patients.Count);
        Assert.Empty(k.Store.ConsentForms);
    }

    [Fact]
    public async Task FingerprintAudit_RecordsTheFingerAndConsentVersion_NeverTheImage()
    {
        var k = await NewFingerprintKiosk();

        var submitted = (await k.Service.SubmitAsync(Fingerprinted(k, NewCard), CancellationToken.None)).Value;

        var signed = k.Store.AuditLogs.Where(a => a.Action == AuditActions.ConsentFormPatientSigned).ToList();
        Assert.Equal(3, signed.Count);
        Assert.All(signed, a => Assert.Contains(
            "\"fingerprint\":{\"finger\":\"RightIndex\",\"consentVersion\":\"1\"}", a.Details, StringComparison.Ordinal));
        var kiosk = k.Store.AuditLogs.Single(a => a.Action == AuditActions.KioskSubmitted);
        Assert.Equal(
            $"{{\"method\":\"CitizenIdCard\",\"forms\":3,\"bundle\":\"{submitted.BundleId}\",\"inherited\":[],\"fingerprint\":true}}",
            kiosk.Details);

        // Không nhật ký nào chứa ảnh (Base64 của PNG luôn bắt đầu bằng "iVBOR"), dù ảnh gốc hay ảnh đã lưu.
        var stored = Convert.ToBase64String(k.Store.ConsentForms[0].PatientSignature!.ImagePng!);
        Assert.All(k.Store.AuditLogs, a =>
        {
            Assert.DoesNotContain("iVBOR", a.Details ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(FingerprintPng[..64], a.Details ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(stored[..64], a.Details ?? string.Empty, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task HandwrittenSubmit_RequestAuditAndResponse_StayExactlyAsBefore()
    {
        // Bật điểm chỉ không làm đổi phiếu ký tay.
        var k = await NewFingerprintKiosk();

        var submitted = (await k.Service.SubmitAsync(k.Submit(NewCard), CancellationToken.None)).Value;

        var forms = k.Store.ConsentForms.OrderBy(f => f.FormNo, StringComparer.Ordinal).ToList();
        Assert.All(forms, f =>
        {
            Assert.Equal(ConsentSignatureMethod.Handwritten, f.PatientSignature!.Method);
            Assert.Null(f.PatientSignature.Finger);
            Assert.Null(f.PatientSignature.FingerprintConsentVersion);
        });

        var together = string.Join(",", forms.Select(f => $"\"{f.FormNo}\""));
        var tuvan = forms.Single(f => f.TemplateId == k.Tuvan.Id);
        Assert.All(forms, f =>
        {
            var decision = f.Id == tuvan.Id ? "\"Agreed\"" : "null";
            Assert.Equal(
                $"{{\"decision\":{decision},\"signer\":\"Patient\",\"bundle\":\"{submitted.BundleId}\",\"kiosk\":\"CitizenIdCard\",\"signedTogether\":[{together}]}}",
                k.Store.AuditLogs.Single(a => a.Action == AuditActions.ConsentFormPatientSigned && a.EntityId == f.Id.ToString()).Details);
        });
        Assert.Equal(
            $"{{\"method\":\"CitizenIdCard\",\"forms\":3,\"bundle\":\"{submitted.BundleId}\",\"inherited\":[]}}",
            k.Store.AuditLogs.Single(a => a.Action == AuditActions.KioskSubmitted).Details);

        // Phản hồi nộp phiếu (cùng cách chuyển JSON như API) không có trường mới.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var expectedForms = string.Join(",", submitted.Forms.Select(f =>
            $"{{\"id\":\"{f.Id}\",\"formNo\":\"{f.FormNo}\",\"templateName\":{JsonSerializer.Serialize(f.TemplateName, web)},\"decision\":{(f.Decision is null ? "null" : $"\"{f.Decision}\"")}}}"));
        Assert.Equal(
            $"{{\"patientName\":{JsonSerializer.Serialize(submitted.PatientName, web)},\"patientCode\":{JsonSerializer.Serialize(submitted.PatientCode, web)},\"bundleId\":\"{submitted.BundleId}\",\"forms\":[{expectedForms}],\"signedAtUtc\":{JsonSerializer.Serialize(submitted.SignedAtUtc, web)}}}",
            JsonSerializer.Serialize(submitted, web));
    }

    [Fact]
    public async Task StaffSeeTheFingerprint_AndThePdfSaysTheBundleWasFingerprintedTogether()
    {
        var k = await NewFingerprintKiosk();
        var submitted = (await k.Service.SubmitAsync(Fingerprinted(k, NewCard), CancellationToken.None)).Value;

        k.S.LogInAs(k.S.Kkb, SystemRoles.Receptionist);
        var bm02 = k.Store.ConsentForms.Single(f => f.TemplateId == k.Bm02.Id);
        var detail = (await k.S.Service.GetAsync(bm02.Id, CancellationToken.None)).Value;
        var patient = Assert.Single(detail.Signatures);
        Assert.Equal(ConsentSignatureMethod.Fingerprint, patient.Method);
        Assert.Equal(FingerPosition.RightIndex, patient.Finger);
        Assert.Equal("1", patient.FingerprintConsentVersion);

        // Xem trước PDF: ảnh điểm chỉ kèm ngón tay; dòng ký chung ghi "Điểm chỉ chung".
        Assert.True((await k.S.Service.GetPdfAsync(bm02.Id, CancellationToken.None)).IsSuccess);
        var printed = k.S.Ctx.Pdf.Last!.PatientSignature!;
        Assert.Equal(FingerPosition.RightIndex, printed.Finger);
        Assert.Equal(bm02.PatientSignature!.ImagePng, printed.ImagePng);
        var formNos = string.Join(", ", k.Store.ConsentForms.Select(f => f.FormNo).Order(StringComparer.Ordinal));
        Assert.Equal($"Điểm chỉ chung một lần cho 3 phiếu: {formNos}", printed.SignedTogether);

        // Nhân viên xác nhận bằng tài khoản như mọi phiếu kiosk; PDF bản cuối vẫn in điểm chỉ.
        var confirmed = await k.S.Signing.ConfirmBundleAsync(submitted.BundleId!.Value, new(SignaturePng), CancellationToken.None);
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
        Assert.Equal(ConsentFormStatus.Completed, bm02.Status);
        Assert.Equal(ConsentSignatureMethod.AccountConfirmation, bm02.HospitalSignature!.Method);
        Assert.Null(bm02.HospitalSignature.Finger);
        var completed = (await k.S.Service.GetAsync(bm02.Id, CancellationToken.None)).Value;
        Assert.Equal(
            [(ConsentSignatureMethod.Fingerprint, (FingerPosition?)FingerPosition.RightIndex, "1"), (ConsentSignatureMethod.AccountConfirmation, null, null)],
            completed.Signatures.Select(s => (s.Method, s.Finger, s.FingerprintConsentVersion)));
    }

    /// <summary>
    /// Thanh bộ phiếu trên trang phiếu ghi "Người bệnh đã điểm chỉ" thay cho "Người bệnh đã ký": bộ phiếu lập tại kiosk trả cách
    /// người bệnh đã ký cho từng phiếu (điểm chỉ là <c>Fingerprint</c>, ký tay vẫn là <c>Handwritten</c>).
    /// </summary>
    [Theory]
    [InlineData(true, ConsentSignatureMethod.Fingerprint)]
    [InlineData(false, ConsentSignatureMethod.Handwritten)]
    public async Task TheBundle_TellsStaffHowThePatientSignedEachForm(bool fingerprint, ConsentSignatureMethod method)
    {
        var k = await NewFingerprintKiosk();
        var submitted = await k.Service.SubmitAsync(fingerprint ? Fingerprinted(k, NewCard) : k.Submit(NewCard), CancellationToken.None);
        Assert.True(submitted.IsSuccess, submitted.Error?.Message);

        k.S.LogInAs(k.S.Kkb, SystemRoles.Receptionist);
        var bundle = (await k.S.Service.GetBundleAsync(submitted.Value.BundleId!.Value, CancellationToken.None)).Value;

        Assert.Equal(3, bundle.Forms.Count);
        Assert.All(bundle.Forms, f =>
        {
            Assert.True(f.PatientSigned);
            Assert.Equal(method, f.PatientSignatureMethod);
        });
    }

    private static void AssertField<T>(Result<T> result, string field, string message)
    {
        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal([message], result.Error!.FieldErrors![field]);
    }
}
