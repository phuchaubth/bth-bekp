using Consent.Domain.Common;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Domain.Tests;

/// <summary>Phiếu nhận định ban đầu ngoại trú (quyết định 137): nháp → điều dưỡng ký hoàn tất (khóa) → mở lại kèm lý do.</summary>
public sealed class OutpatientAssessmentTests
{
    private static readonly Guid Patient = Guid.NewGuid();
    private static readonly Guid Department = Guid.NewGuid();
    private static readonly Guid Nurse = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 1, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Signature = [1, 2, 3];

    private static ConsentEncounter Encounter() =>
        new("TN-0001", new DateTimeOffset(2026, 12, 23, 7, 30, 0, TimeSpan.FromHours(7)), "Phòng khám 1 (giả lập)", "Nguyễn Tiếp Đón (giả lập)");

    private static OutpatientAssessment Draft(ConsentEncounter? encounter = null, string? reason = null) =>
        OutpatientAssessment.Create(
            " NDNT-2026-000001 ", Patient, Department, 1, """{"height":"160"}""", encounter ?? (reason is null ? Encounter() : null), reason,
            null, Nurse, "Điều dưỡng A (giả lập)", Now);

    [Fact]
    public void Phieu_mac_dinh_cua_dieu_duong_chon_duoc_phieu_bac_si_loai_la_bi_tu_choi()
    {
        OutpatientAssessment Create(OutpatientAssessmentKind kind) =>
            OutpatientAssessment.Create("N1", Patient, Department, 1, "{}", null, null, null, Nurse, "Người lập (giả lập)", Now, kind);

        Assert.Equal(OutpatientAssessmentKind.Nurse, default);
        Assert.Equal(OutpatientAssessmentKind.Doctor, Create(OutpatientAssessmentKind.Doctor).Kind);
        Assert.Throws<DomainException>(() => Create((OutpatientAssessmentKind)9));
    }

    [Fact]
    public void Phieu_moi_la_nhap_gan_luot_tiep_nhan()
    {
        var assessment = Draft();

        Assert.Equal("NDNT-2026-000001", assessment.Number);
        Assert.Equal(OutpatientAssessmentStatus.Draft, assessment.Status);
        Assert.False(assessment.IsCompleted);
        Assert.Equal("TN-0001", assessment.EncounterNo);
        Assert.Equal("Phòng khám 1 (giả lập)", assessment.Encounter!.Place);
        Assert.Null(assessment.NoEncounterReason);
        Assert.Equal(Nurse, assessment.CreatedByUserId);
        Assert.Equal(Now, assessment.UpdatedAtUtc);
    }

