using System.Text.Json;
using System.Text.RegularExpressions;

namespace Consent.Application.ConsentTemplates;

/// <summary>
/// Kiểm tra cấu trúc định nghĩa mẫu trước khi lưu/phát hành: kiểu khối hợp lệ, tên trường không trùng, lựa chọn đủ,
/// điều kiện hiển thị trỏ tới trường đứng trước, câu hỏi tính điểm có điểm cho mọi lựa chọn…
/// </summary>
public static partial class TemplateDefinitionValidator
{
    public const int MaxTextLength = 4000;
    public const int MaxLabelLength = 500;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    /// <summary>Đọc và kiểm tra JSON. Trả về định nghĩa hợp lệ, hoặc danh sách lỗi (tiếng Việt).</summary>
    public static (TemplateDefinition? Definition, IReadOnlyList<string> Errors) Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (null, ["Định nghĩa mẫu trống."]);
        }

        var definition = TemplateJson.TryDeserialize(json, out var error);
        if (definition is null)
        {
            return (null, [error ?? "Định nghĩa mẫu không hợp lệ."]);
        }

        using var document = JsonDocument.Parse(json);
        if (NullItem(document.RootElement) is { } place)
        {
            return (null, [$"Định nghĩa mẫu còn sót chữ null ở {place[1..]} (đếm từ 0): xóa chữ này."]);
        }

        var errors = Validate(definition);
        return errors.Count == 0 ? (definition, errors) : (null, errors);
    }

    /// <summary>
    /// Chỗ đầu tiên có phần tử <c>null</c> nằm trong một danh sách, ví dụ <c>.sections[1].blocks[0].options[2]</c>. Không danh
    /// sách nào của định nghĩa được có phần tử trống, nên các phép kiểm tra phía sau không phải xét từng danh sách.
    /// </summary>
    private static string? NullItem(JsonElement node, string place = "") => node.ValueKind switch
    {
        JsonValueKind.Object => node.EnumerateObject()
            .Select(property => NullItem(property.Value, $"{place}.{property.Name}"))
            .FirstOrDefault(found => found is not null),
        JsonValueKind.Array => node.EnumerateArray()
            .Select((item, index) => item.ValueKind == JsonValueKind.Null ? $"{place}[{index}]" : NullItem(item, $"{place}[{index}]"))
            .FirstOrDefault(found => found is not null),
        _ => null,
    };

    public static IReadOnlyList<string> Validate(TemplateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(definition.Title))
        {
            errors.Add("Thiếu tiêu đề phiếu.");
        }

        if (definition.Sections is not { Count: > 0 })
        {
            errors.Add("Mẫu phải có ít nhất một phần.");
            return errors;
        }

        // Tên trường đã khai báo (theo thứ tự) → khối, để kiểm tra điều kiện và tổng điểm chỉ trỏ tới trường đứng trước.
        var declared = new Dictionary<string, TemplateBlock>(StringComparer.Ordinal);
        for (var s = 0; s < definition.Sections.Count; s++)
        {
            var section = definition.Sections[s];
            if (section?.Blocks is null)
            {
                errors.Add($"Phần {s + 1}: thiếu danh sách khối.");
                continue;
            }

            for (var b = 0; b < section.Blocks.Count; b++)
            {
                var block = section.Blocks[b];
                var where = $"Phần {s + 1}, khối {b + 1}";
                if (block is null || !BlockTypes.All.Contains(block.Type ?? string.Empty))
                {
                    errors.Add($"{where}: kiểu khối không hợp lệ.");
                    continue;
                }

                ValidateBlock(block, where, declared, errors);
                if (BlockTypes.IsInput(block.Type!) && block.Key is not null && KeyPattern().IsMatch(block.Key))
                {
                    if (!declared.TryAdd(block.Key, block))
                    {
                        errors.Add($"{where}: tên trường \"{block.Key}\" bị trùng.");
                    }
                }
            }
        }

        ValidateDocumentControl(definition.DocumentControl, errors);
        if (definition.MedicalRecordStyle && definition.DocumentControl is not { TitleInHead: false, Code.Length: > 0 })
        {
            errors.Add("Kiểu tờ hồ sơ bệnh án (\"medicalRecordStyle\") cần mã số ở \"documentControl\" và không dùng cùng \"titleInHead\".");
        }

        if (definition.PaperFormStyle
            && (definition.MedicalRecordStyle || definition.DocumentControl is not { TitleInHead: false, Code.Length: > 0 }))
        {
            errors.Add(
                "Kiểu tờ phiếu giấy (\"paperFormStyle\") cần mã số ở \"documentControl\", không dùng cùng \"titleInHead\" hoặc \"medicalRecordStyle\".");
        }

        ValidatePatientLines(definition.PatientLines, declared, errors);
        if (definition.PatientTitle is { } patientTitle
            && (definition.PatientLines is null || patientTitle.Length is 0 or > MaxLabelLength))
        {
            errors.Add($"Tên phần thông tin người bệnh (\"patientTitle\"): 1–{MaxLabelLength} ký tự, chỉ dùng cùng \"patientLines\".");
        }
        ValidateSignatures(definition.Signatures, errors);
        ValidateSectionSigners(definition, errors);
        if (definition.Footnote is { Length: > TemplateDefinition.MaxFootnoteLength })
        {
            errors.Add($"Ghi chú cuối phiếu (\"footnote\"): tối đa {TemplateDefinition.MaxFootnoteLength} ký tự.");
        }

        ValidateLanguage(definition, errors);
        return errors;
    }

    /// <summary>
    /// Ngôn ngữ và bản tiếng Anh (quyết định 104): bản tiếng Anh ghi <c>"language": "en"</c>, không lồng bản khác, hợp lệ như
    /// một mẫu và cùng cấu trúc với bản tiếng Việt để dữ liệu phiếu dùng chung cho cả hai.
    /// </summary>
    private static void ValidateLanguage(TemplateDefinition definition, List<string> errors)
    {
        if (definition.Language is not (null or TemplateDefinition.LanguageVietnamese or TemplateDefinition.LanguageEnglish))
        {
            errors.Add("Ngôn ngữ (\"language\") chỉ nhận \"vi\" hoặc \"en\".");
        }

        if (definition.English is not { } english)
        {
            if (definition.LanguageBy is not null)
            {
                errors.Add("Chọn bản in theo câu trả lời (\"languageBy\") cần có bản tiếng Anh (\"english\").");
            }

            return;
        }

        ValidateLanguageBy(definition, errors);

        if (definition.IsEnglish)
        {
            errors.Add("Bản tiếng Anh (\"english\") chỉ khai báo ở bản tiếng Việt.");
            return;
        }

        if (!english.IsEnglish)
        {
            errors.Add("Bản tiếng Anh (\"english\") phải ghi \"language\": \"en\".");
        }

        if (english.English is not null)
        {
            errors.Add("Bản tiếng Anh (\"english\") không được chứa bản tiếng Anh khác.");
            return;
        }

        errors.AddRange(Validate(english).Select(e => $"Bản tiếng Anh: {e}"));

        // Bản nào còn lỗi thì báo lỗi đó trước, chưa so hai bản.
        if (errors.Count == 0)
        {
            errors.AddRange(StructureDifferences(definition, english).Select(e => $"Bản tiếng Anh khác cấu trúc bản tiếng Việt: {e}"));
        }
    }

    /// <summary>Câu hỏi chọn bản in (quyết định 107): câu hỏi lựa chọn có thật, giá trị tiếng Anh là lựa chọn của câu đó.</summary>
    private static void ValidateLanguageBy(TemplateDefinition definition, List<string> errors)
    {
        if (definition.LanguageBy is not { } by)
        {
            return;
        }

        var block = definition.InputBlocks.FirstOrDefault(b => string.Equals(b.Key, by.Key, StringComparison.Ordinal));
        if (block is null || block.Type != BlockTypes.Choice)
        {
            errors.Add($"Chọn bản in theo câu trả lời: \"{by.Key}\" phải là khóa một câu hỏi lựa chọn (choice).");
            return;
        }

        if (block.SignerChoice)
        {
            errors.Add($"Chọn bản in theo câu trả lời: \"{by.Key}\" không được là câu người ký chọn khi ký.");
        }

        if (by.English is not { Count: > 0 })
        {
            errors.Add("Chọn bản in theo câu trả lời: cần ít nhất một giá trị dùng bản tiếng Anh (\"english\").");
            return;
        }

        var values = (block.Options ?? []).Select(o => o.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var value in by.English.Where(v => !values.Contains(v)))
        {
            errors.Add($"Chọn bản in theo câu trả lời: \"{value}\" không phải lựa chọn của câu \"{by.Key}\".");
        }
    }

    /// <summary>Những chỗ bản tiếng Anh khác cấu trúc bản tiếng Việt (chỉ được khác chữ).</summary>
    private static IEnumerable<string> StructureDifferences(TemplateDefinition vietnamese, TemplateDefinition english)
    {
        var vi = vietnamese.InputBlocks.ToList();
        var en = english.InputBlocks.ToList();
        if (vi.Count != en.Count)
        {
            yield return $"số trường {en.Count}, bản tiếng Việt {vi.Count}.";
            yield break;
        }

        for (var i = 0; i < vi.Count; i++)
        {
            if (StructureKey(vi[i]) != StructureKey(en[i]))
            {
                yield return $"trường thứ {i + 1} (\"{en[i].Key}\") phải cùng tên, kiểu, bắt buộc, lựa chọn (kể cả dấu ghi chú \"mark\"), điều kiện hiển thị như trường \"{vi[i].Key}\".";
            }
        }

        if (LinesKey(vietnamese.PatientLines) != LinesKey(english.PatientLines))
        {
            yield return "dòng thông tin người bệnh (\"patientLines\") phải cùng thứ tự thông tin và trường.";
        }

        if (SignersKey(vietnamese) != SignersKey(english))
        {
            yield return "khối chữ ký phải cùng cách ký (ý kiến Đồng ý/Từ chối, các bước xác nhận, lời xác nhận bắt buộc, ô ký cuối phần).";
        }
    }

    private static string StructureKey(TemplateBlock block) => string.Join(
        "|",
        block.Key,
        block.Type,
        block.Required,
        block.RequireAll,
        block.MinItems,
        block.MaxItems,
        block.MaxLength,
        block.Pattern,
        block.WarnPattern,
        block.PrintWhenEmpty,
        string.Join(",", block.Choices ?? []),
        block.SearchList,
        block.DefaultValue,
        block.Prefill,
        block.SignerChoice,
        block.ValueFrom,
        block.Formula,
        string.Join(",", block.Inputs ?? []),
        string.Join(",", block.SumOf ?? []),
        string.Join(",", (block.Options ?? []).Select(o => $"{o.Value}:{o.Score}:{o.Min}:{o.Max}:{o.Mark}")),
        string.Join(",", (block.Columns ?? []).Select(c => c.Key)),
        string.Join(",", (block.Levels ?? []).Select(l => $"{l.Code}:{l.Min}")),
        block.VisibleWhen is { } w ? $"{w.Field}:{string.Join(",", w.In ?? [])}:{w.MinLevel}" : string.Empty);

    private static string LinesKey(IReadOnlyList<IReadOnlyList<PatientLineItem>>? lines) => string.Join(
        ";", (lines ?? []).Select(line => string.Join(",", line.Select(i => $"{i.Patient}/{i.Field}/{i.Other}/{i.Indent}"))));

    private static string SignersKey(TemplateDefinition definition)
    {
        var signatures = definition.Signatures;
        return string.Join(
            "|",
            signatures?.RequiresDecision ?? true,
            string.Join(",", (signatures?.Steps ?? []).Select(s => $"{s.Key}:{s.RoleCode}")),
            signatures?.Statement is { } statement ? $"statement:{statement.Required}" : string.Empty,
            string.Join(",", definition.Sections.Select(s => s.Signer)));
    }

    /// <summary>
    /// Ô ký in cuối phần (<see cref="TemplateSection.Signer"/>): người bệnh, xác nhận cuối hoặc một bước xác nhận trung gian của
    /// mẫu; mỗi người ký in ở một phần.
    /// </summary>
    private static void ValidateSectionSigners(TemplateDefinition definition, List<string> errors)
    {
        var known = new HashSet<string>(StringComparer.Ordinal) { TemplateSection.PatientSigner, TemplateSection.HospitalSigner };
        known.UnionWith(definition.Signatures?.Steps?.Select(step => step?.Key).OfType<string>() ?? []);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        for (var s = 0; s < definition.Sections.Count; s++)
        {
            if (definition.Sections[s]?.Signer is not { } signer)
            {
                continue;
            }

            if (!known.Contains(signer))
            {
                errors.Add($"Phần {s + 1}: người ký cuối phần (\"signer\") chỉ nhận \"patient\", \"hospital\" hoặc mã một bước xác nhận của mẫu.");
            }
            else if (!placed.Add(signer))
            {
                errors.Add($"Phần {s + 1}: người ký \"{signer}\" đã in ở cuối một phần khác.");
            }
        }
    }

    private static void ValidateDocumentControl(TemplateDocumentControl? control, List<string> errors)
    {
        if (control is not null
            && new[]
                {
                    control.Code, control.IssueNo, control.EffectiveDate, control.CodeLabel, control.IssueNoLabel, control.EffectiveDateLabel,
                }
                .Any(v => v is { Length: > TemplateDocumentControl.MaxLength }))
        {
            errors.Add(
                $"Mã tài liệu (\"documentControl\"): mã số, lần ban hành, ngày hiệu lực và các nhãn mỗi mục tối đa {TemplateDocumentControl.MaxLength} ký tự.");
        }

        if (control is { UnitInHead: true, TitleInHead: false })
        {
            errors.Add("Mã tài liệu (\"documentControl\"): \"unitInHead\" (tên đơn vị trên logo) chỉ dùng kèm \"titleInHead\".");
        }
    }

    /// <summary>Dòng thông tin người bệnh: mỗi mục là đúng một thông tin hồ sơ hoặc một trường "nhãn: giá trị" của mẫu.</summary>
    private static void ValidatePatientLines(
        IReadOnlyList<IReadOnlyList<PatientLineItem>>? lines, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        if (lines is null)
        {
            return;
        }

        if (lines.Count is 0 or > PatientLineSources.MaxLines)
        {
            errors.Add($"Dòng thông tin người bệnh (\"patientLines\"): từ 1 đến {PatientLineSources.MaxLines} dòng.");
            return;
        }

        var fields = new HashSet<string>(StringComparer.Ordinal);
        for (var l = 0; l < lines.Count; l++)
        {
            var where = $"Dòng thông tin người bệnh {l + 1}";
            if (lines[l] is not { Count: > 0 and <= PatientLineSources.MaxItemsPerLine } items)
            {
                errors.Add($"{where}: có 1 hoặc {PatientLineSources.MaxItemsPerLine} mục.");
                continue;
            }

            foreach (var item in items)
            {
                ValidatePatientLineItem(item, where, declared, fields, errors);
            }
        }
    }

    private static void ValidatePatientLineItem(
        PatientLineItem? item, string where, Dictionary<string, TemplateBlock> declared, HashSet<string> fields, List<string> errors)
    {
        if (item is null || (!item.IsLabelOnly && (item.Patient is null) == (item.Field is null)))
        {
            errors.Add(
                $"{where}: mỗi mục ghi đúng một trong hai: \"patient\" (thông tin trong hồ sơ) hoặc \"field\" (trường của phiếu); dòng chỉ có chữ thì chỉ ghi \"label\".");
            return;
        }

        if (item.IsLabelOnly && item.Options is not null)
        {
            errors.Add($"{where}: dòng chỉ có chữ (\"label\") không có \"options\".");
        }

        if (item.Patient is { } source && !PatientLineSources.DefaultLabels.ContainsKey(source))
        {
            errors.Add($"{where}: \"{source}\" không in được (chỉ có: {string.Join(", ", PatientLineSources.DefaultLabels.Keys)}).");
        }

        TemplateBlock? field = null;
        if (item.Field is { } key)
        {
            if (!declared.TryGetValue(key, out field) || !(BlockTypes.CanShareLine(field.Type) || IsChoice(field.Type)))
            {
                errors.Add($"{where}: \"{key}\" phải là trường văn bản, ngày, ngày giờ, trường tự tính hoặc câu hỏi chọn của mẫu.");
                field = null;
            }
            else if (!fields.Add(key))
            {
                errors.Add($"{where}: trường \"{key}\" đã in ở dòng khác.");
            }
            else if (field.Options?.Any(o => o?.Note is not null) == true)
            {
                errors.Add($"{where}: câu hỏi \"{key}\" có ghi chú ở lựa chọn (\"note\") nên phải in ở thân phiếu.");
            }
        }

        if (item.Label is { Length: > MaxLabelLength })
        {
            errors.Add($"{where}: nhãn tối đa {MaxLabelLength} ký tự.");
        }

        ValidatePatientLineOther(item, field, where, declared, fields, errors);
        if (item.Options is not { } options)
        {
            return;
        }

        if (item.Patient is not null)
        {
            if (item.Patient != PatientLineSources.Gender || options.Count != 2 || options.Any(o => string.IsNullOrWhiteSpace(o) || o.Length > 100))
            {
                errors.Add($"{where}: \"options\" của thông tin hồ sơ chỉ dùng cho giới tính, gồm đúng hai nhãn (Nam, Nữ), mỗi nhãn tối đa 100 ký tự.");
            }
        }
        else if (field is not null
                 && (field.Type != BlockTypes.Text || options.Count is < 2 or > PatientLineItem.MaxFieldOptions
                     || options.Any(o => string.IsNullOrWhiteSpace(o) || o.Length > 100)))
        {
            errors.Add(
                $"{where}: \"options\" của trường chỉ dùng cho trường văn bản, từ 2 đến {PatientLineItem.MaxFieldOptions} nhãn (nhãn cuối là \"Khác\"), mỗi nhãn tối đa 100 ký tự.");
        }
    }

    /// <summary><c>other</c>: trường văn bản in tiếp sau các ô của một câu hỏi chọn (ví dụ "Khác (Other): …").</summary>
    private static void ValidatePatientLineOther(
        PatientLineItem item, TemplateBlock? field, string where, Dictionary<string, TemplateBlock> declared, HashSet<string> fields, List<string> errors)
    {
        if (item.Other is not { } other)
        {
            return;
        }

        if (field is null || !IsChoice(field.Type))
        {
            errors.Add($"{where}: \"other\" chỉ dùng kèm một câu hỏi chọn của mẫu (\"field\").");
        }
        else if (!declared.TryGetValue(other, out var block) || block.Type != BlockTypes.Text)
        {
            errors.Add($"{where}: \"other\" phải là trường văn bản của mẫu.");
        }
        else if (!fields.Add(other))
        {
            errors.Add($"{where}: trường \"{other}\" đã in ở dòng khác.");
        }
    }

    private static bool IsChoice(string type) => type is BlockTypes.Choice or BlockTypes.MultiChoice;

    private static void ValidateSignatures(TemplateSignatures? signatures, List<string> errors)
    {
        if (signatures is null)
        {
            return;
        }

        if (signatures.Decision is not (null or TemplateSignatures.DecisionRequired or TemplateSignatures.DecisionNone))
        {
            errors.Add("Khối chữ ký: \"decision\" chỉ nhận \"required\" (bắt buộc chọn Đồng ý/Từ chối) hoặc \"none\" (chỉ ký xác nhận).");
        }

        if (signatures.Place is { } place && (string.IsNullOrWhiteSpace(place) || place.Length > TemplateSignatures.MaxPlaceLength))
        {
            errors.Add($"Khối chữ ký: địa danh (\"place\") từ 1 đến {TemplateSignatures.MaxPlaceLength} ký tự.");
        }

        foreach (var label in new[]
                 {
                     signatures.Patient, signatures.Representative, signatures.Hospital, signatures.HospitalHint, signatures.PatientHint,
                     signatures.DecisionLabel, signatures.AgreeLabel, signatures.RefuseLabel,
                 })
        {
            if (label is { Length: > MaxLabelLength })
            {
                errors.Add($"Khối chữ ký: nhãn quá dài (tối đa {MaxLabelLength} ký tự).");
                return;
            }
        }

        ValidateSteps(signatures.Steps, errors);
        ValidateStatement(signatures.Statement, errors);
    }

    private static void ValidateStatement(TemplateStatement? statement, List<string> errors)
    {
        if (statement is null)
        {
            return;
        }

        if (statement.Label is { Length: > MaxLabelLength })
        {
            errors.Add($"Khối chữ ký, lời xác nhận: nhãn tối đa {MaxLabelLength} ký tự.");
        }

        var suggestions = statement.Suggestions ?? [];
        if (suggestions.Count > TemplateStatement.MaxSuggestions)
        {
            errors.Add($"Khối chữ ký, lời xác nhận: tối đa {TemplateStatement.MaxSuggestions} câu gợi ý.");
        }

        if (suggestions.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > TemplateStatement.MaxLength))
        {
            errors.Add($"Khối chữ ký, lời xác nhận: câu gợi ý không được trống, tối đa {TemplateStatement.MaxLength} ký tự.");
        }
    }

    private static void ValidateSteps(IReadOnlyList<TemplateConfirmationStep>? steps, List<string> errors)
    {
        if (steps is null)
        {
            return;
        }

        if (steps.Count > TemplateSignatures.MaxSteps)
        {
            errors.Add($"Khối chữ ký: tối đa {TemplateSignatures.MaxSteps} bước xác nhận.");
            return;
        }

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var where = $"Khối chữ ký, bước {i + 1}";
            if (step is null)
            {
                errors.Add($"{where}: trống.");
                continue;
            }

            if (!KeyPattern().IsMatch(step.Key ?? string.Empty))
            {
                errors.Add($"{where}: mã bước phải bắt đầu bằng chữ cái, chỉ gồm chữ không dấu, số, dấu gạch dưới (tối đa 50 ký tự).");
            }

            if (!RoleCodePattern().IsMatch(step.RoleCode ?? string.Empty))
            {
                errors.Add($"{where}: mã vai trò không hợp lệ (ví dụ NURSE).");
            }

            if (string.IsNullOrWhiteSpace(step.Label) || step.Label.Length > MaxLabelLength
                || step.Hint is { Length: > MaxLabelLength })
            {
                errors.Add($"{where}: phải có nhãn, nhãn và ghi chú tối đa {MaxLabelLength} ký tự.");
            }
        }

        if (steps.Where(s => s?.Key is not null).Select(s => s.Key).Distinct(StringComparer.Ordinal).Count()
            != steps.Count(s => s?.Key is not null))
        {
            errors.Add("Khối chữ ký: mã bước xác nhận bị trùng.");
        }
    }

    /// <summary>Số lựa chọn tối đa của một câu hỏi in thành hàng bảng (mỗi lựa chọn một ô).</summary>
    private const int MaxRowOptions = 4;

    private static void ValidateBlock(TemplateBlock block, string where, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        if (block.SameLine && !BlockTypes.CanShareLine(block.Type))
        {
            errors.Add($"{where}: \"sameLine\" (in cùng dòng với trường đứng trước) chỉ dùng cho trường văn bản, ngày, ngày giờ hoặc trường tự tính.");
        }

        if (block.PrintOptionsOnly && block.Type is not (BlockTypes.Choice or BlockTypes.MultiChoice))
        {
            errors.Add($"{where}: \"printOptionsOnly\" (chỉ in các ô lựa chọn) chỉ dùng cho câu hỏi chọn một hoặc chọn nhiều.");
        }

        if (block.SignerChoice && (block.Type != BlockTypes.Choice || block.VisibleWhen is not null || block.ValueFrom is not null))
        {
            errors.Add($"{where}: \"signerChoice\" (người ký chọn khi ký) chỉ dùng cho câu hỏi chọn một, không có điều kiện hiển thị hay tự chọn.");
        }

        if (block.VisibleWhen is { Field: { } dependsOn } && declared.TryGetValue(dependsOn, out var signerSource) && signerSource.SignerChoice)
        {
            errors.Add($"{where}: điều kiện hiển thị không được dựa trên câu người ký chọn khi ký (\"{dependsOn}\").");
        }

        if (block.SumOf?.Any(k => declared.TryGetValue(k, out var summed) && summed.SignerChoice) == true)
        {
            errors.Add($"{where}: tổng điểm không được tính từ câu người ký chọn khi ký.");
        }

        if (block.Layout == TemplateBlock.LayoutStart && !(block.Type == BlockTypes.Paragraph && block.Heading))
        {
            errors.Add($"{where}: kiểu trình bày \"start\" chỉ dùng cho đoạn văn tiêu đề (\"heading\").");
        }

        if (block.Layout == TemplateBlock.LayoutNote && (block.Type != BlockTypes.Paragraph || block.Heading))
        {
            errors.Add($"{where}: kiểu trình bày \"note\" (ghi chú chữ nhỏ dưới đường kẻ) chỉ dùng cho đoạn văn, không kèm \"heading\".");
        }

        if (block.Layout == TemplateBlock.LayoutRow
            && (block.Type != BlockTypes.Choice || block.PrintOptionsOnly || block.Options is not { Count: >= 2 and <= MaxRowOptions }))
        {
            errors.Add($"{where}: \"layout\": \"row\" (một hàng của bảng) chỉ dùng cho câu hỏi chọn một có từ 2 đến {MaxRowOptions} lựa chọn, không kèm \"printOptionsOnly\".");
        }

        if (block.Box && block.Type != BlockTypes.List)
        {
            errors.Add($"{where}: \"box\" (in trong khung) chỉ dùng cho danh sách cố định.");
        }

        if (block.Heading && block.Type != BlockTypes.Paragraph)
        {
            errors.Add($"{where}: \"heading\" (in thành tiêu đề mục) chỉ dùng cho đoạn văn.");
        }

        switch (block.Type)
        {
            case BlockTypes.Paragraph:
                RequireText(block.Text, $"{where}: đoạn văn trống.", errors);
                return;
            case BlockTypes.List:
                if (block.Items is not { Count: > 0 } || block.Items.Any(string.IsNullOrWhiteSpace))
                {
                    errors.Add($"{where}: danh sách phải có ít nhất một dòng và không có dòng trống.");
                }

                return;
        }

        if (block.Key is null || !KeyPattern().IsMatch(block.Key))
        {
            errors.Add($"{where}: tên trường phải bắt đầu bằng chữ cái, chỉ gồm chữ không dấu, số, dấu gạch dưới (tối đa 50 ký tự).");
        }

        RequireText(block.Label, $"{where}: thiếu nhãn.", errors);
        if (block.MaxLength is <= 0 or > MaxTextLength)
        {
            errors.Add($"{where}: độ dài tối đa phải từ 1 đến {MaxTextLength}.");
        }

        ValidatePattern(block.Pattern, where, errors);
        ValidatePattern(block.WarnPattern, where, errors);
        if ((block.WarnPattern is null) != string.IsNullOrWhiteSpace(block.WarnMessage)
            || (block.WarnPattern is not null && block.Type != BlockTypes.Text))
        {
            errors.Add($"{where}: cảnh báo khi nhập (\"warnPattern\") chỉ dùng cho trường văn bản và phải kèm lời cảnh báo (\"warnMessage\").");
        }

        if (block.Choices is { } choices
            && (block.Type != BlockTypes.Text
                || choices.Count is < TemplateBlock.MinChoices or > TemplateBlock.MaxChoices
                || choices.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > (block.MaxLength ?? MaxTextLength))
                || choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Count))
        {
            errors.Add(
                $"{where}: danh sách chọn (\"choices\") chỉ dùng cho trường văn bản, từ {TemplateBlock.MinChoices} đến {TemplateBlock.MaxChoices} giá trị khác nhau, không trống, không quá độ dài tối đa của trường.");
        }

        if (block.SearchList && block.Choices is null)
        {
            errors.Add($"{where}: \"searchList\" chỉ dùng cho trường văn bản có danh sách chọn (\"choices\").");
        }

        if (block.DefaultValue is { } initial
            && (block.Type != BlockTypes.Text || block.Choices is not null || string.IsNullOrWhiteSpace(initial)
                || initial.Length > (block.MaxLength ?? MaxTextLength)))
        {
            errors.Add(
                $"{where}: giá trị mặc định (\"defaultValue\") chỉ dùng cho trường văn bản không có \"choices\", không trống, không quá độ dài tối đa của trường.");
        }

        if (block.PrintWhenEmpty is { } source
            && (block.Type != BlockTypes.Text || source == block.Key || !declared.TryGetValue(source, out var other) || other.Type != BlockTypes.Text))
        {
            errors.Add($"{where}: \"printWhenEmpty\" chỉ dùng cho trường văn bản và phải là một trường văn bản đứng trước.");
        }

        if (block.Prefill is not null && !PrefillSources.All.Contains(block.Prefill))
        {
            errors.Add($"{where}: nguồn tự điền \"{block.Prefill}\" không được hỗ trợ.");
        }

        switch (block.Type)
        {
            case BlockTypes.Choice:
            case BlockTypes.MultiChoice:
                ValidateOptions(block, where, errors);
                ValidateOptionNotes(block, where, declared, errors);
                ValidateValueFrom(block, where, declared, errors);
                break;
            case BlockTypes.Repeater:
                ValidateColumns(block, where, errors);
                break;
            case BlockTypes.Score:
                ValidateScore(block, where, declared, errors);
                break;
            case BlockTypes.Computed:
                ValidateComputed(block, where, declared, errors);
                break;
        }

        if (block.MinItems is < 0 || block.MaxItems is < 1 || (block.MinItems ?? 0) > (block.MaxItems ?? int.MaxValue))
        {
            errors.Add($"{where}: số mục tối thiểu/tối đa không hợp lệ.");
        }

        if (block.VisibleWhen is { } condition)
        {
            ValidateCondition(condition, where, declared, errors);
        }
    }

    private static void ValidateOptions(TemplateBlock block, string where, List<string> errors)
    {
        if (block.Options is not { Count: > 0 })
        {
            errors.Add($"{where}: phải có ít nhất một lựa chọn.");
            return;
        }

        if (block.Options.Any(o => o is null || string.IsNullOrWhiteSpace(o.Value) || string.IsNullOrWhiteSpace(o.Label)))
        {
            errors.Add($"{where}: mỗi lựa chọn phải có giá trị và nhãn.");
            return;
        }

        if (block.Options.Select(o => o.Value).Distinct(StringComparer.Ordinal).Count() != block.Options.Count)
        {
            errors.Add($"{where}: giá trị các lựa chọn bị trùng.");
        }

        var scored = block.Options.Count(o => o.Score is not null);
        if (scored != 0 && (scored != block.Options.Count || block.Type != BlockTypes.Choice))
        {
            errors.Add($"{where}: câu hỏi tính điểm phải là chọn một và có điểm cho mọi lựa chọn.");
        }
    }

    /// <summary>Ghi chú của lựa chọn (quyết định 203): dấu và lời ghi chú đi cùng nhau, mỗi dấu dùng cho một lựa chọn trong cả mẫu.</summary>
    private static void ValidateOptionNotes(
        TemplateBlock block, string where, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        var noted = (block.Options ?? []).Where(o => o is not null && (o.Mark is not null || o.Note is not null)).ToList();
        if (noted.Count == 0)
        {
            return;
        }

        if (block.Layout == TemplateBlock.LayoutRow)
        {
            errors.Add($"{where}: lựa chọn có ghi chú (\"note\") không dùng cùng \"layout\": \"row\".");
        }

        if (noted.Any(o => string.IsNullOrWhiteSpace(o.Mark) || o.Mark.Length > TemplateOption.MaxMarkLength
                || string.IsNullOrWhiteSpace(o.Note) || o.Note.Length > TemplateOption.MaxNoteLength))
        {
            errors.Add(
                $"{where}: ghi chú của lựa chọn gồm dấu (\"mark\", tối đa {TemplateOption.MaxMarkLength} ký tự) và lời ghi chú (\"note\", tối đa {TemplateOption.MaxNoteLength} ký tự), không để trống mục nào.");
            return;
        }

        var others = declared.Values.SelectMany(b => b.Options ?? []).Select(o => o?.Mark).OfType<string>();
        var marks = noted.Select(o => o.Mark!).ToList();
        if (marks.Distinct(StringComparer.Ordinal).Count() != marks.Count || marks.Intersect(others, StringComparer.Ordinal).Any())
        {
            errors.Add($"{where}: dấu ghi chú (\"mark\") bị trùng, mỗi lựa chọn có ghi chú phải có dấu riêng.");
        }
    }

    private static void ValidateColumns(TemplateBlock block, string where, List<string> errors)
    {
        if (block.Columns is not { Count: > 0 })
        {
            errors.Add($"{where}: bảng phải có ít nhất một cột.");
            return;
        }

        foreach (var column in block.Columns)
        {
            if (column is null || !KeyPattern().IsMatch(column.Key ?? string.Empty) || string.IsNullOrWhiteSpace(column.Label))
            {
                errors.Add($"{where}: mỗi cột phải có tên trường hợp lệ và nhãn.");
                return;
            }

            ValidatePattern(column.Pattern, where, errors);
        }

        if (block.Columns.Select(c => c.Key).Distinct(StringComparer.Ordinal).Count() != block.Columns.Count)
        {
            errors.Add($"{where}: tên cột bị trùng.");
        }
    }

    private static void ValidateValueFrom(TemplateBlock block, string where, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        if (block.ValueFrom is null)
        {
            return;
        }

        if (block.Type != BlockTypes.Choice)
        {
            errors.Add($"{where}: chỉ câu hỏi chọn một mới tự chọn theo trường khác.");
        }

        if (!declared.TryGetValue(block.ValueFrom, out var source) || source.Type is not (BlockTypes.Computed or BlockTypes.Text))
        {
            errors.Add($"{where}: \"{block.ValueFrom}\" phải là trường văn bản hoặc trường tự tính đứng trước.");
        }

        if (block.Options?.Any(o => o is null || (o.Min is null && o.Max is null) || o.Min >= o.Max) == true)
        {
            errors.Add($"{where}: mỗi lựa chọn phải có khoảng giá trị \"min\" và/hoặc \"max\" (min < max).");
        }
    }

    private static void ValidateComputed(TemplateBlock block, string where, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        if (block.Formula is null || !ComputedFormulas.InputCounts.TryGetValue(block.Formula, out var count))
        {
            errors.Add($"{where}: công thức \"{block.Formula}\" không được hỗ trợ (hiện có: {string.Join(", ", ComputedFormulas.InputCounts.Keys)}).");
            return;
        }

        if (block.Inputs is null || block.Inputs.Count != count)
        {
            errors.Add($"{where}: công thức \"{block.Formula}\" cần đúng {count} trường đầu vào.");
            return;
        }

        foreach (var key in block.Inputs)
        {
            if (!declared.TryGetValue(key, out var input) || input.Type != BlockTypes.Text)
            {
                errors.Add($"{where}: \"{key}\" phải là trường văn bản đứng trước.");
            }
        }
    }

    private static void ValidateScore(TemplateBlock block, string where, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        if (block.SumOf is not { Count: > 0 })
        {
            errors.Add($"{where}: trường tính điểm phải liệt kê các câu hỏi được cộng.");
        }
        else
        {
            foreach (var key in block.SumOf)
            {
                if (!declared.TryGetValue(key, out var question) || question.Options is not { Count: > 0 }
                    || question.Options.Any(o => o.Score is null))
                {
                    errors.Add($"{where}: \"{key}\" phải là câu hỏi tính điểm đứng trước.");
                }
            }
        }

        if (block.Levels is not { Count: > 0 })
        {
            errors.Add($"{where}: phải có ít nhất một mức.");
            return;
        }

        var ordered = block.Levels.Zip(block.Levels.Skip(1)).All(pair => pair.First.Min < pair.Second.Min);
        var codes = block.Levels.Select(l => l.Code).Distinct(StringComparer.Ordinal).Count();
        if (!ordered || codes != block.Levels.Count || block.Levels.Any(l => string.IsNullOrWhiteSpace(l.Code) || string.IsNullOrWhiteSpace(l.Label)))
        {
            errors.Add($"{where}: các mức phải có mã, nhãn, không trùng mã và tăng dần theo điểm tối thiểu.");
        }
    }

    private static void ValidateCondition(TemplateCondition condition, string where, Dictionary<string, TemplateBlock> declared, List<string> errors)
    {
        if (!declared.TryGetValue(condition.Field ?? string.Empty, out var source))
        {
            errors.Add($"{where}: điều kiện hiển thị phải dựa trên một trường đứng trước.");
            return;
        }

        var hasIn = condition.In is { Count: > 0 };
        var hasLevel = !string.IsNullOrWhiteSpace(condition.MinLevel);
        if (hasIn == hasLevel)
        {
            errors.Add($"{where}: điều kiện hiển thị cần đúng một trong hai: danh sách giá trị hoặc mức tối thiểu.");
            return;
        }

        if (hasLevel && (source.Type != BlockTypes.Score || source.Levels?.Any(l => l.Code == condition.MinLevel) != true))
        {
            errors.Add($"{where}: mức \"{condition.MinLevel}\" không có trong trường điểm \"{condition.Field}\".");
        }

        if (hasIn && source.Type is BlockTypes.Choice or BlockTypes.MultiChoice
            && condition.In!.Any(v => source.Options?.Any(o => o.Value == v) != true))
        {
            errors.Add($"{where}: giá trị điều kiện không có trong lựa chọn của \"{condition.Field}\".");
        }
    }

    private static void ValidatePattern(string? pattern, string where, List<string> errors)
    {
        if (pattern is null)
        {
            return;
        }

        try
        {
            _ = new Regex(pattern, RegexOptions.None, RegexTimeout);
        }
        catch (ArgumentException)
        {
            errors.Add($"{where}: biểu thức kiểm tra định dạng không hợp lệ.");
        }
    }

    private static void RequireText(string? value, string message, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(message);
        }
        else if (value.Length > MaxTextLength)
        {
            errors.Add($"{message.Split(':')[0]}: nội dung quá dài (tối đa {MaxTextLength} ký tự).");
        }
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,49}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,49}$")]
    private static partial Regex RoleCodePattern();
}
