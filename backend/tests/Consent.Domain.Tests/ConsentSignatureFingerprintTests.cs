using System.Reflection;
using Consent.Domain.Common;
using Consent.Domain.ConsentForms;

namespace Consent.Domain.Tests;

/// <summary>Quyết định 130, 132: người bệnh điểm chỉ thay chữ ký, tại kiosk hoặc trong phiên ký trên máy của nhân viên.</summary>
public sealed class ConsentSignatureFingerprintTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Session = Guid.NewGuid();

    // Ảnh tượng trưng (không phải dấu vân tay thật): tầng miền chỉ cần ảnh khác rỗng.
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly FingerprintMark RightIndex = new(FingerPosition.RightIndex, "1");

    private static ConsentForm FormAwaitingPatient(KioskIdentityMethod? kioskIdentity = KioskIdentityMethod.CitizenIdCard)
    {
        var form = ConsentForm.Create(
            "PDT-2026-000130", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "{}", Guid.NewGuid(), Now,
            kioskIdentity: kioskIdentity);
        form.Submit("{}", "{\"patient\":{}}", Now);
        form.StartSigning(Session, Now);
        return form;
    }

    private static ConsentSignature Fingerprints(
        ConsentForm form,
        FingerprintMark? mark = null,
        string name = "Người bệnh giả lập",
        byte[]? image = null,
        string? statement = null,
        Guid? session = null,
        ConsentDecision? decision = ConsentDecision.Agreed,
        string? device = "Kiosk thử (giả lập)") =>
        form.SignByPatient(session ?? Session, decision, name, image ?? Png, mark ?? RightIndex, device, Guid.NewGuid(), Now, statement);

    private static void HospitalConfirms(ConsentForm form) =>
        form.Complete(Guid.NewGuid(), "Nhân viên giả lập", "Điều dưỡng", Png, "2026/12/a.pdf.enc", new string('a', 64), 1000, Now);

    [Fact]
    public void KioskPatient_Fingerprints_RecordsFingerConsentVersionAndImage()
    {
        var form = FormAwaitingPatient();

        var signature = Fingerprints(form, statement: "  Tôi đã đọc và đồng ý  ");

        Assert.Same(signature, form.PatientSignature);
        Assert.Equal(ConsentSignerRole.Patient, signature.Role);
        Assert.Equal(ConsentSignatureMethod.Fingerprint, signature.Method);
        Assert.Equal(FingerPosition.RightIndex, signature.Finger);
        Assert.Equal("1", signature.FingerprintConsentVersion);
        Assert.Equal(Png, signature.ImagePng);
        Assert.Equal("Người bệnh giả lập", signature.SignerName);
        Assert.Equal("Tôi đã đọc và đồng ý", signature.Statement);
        Assert.Equal("Kiosk thử (giả lập)", signature.Device);
        Assert.Equal(Now, signature.SignedAtUtc);
        Assert.Null(signature.SignerTitle);
        Assert.Null(signature.StepKey);
        Assert.Equal(ConsentDecision.Agreed, form.Decision);
        Assert.Null(form.SigningSessionId);
        Assert.Equal(ConsentFormStatus.PendingSignature, form.Status);
    }

    [Fact]
    public void Fingerprint_AcceptsEveryFinger_AndAVersionOfUpTo20Characters()
    {
        foreach (var finger in Enum.GetValues<FingerPosition>())
        {
            var signature = Fingerprints(FormAwaitingPatient(), new FingerprintMark(finger, new string('v', 20)));

            Assert.Equal(finger, signature.Finger);
            Assert.Equal(new string('v', 20), signature.FingerprintConsentVersion);
        }
    }

    /// <summary>
    /// Quyết định 132: phiếu nhân viên lập (không qua kiosk) cũng nhận điểm chỉ của người bệnh; nơi nào được điểm chỉ do tầng
    /// ứng dụng quyết định. Phiếu do người đại diện ký vẫn bị từ chối, dù lập ở đâu.
    /// </summary>
    [Fact]
    public void Fingerprint_IsAcceptedOnAStaffCreatedForm_ButNeverFromARepresentative()
    {
        var form = FormAwaitingPatient(kioskIdentity: null);

        var signature = Fingerprints(form);

        Assert.Null(form.KioskIdentity);
        Assert.Same(signature, form.PatientSignature);
        Assert.Equal(ConsentSignatureMethod.Fingerprint, signature.Method);
        Assert.Equal(ConsentSignerRole.Patient, signature.Role);
        Assert.Null(form.SigningSessionId);

        var byRepresentative = ConsentForm.Create(
            "PDT-2026-000132", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "{}", Guid.NewGuid(), Now);
        byRepresentative.UpdateDraft("{}", ConsentSignerKind.Representative, Guid.NewGuid(), Now);
        byRepresentative.Submit("{}", "{\"patient\":{}}", Now);
        byRepresentative.StartSigning(Session, Now);

        var error = Assert.Throws<DomainException>(() => Fingerprints(byRepresentative));

        Assert.Equal("Chỉ người bệnh được điểm chỉ thay chữ ký.", error.Message);
        Assert.Empty(byRepresentative.Signatures);
        Assert.Equal(Session, byRepresentative.SigningSessionId);
    }

    [Fact]
    public void Fingerprint_RejectsARepresentative()
    {
        var form = ConsentForm.Create(
            "PDT-2026-000131", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "{}", Guid.NewGuid(), Now,
            kioskIdentity: KioskIdentityMethod.CitizenIdCard);
        form.UpdateDraft("{}", ConsentSignerKind.Representative, Guid.NewGuid(), Now);
        form.Submit("{}", "{\"patient\":{}}", Now);
        form.StartSigning(Session, Now);

        Assert.Throws<DomainException>(() => Fingerprints(form));
        Assert.Empty(form.Signatures);
        Assert.Equal(Session, form.SigningSessionId);
    }

    [Theory]
    [InlineData(ConsentSignerRole.Representative)]
    [InlineData(ConsentSignerRole.Hospital)]
    [InlineData(ConsentSignerRole.Staff)]
    public void FingerprintFactory_AcceptsOnlyThePatient(ConsentSignerRole role)
    {
        // Vai trò bệnh viện/nhân viên không đi qua SignByPatient được; gọi thẳng hàm tạo nội bộ để giữ quy tắc ở một chỗ.
        Assert.Throws<DomainException>(() => CreateFingerprint(role));
        Assert.Equal(ConsentSignatureMethod.Fingerprint, CreateFingerprint(ConsentSignerRole.Patient).Method);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(99)]
    public void Fingerprint_RejectsAnUndefinedFinger(int finger)
    {
        var form = FormAwaitingPatient();

        Assert.Throws<DomainException>(() => Fingerprints(form, new FingerprintMark((FingerPosition)finger, "1")));
        Assert.Empty(form.Signatures);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345678901")]
    public void Fingerprint_RejectsAnEmptyOrTooLongConsentVersion(string version)
    {
        var form = FormAwaitingPatient();

        Assert.Throws<DomainException>(() => Fingerprints(form, new FingerprintMark(FingerPosition.RightIndex, version)));
        Assert.Empty(form.Signatures);
    }

    [Fact]
    public void Fingerprint_KeepsTheImageNameAndStatementRules()
    {
        Assert.Throws<DomainException>(() => Fingerprints(FormAwaitingPatient(), image: []));
        Assert.Throws<DomainException>(() => Fingerprints(FormAwaitingPatient(), name: "   "));
        Assert.Throws<DomainException>(() => Fingerprints(FormAwaitingPatient(), name: new string('a', ConsentSignature.NameMaxLength + 1)));
        Assert.Throws<DomainException>(() => Fingerprints(FormAwaitingPatient(), statement: new string('a', ConsentSignature.StatementMaxLength + 1)));

        var signature = Fingerprints(FormAwaitingPatient(), statement: new string('a', ConsentSignature.StatementMaxLength));
        Assert.Equal(ConsentSignature.StatementMaxLength, signature.Statement!.Length);
        Assert.Null(Fingerprints(FormAwaitingPatient(), statement: "  ").Statement);
    }

    /// <summary>
    /// Thiết bị (User-Agent của trình duyệt kiosk, không giới hạn độ dài) được bỏ khoảng trắng hai đầu và cắt còn
    /// <see cref="ConsentSignature.DeviceMaxLength"/> ký tự như khi ký tay, để không vượt cột nvarchar(300) khi lưu.
    /// </summary>
    [Fact]
    public void Fingerprint_TrimsAndShortensTheDevice_LikeAHandwrittenSignature()
    {
        var longAgent = "  " + new string('d', ConsentSignature.DeviceMaxLength) + "-phần thừa (giả lập)  ";

        Assert.Equal(new string('d', ConsentSignature.DeviceMaxLength), Fingerprints(FormAwaitingPatient(), device: longAgent).Device);
        Assert.Equal("Kiosk thử (giả lập)", Fingerprints(FormAwaitingPatient(), device: "  Kiosk thử (giả lập)  ").Device);
        Assert.Null(Fingerprints(FormAwaitingPatient(), device: "   ").Device);
        Assert.Null(Fingerprints(FormAwaitingPatient(), device: null).Device);
    }

    [Fact]
    public void Fingerprint_KeepsTheSessionDecisionAndStatusRules()
    {
        Assert.Throws<DomainException>(() => Fingerprints(FormAwaitingPatient(), session: Guid.NewGuid()));
        Assert.Throws<DomainException>(() => Fingerprints(FormAwaitingPatient(), decision: (ConsentDecision)7));

        var signed = FormAwaitingPatient();
        Fingerprints(signed);
        Assert.Throws<DomainException>(() => Fingerprints(signed));

        var draft = ConsentForm.Create(
            "PDT-2026-000132", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "{}", Guid.NewGuid(), Now,
            kioskIdentity: KioskIdentityMethod.SelfReported);
        Assert.Throws<DomainException>(() => Fingerprints(draft));

        // Mẫu không hỏi Đồng ý/Từ chối: điểm chỉ chỉ xác nhận nội dung.
        var confirmOnly = FormAwaitingPatient();
        Fingerprints(confirmOnly, decision: null);
        Assert.Null(confirmOnly.Decision);
    }

    [Fact]
    public void HandwrittenAndAccountSignatures_LeaveTheFingerprintFieldsEmpty()
    {
        var form = FormAwaitingPatient();
        form.SignByPatient(Session, ConsentDecision.Agreed, "Người bệnh giả lập", Png, "Kiosk thử (giả lập)", Guid.NewGuid(), Now);
        HospitalConfirms(form);

        Assert.All(form.Signatures, s =>
        {
            Assert.NotEqual(ConsentSignatureMethod.Fingerprint, s.Method);
            Assert.Null(s.Finger);
            Assert.Null(s.FingerprintConsentVersion);
        });
        Assert.Equal(ConsentSignatureMethod.Handwritten, form.PatientSignature!.Method);
        Assert.Equal(ConsentSignatureMethod.AccountConfirmation, form.HospitalSignature!.Method);
    }

    [Fact]
    public void Complete_KeepsTheFingerprint_AndTheHospitalStillConfirmsByAccount()
    {
        var form = FormAwaitingPatient();
        Fingerprints(form);

        HospitalConfirms(form);

        Assert.Equal(ConsentFormStatus.Completed, form.Status);
        Assert.Equal(ConsentSignatureMethod.Fingerprint, form.PatientSignature!.Method);
        Assert.Equal(Png, form.PatientSignature.ImagePng);
        Assert.Equal(ConsentSignatureMethod.AccountConfirmation, form.HospitalSignature!.Method);
        Assert.Null(form.HospitalSignature.Finger);
    }

    [Fact]
    public void Cancel_KeepsTheFingerprint_AndReturnToDraftDropsIt()
    {
        var cancelled = FormAwaitingPatient();
        Fingerprints(cancelled);
        cancelled.Cancel("Lập nhầm người bệnh", Now);
        Assert.Equal(Png, cancelled.PatientSignature!.ImagePng);
        Assert.Equal(FingerPosition.RightIndex, cancelled.PatientSignature.Finger);

        var returned = FormAwaitingPatient();
        Fingerprints(returned);
        returned.ReturnToDraft(Now);
        Assert.Empty(returned.Signatures);
        Assert.Null(returned.Decision);
    }

    [Fact]
    public void OnlyTheImageIsMaskedInTheAuditTrail()
    {
        var marked = typeof(ConsentSignature).GetProperties()
            .Where(p => p.GetCustomAttributes(typeof(SensitiveDataAttribute), false).Length > 0)
            .Select(p => p.Name);

        Assert.Equal([nameof(ConsentSignature.ImagePng)], marked);
    }

    [Fact]
    public void FingerCodes_FollowIso19794_4_AndExistingMethodsKeepTheirValues()
    {
        int[] codes = [.. Enum.GetValues<FingerPosition>().Select(f => (int)f)];
        Assert.Equal(Enumerable.Range(1, 10), codes);
        Assert.Equal(1, (int)FingerPosition.RightThumb);
        Assert.Equal(2, (int)FingerPosition.RightIndex);
        Assert.Equal(6, (int)FingerPosition.LeftThumb);
        Assert.Equal(10, (int)FingerPosition.LeftLittle);

        // Nhật ký audit tự động ghi enum dạng số: thêm Fingerprint ở cuối để giá trị cũ không đổi.
        Assert.Equal(0, (int)ConsentSignatureMethod.Handwritten);
        Assert.Equal(1, (int)ConsentSignatureMethod.AccountConfirmation);
        Assert.Equal(2, (int)ConsentSignatureMethod.Fingerprint);
    }

    private static ConsentSignature CreateFingerprint(ConsentSignerRole role)
    {
        var factory = typeof(ConsentSignature).GetMethod("Fingerprint", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("Không tìm thấy hàm tạo chữ ký điểm chỉ.");
        return (ConsentSignature)factory.Invoke(
            null,
            BindingFlags.DoNotWrapExceptions,
            null,
            [Guid.NewGuid(), role, "Người bệnh giả lập", Png, FingerPosition.RightIndex, "1", null, null, Now, null],
            null)!;
    }
}