    [Fact]
    public void Khong_gan_luot_thi_ly_do_duoc_cat_khoang_trang_va_phai_du_dai()
    {
        var assessment = Draft(reason: "  HIS đang bảo trì  ");

        Assert.Null(assessment.Encounter);
        Assert.Equal("HIS đang bảo trì", assessment.NoEncounterReason);
        Assert.Throws<DomainException>(() => Draft(reason: "ab"));
        Assert.Throws<DomainException>(() => Draft(reason: new string('x', OutpatientAssessment.ReasonMaxLength + 1)));
        Assert.Throws<DomainException>(() => Draft(Encounter(), "HIS đang bảo trì"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("NDNT-2026-0000000000001")]
    public void So_phieu_khong_hop_le_bi_tu_choi(string number) =>
        Assert.Throws<DomainException>(() => OutpatientAssessment.Create(
            number, Patient, Department, 1, "{}", Encounter(), null, null, Nurse, "Điều dưỡng A (giả lập)", Now));

    [Fact]
    public void Thieu_nguoi_benh_khoa_nguoi_lap_hoac_phien_ban_thi_khong_lap_duoc()
    {
        Assert.Throws<DomainException>(() => OutpatientAssessment.Create(
            "N1", Guid.Empty, Department, 1, "{}", null, null, null, Nurse, "A", Now));
        Assert.Throws<DomainException>(() => OutpatientAssessment.Create("N1", Patient, Guid.Empty, 1, "{}", null, null, null, Nurse, "A", Now));
        Assert.Throws<DomainException>(() => OutpatientAssessment.Create("N1", Patient, Department, 1, "{}", null, null, null, Guid.Empty, "A", Now));
        Assert.Throws<DomainException>(() => OutpatientAssessment.Create("N1", Patient, Department, 0, "{}", null, null, null, Nurse, "A", Now));
        Assert.Throws<DomainException>(() => OutpatientAssessment.Create("N1", Patient, Department, 1, "{}", null, null, null, Nurse, " ", Now));
    }

    [Fact]
    public void Noi_dung_qua_dai_bi_tu_choi()
    {
        var assessment = Draft();
        var tooLong = "{\"a\":\"" + new string('x', OutpatientAssessment.DataMaxLength) + "\"}";

        Assert.Throws<DomainException>(() => assessment.UpdateDraft(tooLong, Nurse, Now));
    }

    [Fact]
    public void Hoan_tat_thi_khoa_va_ghi_nguoi_ky_chu_ky_thong_tin_nguoi_benh()
    {
        var assessment = Draft();
        assessment.UpdateDraft("""{"height":"161"}""", Nurse, Now.AddMinutes(1));

        Assert.Throws<DomainException>(() => assessment.Complete("{}", "{}", 192, Nurse, "A", null, [], Now));
        Assert.Throws<DomainException>(() => assessment.Complete("{}", " ", 192, Nurse, "A", null, Signature, Now));
        Assert.Throws<DomainException>(() => assessment.Complete("{}", "{}", 192, Guid.Empty, "A", null, Signature, Now));
        assessment.Complete(
            """{"height":"162"}""", """{"fullName":"Người bệnh (giả lập)"}""", 192, Nurse, " Điều dưỡng A (giả lập) ", "  ", Signature, Now.AddMinutes(2));

        Assert.True(assessment.IsCompleted);
        Assert.Equal("""{"height":"162"}""", assessment.DataJson);
        Assert.Equal("Điều dưỡng A (giả lập)", assessment.CompletedByName);
        Assert.Null(assessment.CompletedByTitle);
        Assert.Equal(Now.AddMinutes(2), assessment.CompletedAtUtc);
        Assert.Equal(Signature, assessment.SignaturePng);
        Assert.NotNull(assessment.PatientSnapshotJson);
        Assert.Equal(192, assessment.PediatricMonths);
        Assert.Throws<DomainException>(() => assessment.UpdateDraft("{}", Nurse, Now.AddMinutes(3)));
        Assert.Throws<DomainException>(() => assessment.Complete("{}", "{}", 192, Nurse, "A", null, Signature, Now.AddMinutes(3)));
    }

    [Fact]
    public void Mo_lai_can_ly_do_bo_chu_ky_cu_va_sua_ky_lai_duoc()
    {
        var assessment = Draft();
        Assert.Throws<DomainException>(() => assessment.Reopen("Chưa hoàn tất mà mở lại", Nurse, "A", Now));
        assessment.Complete("{}", "{}", 192, Nurse, "Điều dưỡng A (giả lập)", "Điều dưỡng", Signature, Now.AddMinutes(1));

        Assert.Throws<DomainException>(() => assessment.Reopen(" abc ", Nurse, "A", Now.AddMinutes(2)));
        Assert.Throws<DomainException>(
            () => assessment.Reopen(new string('x', OutpatientAssessment.ReasonMaxLength + 1), Nurse, "A", Now.AddMinutes(2)));
        var other = Guid.NewGuid();
        assessment.Reopen("  Ghi nhầm cân nặng ", other, "Điều dưỡng B (giả lập)", Now.AddMinutes(3));

        Assert.False(assessment.IsCompleted);
        Assert.Equal("Ghi nhầm cân nặng", assessment.ReopenReason);
        Assert.Equal(other, assessment.ReopenedByUserId);
        Assert.Equal("Điều dưỡng B (giả lập)", assessment.ReopenedByName);
        Assert.Equal(Now.AddMinutes(3), assessment.ReopenedAtUtc);
        Assert.Null(assessment.SignaturePng);
        Assert.Null(assessment.PatientSnapshotJson);
        Assert.Null(assessment.PediatricMonths);
        Assert.Null(assessment.CompletedByUserId);
        Assert.Null(assessment.CompletedByName);
        Assert.Null(assessment.CompletedByTitle);
        Assert.Null(assessment.CompletedAtUtc);

        assessment.UpdateDraft("""{"weight":"56"}""", other, Now.AddMinutes(4));
        assessment.Complete("""{"weight":"56"}""", "{}", 192, other, "Điều dưỡng B (giả lập)", null, Signature, Now.AddMinutes(5));
        Assert.True(assessment.IsCompleted);
        // Vẫn ghi nhớ đã từng mở lại.
        Assert.NotNull(assessment.ReopenedAtUtc);
    }

    [Fact]
    public void Ghi_nhan_xuat_PDF_chi_cho_phieu_hoan_tat_va_khong_tinh_la_sua_phieu()
    {
        var assessment = Draft();
        Assert.Throws<DomainException>(() => assessment.RecordPdfExport(Nurse, "PDF\\a.pdf", Now));
        assessment.Complete("{}", "{}", 192, Nurse, "A", null, Signature, Now.AddMinutes(1));
        Assert.Throws<DomainException>(() => assessment.RecordPdfExport(Guid.Empty, "PDF\\a.pdf", Now));
        Assert.Throws<DomainException>(() => assessment.RecordPdfExport(Nurse, " ", Now));

        var exporter = Guid.NewGuid();
        assessment.RecordPdfExport(exporter, " PDF\\a.pdf ", Now.AddMinutes(2));
        assessment.RecordPdfExport(exporter, "PDF\\b.pdf", Now.AddMinutes(3));

        Assert.Equal((2, "PDF\\b.pdf"), (assessment.ExportCount, assessment.LastExportedPath));
        Assert.Equal((exporter, Now.AddMinutes(3)), (assessment.LastExportedByUserId, assessment.LastExportedAtUtc));
        Assert.Equal(Now.AddMinutes(1), assessment.UpdatedAtUtc);
    }
}
