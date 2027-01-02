using System.Security.Cryptography;
using System.Text;
using Consent.Application.Kiosk;
using Consent.Domain.ConsentForms;

namespace Consent.Application.Tests;

/// <summary>Quyết định 130: câu đồng ý lấy dấu vân tay có phiên bản; phiên bản đã phát hành không bao giờ sửa.</summary>
public sealed class FingerprintConsentTextsTests
{
    /// <summary>
    /// Mã băm SHA-256 của từng phiên bản đã phát hành (số phiên bản, tiêu đề, các đoạn; nối bằng xuống dòng, UTF-8).
    /// Test đỏ khi một phiên bản cũ bị sửa: đổi câu chữ thì thêm phiên bản mới và ghim thêm mã băm, không sửa dòng cũ.
    /// </summary>
    private static readonly Dictionary<string, string> ReleasedHashes = new(StringComparer.Ordinal)
    {
        ["1"] = "b648e188eafff10cff69ead4b0a14fa86bc10777676714a8c15e0c9475b80422",
    };

    [Fact]
    public void ReleasedVersions_NeverChange()
    {
        Assert.Equal(ReleasedHashes.Keys.Order(StringComparer.Ordinal), FingerprintConsentTexts.All.Select(t => t.Version).Order(StringComparer.Ordinal));
        foreach (var text in FingerprintConsentTexts.All)
        {
            Assert.Equal(ReleasedHashes[text.Version], Hash(text));
        }
    }

    [Fact]
    public void Versions_AreUnique_ShortAscii_AndCurrentIsTheLastOne()
    {
        var versions = FingerprintConsentTexts.All.Select(t => t.Version).ToList();

        Assert.Equal(versions.Count, versions.Distinct(StringComparer.Ordinal).Count());
        Assert.All(versions, v =>
        {
            Assert.InRange(v.Length, 1, ConsentSignature.FingerprintConsentVersionMaxLength);
            // Cột FingerprintConsentVersion là varchar(20): chỉ chữ số, chữ cái không dấu, dấu chấm, gạch ngang.
            Assert.Matches("^[0-9A-Za-z.-]+$", v);
        });
        Assert.Same(FingerprintConsentTexts.All[^1], FingerprintConsentTexts.Current);
    }

    [Fact]
    public void Version1_IsTheDraftFromAppendixA_WithoutNumbersOrNotesToTheLegalTeam()
    {
        var text = FingerprintConsentTexts.Version1;

        Assert.Equal("1", text.Version);
        Assert.Equal("Đồng ý lấy dấu vân tay để điểm chỉ", text.Title);
        Assert.Equal(6, text.Paragraphs.Count);
        Assert.StartsWith("Ông/bà có thể điểm chỉ thay cho chữ ký", text.Paragraphs[0], StringComparison.Ordinal);
        Assert.Contains("không so khớp với dấu vân tay khác", text.Paragraphs[1], StringComparison.Ordinal);
        Assert.Contains("“Ký tay thay”", text.Paragraphs[3], StringComparison.Ordinal);
        Assert.Equal(
            "Ông/bà có quyền rút lại sự đồng ý. Khi đó bệnh viện làm lại phiếu bằng chữ ký tay; phiếu cũ vẫn được lưu theo quy định về hồ sơ.",
            text.Paragraphs[4]);
        Assert.StartsWith("Bấm “Tôi đồng ý”", text.Paragraphs[5], StringComparison.Ordinal);
        Assert.All(text.Paragraphs, p =>
        {
            Assert.DoesNotMatch(@"^\d", p);
            Assert.DoesNotContain("Pháp chế", p, StringComparison.Ordinal);
            Assert.DoesNotContain("*", p, StringComparison.Ordinal);
            Assert.True(p.IsNormalized(NormalizationForm.FormC));
        });
    }

    private static string Hash(FingerprintConsentText text)
    {
        var canonical = string.Join("\n", [text.Version, text.Title, .. text.Paragraphs]);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
