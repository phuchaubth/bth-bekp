using Consent.Application.Exports;

namespace Consent.Application.Tests;

/// <summary>Quy tắc đặt tên file khi xuất PDF phiếu đã ký (quyết định 113). Dữ liệu giả lập.</summary>
public sealed class PdfFileNameRuleTests
{
    /// <summary>Hoàn tất lúc 20:30:15 UTC ngày 11/12/2026, tức 03:30:15 ngày 12/12/2026 giờ Việt Nam.</summary>
    private static readonly DateTimeOffset CompletedAt = new(2026, 12, 11, 20, 30, 15, TimeSpan.Zero);

    private static PdfFileNameValues Values(string? encounterNo = "TN-0001", string? patientCode = "BN000125") =>
        new(encounterNo, patientCode, "PDT-2026-000007", "CK-01", "KKB", CompletedAt);

    [Fact]
    public void Default_IsEncounterNo_Dash_PatientCode()
    {
        var name = PdfFileNameRule.Render(PdfFileNameRule.Default, Values());

        Assert.Equal(("TN-0001-BN000125.pdf", (string?)null), (name.FileName, name.Problem));
        Assert.Equal("TN0001-YT000123.pdf", PdfFileNameRule.Example(PdfFileNameRule.Default));
    }

    [Fact]
    public void EveryField_IsFilled_DateAndTimeInVietnamTime()
    {
        var rule = "{SoTiepNhan}_{MaNguoiBenh}_{SoPhieu}_{MaMau}_{MaKhoa}_{NgayHoanTat}_{GioHoanTat}";

        var name = PdfFileNameRule.Render(rule, Values());

        Assert.Equal("TN-0001_BN000125_PDT-2026-000007_CK-01_KKB_20261212_033015.pdf", name.FileName);
        Assert.Equal(
            ["{SoTiepNhan}", "{MaNguoiBenh}", "{SoPhieu}", "{MaMau}", "{MaKhoa}", "{NgayHoanTat}", "{GioHoanTat}"],
            PdfFileNameRule.Placeholders.Select(p => p.Token));
    }

    [Theory]
    [InlineData(null, "BN000125", "Phiếu chưa gắn lượt tiếp nhận.")]
    [InlineData(" ", "BN000125", "Phiếu chưa gắn lượt tiếp nhận.")]
    [InlineData("TN-0001", null, "Hồ sơ người bệnh chưa có mã y tế.")]
    public void MissingValue_OfAFieldInTheRule_CannotBeExported(string? encounterNo, string? patientCode, string problem)
    {
        var name = PdfFileNameRule.Render(PdfFileNameRule.Default, Values(encounterNo, patientCode));

        Assert.Equal(((string?)null, problem), (name.FileName, name.Problem));
    }

    [Fact]
    public void MissingValue_OfAFieldNotInTheRule_DoesNotMatter()
    {
        var name = PdfFileNameRule.Render("{SoPhieu}", Values(encounterNo: null, patientCode: null));

        Assert.Equal("PDT-2026-000007.pdf", name.FileName);
    }

    [Fact]
    public void ForbiddenCharacters_InAValue_BecomeUnderscores()
    {
        var name = PdfFileNameRule.Render(PdfFileNameRule.Default, Values("TN/12:3*?", "BN\"<1>|\\\t9"));

        Assert.Equal("TN_12_3__-BN__1____9.pdf", name.FileName);
    }

    [Theory]
    [InlineData("{MaNguoiBenh}", "CON", "_CON.pdf")]
    [InlineData("{MaNguoiBenh}.ky", "com1", "_com1.ky.pdf")]
    [InlineData("{MaNguoiBenh}", "BN01. .", "BN01.pdf")]
    [InlineData("phiếu {MaNguoiBenh}", "BN01", "phiếu BN01.pdf")]
    public void Names_FollowWindowsRules(string rule, string patientCode, string expected) =>
        Assert.Equal(expected, PdfFileNameRule.Render(rule, Values(patientCode: patientCode)).FileName);

    [Fact]
    public void LongNames_AreCut()
    {
        var name = PdfFileNameRule.Render("{MaNguoiBenh}", Values(patientCode: new string('9', 300))).FileName!;

        Assert.Equal(PdfFileNameRule.MaxNameLength + ".pdf".Length, name.Length);
    }

    [Theory]
    [InlineData("  {sotiepnhan}-{MAnguoibenh}  ", "{SoTiepNhan}-{MaNguoiBenh}")]
    [InlineData("HS_{SoPhieu} ({MaMau})", "HS_{SoPhieu} ({MaMau})")]
    [InlineData("{NgayHoanTat}{GioHoanTat}", "{NgayHoanTat}{GioHoanTat}")]
    public void ValidRules_AreNormalized(string rule, string normalized)
    {
        Assert.Null(PdfFileNameRule.Validate(rule, out var result));
        Assert.Equal(normalized, result);
    }

    [Theory]
    [InlineData(null, "Nhập quy tắc đặt tên")]
    [InlineData("   ", "Nhập quy tắc đặt tên")]
    [InlineData("{SoPhieu", "Thiếu dấu }")]
    [InlineData("SoPhieu}", "Thừa dấu }")]
    [InlineData("{SoBenhAn}", "Không có trường {SoBenhAn}")]
    [InlineData("{}", "Không có trường {}")]
    [InlineData("{SoPhieu}/{MaMau}", "không được có ký tự")]
    [InlineData("{SoPhieu}:", "không được có ký tự")]
    [InlineData("phieu", "ít nhất một trường")]
    [InlineData("{SoPhieu}.pdf", "đuôi .pdf")]
    public void InvalidRules_AreRefused_WithAReason(string? rule, string reason)
    {
        var error = PdfFileNameRule.Validate(rule, out var normalized);

        Assert.Contains(reason, error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, normalized);
    }

    [Fact]
    public void TooLongRule_IsRefused()
    {
        var rule = "{SoPhieu}" + new string('x', PdfFileNameRule.MaxLength);

        Assert.Contains("tối đa", PdfFileNameRule.Validate(rule, out _), StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidStoredRule_FallsBackToTheDefault()
    {
        Assert.Equal("TN-0001-BN000125.pdf", PdfFileNameRule.Render("{KhongCo}", Values()).FileName);
        Assert.Equal("TN0001-YT000123.pdf", PdfFileNameRule.Example("{KhongCo}"));
    }

    /// <summary>Thư mục con theo mã mẫu khi xuất (quyết định 114): theo quy định tên của Windows như tên file.</summary>
    [Theory]
    [InlineData("CK-01", "CK-01")]
    [InlineData("  QT-KNGT-BM02 ", "QT-KNGT-BM02")]
    [InlineData("TN/01:A", "TN_01_A")]
    [InlineData("AUX", "_AUX")]
    [InlineData("CK-01. .", "CK-01")]
    [InlineData("...", "_")]
    [InlineData(" ", "_")]
    [InlineData(null, "_")]
    public void FolderName_IsTheTemplateCode_FollowingWindowsRules(string? templateCode, string expected) =>
        Assert.Equal(expected, PdfFileNameRule.FolderName(templateCode));
}
