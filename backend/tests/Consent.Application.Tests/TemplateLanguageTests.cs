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
                .. english.Sections.Skip(1),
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
                    Blocks = [.. english.Sections[0].Blocks.Select(b => b.Key == "educationLevel" ? b with { Required = false } : b)],
                },
                .. english.Sections.Skip(1),
            ],
        });

        Assert.Contains(TemplateDefinitionValidator.Validate(definition), e => e.Contains("educationLevel", StringComparison.Ordinal));
    }

    /// <summary>
    /// Quyết định 203: định nghĩa dán vào còn sót chữ <c>null</c> trong danh sách nào, ở đầu hay ở cuối, thì chỉ đúng chỗ, không lỗi
    /// máy chủ.
    /// </summary>
    [Fact]
    public void NullItem_InAnyList_IsReportedWithItsPlace()
    {
        foreach (var template in SampleConsentTemplates.All.Concat(DefaultConsentTemplates.All))
        {
            var json = JsonNode.Parse(template.ContentJson)!;
            foreach (var list in Lists(json).ToList())
            {
                foreach (var index in new[] { 0, list.Count })
                {
                    list.Insert(index, null);
                    var (definition, errors) = TemplateDefinitionValidator.Parse(json.ToJsonString());
                    list.RemoveAt(index);

                    Assert.Null(definition);
                    Assert.Contains($" {list.GetPath()[2..]}[{index}] ", Assert.Single(errors), StringComparison.Ordinal);
                }
            }

            Assert.Empty(TemplateDefinitionValidator.Parse(json.ToJsonString()).Errors);
        }

        static IEnumerable<JsonArray> Lists(JsonNode? node) => node switch
        {
            JsonArray list => list.SelectMany(Lists).Prepend(list),
            JsonObject item => item.SelectMany(property => Lists(property.Value)),
            _ => [],
        };
    }

    /// <summary>Quyết định 203: dấu ghi chú của lựa chọn phải giống nhau ở hai bản, lời ghi chú thì dịch.</summary>
    [Fact]
    public void EnglishVersion_WithDifferentNoteMark_IsRejected()
    {
        var definition = WithEnglish(english => english with
        {
            Sections =
            [
                .. english.Sections.Select(s => s with
                {
                    Blocks = [.. s.Blocks.Select(b => b.Key == "examType"
                        ? b with { Options = [.. b.Options!.Select(o => o.Value == "insurance" ? o with { Mark = "(1)" } : o)] }
                        : b)],
                }),
            ],
        });

        Assert.Contains(TemplateDefinitionValidator.Validate(definition), e => e.Contains("examType", StringComparison.Ordinal));
        Assert.Empty(TemplateDefinitionValidator.Validate(Bm03()));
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
        // Quyết định 171: mẫu thật không chọn ngôn ngữ theo quốc tịch nữa; tùy chọn vẫn dùng được cho mẫu khác.
        Assert.Null(Bm03().LanguageBy);
        var definition = Bm03() with { LanguageBy = new TemplateLanguageBy("nationality", ["other"]) };

        Assert.Equal([definition], definition.PrintedVersions(new JsonObject { ["nationality"] = "vietnam" }));
        Assert.Equal([definition.English!], definition.PrintedVersions(new JsonObject { ["nationality"] = "other" }));
        // Chưa trả lời (xem trước mẫu, phiếu nháp): in cả hai bản.
        Assert.Equal([definition, definition.English!], definition.PrintedVersions([]));
        Assert.Equal([definition, definition.English!], definition.PrintedVersions(new JsonObject { ["nationality"] = "" }));
        // Mẫu không chọn theo câu trả lời: luôn cả hai bản (quyết định 104).
        var always = definition with { LanguageBy = null };
        Assert.Equal([always, always.English!], always.PrintedVersions(new JsonObject { ["nationality"] = "other" }));
    }

    [Fact]
    public void LanguageBy_MustPointToAChoiceWithEnglishValues()
    {
        var definition = Bm03() with { LanguageBy = new TemplateLanguageBy("nationality", ["other"]) };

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
