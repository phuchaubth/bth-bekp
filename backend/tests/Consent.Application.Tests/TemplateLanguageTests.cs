using System.Text.Json.Nodes;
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

    /// <summary>Quyết định 105: câu người ký chọn khi ký chỉ là câu chọn một, không có điều kiện, không trường nào dựa vào nó.</summary>
    [Fact]
    public void SignerChoice_IsAPlainSingleChoice_NothingDependsOnIt()
    {
        TemplateBlock Choice(string key, bool signer = false, TemplateCondition? when = null) => new()
        {
            Type = BlockTypes.Choice,
            Key = key,
            Label = key,
            SignerChoice = signer,
            VisibleWhen = when,
            Options = [new TemplateOption("a", "A"), new TemplateOption("b", "B")],
        };
        var definition = new TemplateDefinition(
            "Mẫu thử",
            null,
            [
                new TemplateSection(null, [
                    Choice("scheme", signer: true),
                    Choice("dependent", when: new TemplateCondition("scheme", ["a"])),
                    Choice("conditional", signer: true, when: new TemplateCondition("dependent", ["a"])),
                    new TemplateBlock { Type = BlockTypes.Text, Key = "note", Label = "Ghi chú", SignerChoice = true },
                ]),
            ]);

        var errors = TemplateDefinitionValidator.Validate(definition);

        Assert.Contains("Phần 1, khối 2: điều kiện hiển thị không được dựa trên câu người ký chọn khi ký (\"scheme\").", errors);
        Assert.Contains(errors, e => e.StartsWith("Phần 1, khối 3: \"signerChoice\"", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Phần 1, khối 4: \"signerChoice\"", StringComparison.Ordinal));
        Assert.Empty(TemplateDefinitionValidator.Validate(Bm03()));
    }

    [Fact]
    public void SignerChoice_IsNotCheckedWhileStaffComposes_ButIsRequiredOtherwise()
    {
        var definition = Bm03();
        var data = new System.Text.Json.Nodes.JsonObject { ["examType"] = "insurance" };

        var composing = FormDataEvaluator.Evaluate(definition, data, signerChoicesPending: true);
        var signing = FormDataEvaluator.Evaluate(definition, [], signerChoicesPending: false);

        Assert.False(composing.Errors.ContainsKey("examType"));
        Assert.False(composing.Data.ContainsKey("examType"));
        Assert.True(signing.Errors.ContainsKey("examType"));
        Assert.True(definition.InputBlocks.Single(b => b.Key == "examType").SignerChoice);
        Assert.True(definition.English!.InputBlocks.Single(b => b.Key == "examType").SignerChoice);
    }

    [Fact]
    public void LanguageBy_Nationality_PicksTheVersionToPrint()
    {
        var definition = Bm03();

        Assert.Equal("nationality", definition.LanguageBy!.Key);
        Assert.Equal(["other"], definition.LanguageBy.English);
        Assert.Equal([definition.Title], definition.PrintedVersions(new JsonObject { ["nationality"] = "vietnam" }).Select(v => v.Title));
        Assert.Equal([definition.English!.Title], definition.PrintedVersions(new JsonObject { ["nationality"] = "other" }).Select(v => v.Title));
        Assert.True(Assert.Single(definition.PrintedVersions(new JsonObject { ["nationality"] = "other" })).IsEnglish);
        // Chưa trả lời (xem trước mẫu, phiếu nháp): in cả hai bản.
        Assert.Equal([false, true], definition.PrintedVersions([]).Select(v => v.IsEnglish));
        Assert.Equal([false, true], definition.PrintedVersions(new JsonObject { ["nationality"] = "" }).Select(v => v.IsEnglish));
        // Mẫu không chọn theo câu trả lời: luôn cả hai bản, in nguyên như mẫu (quyết định 104).
        var always = definition with { LanguageBy = null };
        Assert.Equal([always, always.English!], always.PrintedVersions(new JsonObject { ["nationality"] = "other" }));
    }

    /// <summary>
    /// Quyết định 112: ở câu chọn ngôn ngữ, mỗi lựa chọn ghi bằng ngôn ngữ mà nó dẫn tới, ở cả hai bản: chọn Việt Nam (bản tiếng
    /// Việt) thì lựa chọn kia ghi "Other, specify"; chọn "Other, specify" (bản tiếng Anh) thì lựa chọn kia ghi "Việt Nam".
    /// </summary>
    [Fact]
    public void LanguageBy_Nationality_EachOptionIsWrittenInTheLanguageItLeadsTo()
    {
        var definition = Bm03();
        static TemplateBlock Nationality(TemplateDefinition version) => version.InputBlocks.Single(b => b.Key == "nationality");
        static string[] Labels(TemplateDefinition version) => [.. Nationality(version).Options!.Select(o => o.Label)];

        var vietnamese = Assert.Single(definition.PrintedVersions(new JsonObject { ["nationality"] = "vietnam" }));
        var english = Assert.Single(definition.PrintedVersions(new JsonObject { ["nationality"] = "other" }));

        Assert.Equal(["Việt Nam", "Other, specify"], Labels(vietnamese));
        Assert.Equal(["Việt Nam", "Other, specify"], Labels(english));
        Assert.All(definition.PrintedVersions([]), version => Assert.Equal(["Việt Nam", "Other, specify"], Labels(version)));
        // Câu hỏi, giá trị lựa chọn và các câu khác giữ theo từng bản.
        Assert.Equal("Quốc tịch", Nationality(vietnamese).Label);
        Assert.Equal("Nationality", Nationality(english).Label);
        Assert.Equal(["vietnam", "other"], Nationality(english).Options!.Select(o => o.Value));
        Assert.Equal(
            definition.English!.InputBlocks.Single(b => b.Key == "religion").Options!.Select(o => o.Label),
            english.InputBlocks.Single(b => b.Key == "religion").Options!.Select(o => o.Label));
        Assert.Equal(definition.InputBlocks.Select(b => b.Key), vietnamese.InputBlocks.Select(b => b.Key));
        // Mẫu đã lưu không đổi: quy tắc chỉ áp khi hiển thị và in.
        Assert.Equal(["Việt Nam", "Khác, ghi rõ"], Labels(definition));
        Assert.Equal(["Vietnam", "Other, specify"], Labels(definition.English!));
    }

    [Fact]
    public void LanguageBy_MustPointToAChoiceWithEnglishValues()
    {
        var definition = Bm03();

        Assert.Empty(TemplateDefinitionValidator.Validate(definition));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(definition with { English = null }),
            e => e.Contains("languageBy", StringComparison.Ordinal));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(definition with { LanguageBy = new TemplateLanguageBy("ethnicity", ["other"]) }),
            e => e.Contains("\"ethnicity\" phải là khóa một câu hỏi lựa chọn", StringComparison.Ordinal));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(definition with { LanguageBy = new TemplateLanguageBy("nationality", ["japan"]) }),
            e => e.Contains("\"japan\" không phải lựa chọn", StringComparison.Ordinal));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(definition with { LanguageBy = new TemplateLanguageBy("nationality", []) }),
            e => e.Contains("ít nhất một giá trị", StringComparison.Ordinal));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(definition with { LanguageBy = new TemplateLanguageBy("examType", ["onDemand"]) }),
            e => e.Contains("người ký chọn khi ký", StringComparison.Ordinal));
    }
}
