using Consent.Application.ConsentTemplates;
using Consent.Tests.Samples;

namespace Consent.Application.Tests;

/// <summary>Bản tiếng Anh của mẫu (quyết định 104): chỉ khác chữ, cùng cấu trúc với bản tiếng Việt.</summary>
public sealed class TemplateLanguageTests
{
    private static TemplateDefinition Bm03() =>
        TemplateDefinitionValidator.Parse(SampleConsentTemplates.Get("QT-KNGT-BM03").ContentJson).Definition!;

    private static TemplateDefinition WithEnglish(Func<TemplateDefinition, TemplateDefinition> change)
    {
        var definition = Bm03();
        return definition with { English = change(definition.English!) };
    }

    [Fact]
    public void EnglishVersion_WithDifferentOptionValues_IsRejected()
    {
        var definition = WithEnglish(english => english with
        {
            Sections =
            [
                english.Sections[0] with
                {
                    Blocks = [.. english.Sections[0].Blocks.Select(b => b.Key == "religion"
                        ? b with { Options = [.. b.Options!.Select(o => o.Value == "none" ? o with { Value = "noReligion" } : o)] }
                        : b)],
                },
                english.Sections[1],
            ],
        });

        var errors = TemplateDefinitionValidator.Validate(definition);

        Assert.Contains(errors, e => e.StartsWith("Bản tiếng Anh khác cấu trúc bản tiếng Việt", StringComparison.Ordinal) && e.Contains("religion", StringComparison.Ordinal));
    }

    [Fact]
    public void EnglishVersion_WithDifferentRequiredFlag_IsRejected()
    {
        var definition = WithEnglish(english => english with
        {
            Sections =
            [
                english.Sections[0] with
                {
                    Blocks = [.. english.Sections[0].Blocks.Select(b => b.Key == "educationLevel" ? b with { Required = true } : b)],
                },
                english.Sections[1],
            ],
        });

        Assert.Contains(TemplateDefinitionValidator.Validate(definition), e => e.Contains("educationLevel", StringComparison.Ordinal));
    }

    [Fact]
    public void EnglishVersion_WithDifferentPatientLines_IsRejected()
    {
        var definition = WithEnglish(english => english with { PatientLines = [.. english.PatientLines!.Skip(1)] });

        Assert.Contains(TemplateDefinitionValidator.Validate(definition), e => e.Contains("patientLines", StringComparison.Ordinal));
    }

    [Fact]
    public void EnglishVersion_MustBeMarkedEnglish_AndCannotNest()
    {
        var unmarked = WithEnglish(english => english with { Language = null });
        var nested = WithEnglish(english => english with { English = english });
        var englishRoot = Bm03() with { Language = TemplateDefinition.LanguageEnglish };
        var unknown = Bm03() with { Language = "fr", English = null };

        Assert.Contains("Bản tiếng Anh (\"english\") phải ghi \"language\": \"en\".", TemplateDefinitionValidator.Validate(unmarked));
        Assert.Contains("Bản tiếng Anh (\"english\") không được chứa bản tiếng Anh khác.", TemplateDefinitionValidator.Validate(nested));
        Assert.Contains("Bản tiếng Anh (\"english\") chỉ khai báo ở bản tiếng Việt.", TemplateDefinitionValidator.Validate(englishRoot));
        Assert.Contains("Ngôn ngữ (\"language\") chỉ nhận \"vi\" hoặc \"en\".", TemplateDefinitionValidator.Validate(unknown));
    }

    [Fact]
    public void EnglishVersion_IsValidatedLikeAnyTemplate()
    {
        var definition = WithEnglish(english => english with { Title = " " });

        Assert.Contains("Bản tiếng Anh: Thiếu tiêu đề phiếu.", TemplateDefinitionValidator.Validate(definition));
    }

    [Fact]
    public void StartLayout_IsOnlyForHeadingParagraphs_AndPatientTitleNeedsPatientLines()
    {
        var definition = Bm03() with
        {
            English = null,
            PatientLines = null,
            Sections =
            [
                new TemplateSection(null, [new TemplateBlock { Type = BlockTypes.Paragraph, Text = "Đoạn văn", Layout = TemplateBlock.LayoutStart }]),
            ],
        };

        var errors = TemplateDefinitionValidator.Validate(definition);

        Assert.Contains("Phần 1, khối 1: kiểu trình bày \"start\" chỉ dùng cho đoạn văn tiêu đề (\"heading\").", errors);
        Assert.Contains(errors, e => e.StartsWith("Tên phần thông tin người bệnh (\"patientTitle\")", StringComparison.Ordinal));
    }

    [Fact]
    public void Place_IsLimited()
    {
        var definition = Bm03() with { English = null, Signatures = Bm03().Signatures! with { Place = new string('a', 101) } };

        Assert.Contains("Khối chữ ký: địa danh (\"place\") từ 1 đến 100 ký tự.", TemplateDefinitionValidator.Validate(definition));
    }
}
