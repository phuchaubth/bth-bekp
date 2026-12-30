using System.Text.Json;
using System.Text.Json.Nodes;
using Consent.Domain.NursingReports;

namespace Consent.Application.NursingReports;

/// <summary>
/// Một dòng (khoa) của hai bảng theo khoa trên báo cáo mẫu Khám bệnh (quyết định 131), lưu kèm báo cáo: tên khoa lúc lưu
/// (<paramref name="Name"/>, tên viết tắt như bảng tổng hợp) và số của từng bảng; ô để trống là <c>null</c>.
/// </summary>
public sealed record NursingReportWardFigures(Guid DepartmentId, string Name, int? Waiting, int? NoBed)
{
    public bool HasNumbers => Waiting is not null || NoBed is not null;
}

/// <summary>
/// Số liệu và phần tick của một báo cáo khoa, lưu dạng JSON
/// <c>{"values":{khóa:số},"checks":{khóa:"ok"|"issue"},"form":phiên bản mẫu}</c>. Ô để trống thì không có trong
/// <see cref="Values"/>. Khóa được sắp xếp khi ghi để nhật ký so sánh cũ/mới dễ đọc. Báo cáo không dùng mẫu Lâm sàng ghi thêm
/// <c>"kind"</c> (mẫu của báo cáo) và, với mẫu Khám bệnh, <c>"wards"</c> (các dòng của hai bảng theo khoa, quyết định 131); báo
/// cáo mẫu Lâm sàng ghi đúng như trước.
/// </summary>
public sealed record NursingReportFigures(IReadOnlyDictionary<string, int> Values, IReadOnlyDictionary<string, string> Checks)
{
    /// <summary>
    /// Phiên bản mẫu báo cáo khoa lúc lưu (<see cref="NursingReportForm.FormVersion"/>). Số liệu lưu trước khi có phiên bản là
    /// 1: các dòng thêm sau (<see cref="NursingReportItem.Since"/>) khoa chưa có để nhập, bảng tổng hợp để trống thay vì ghi 0.
    /// </summary>
    public int Version { get; init; } = NursingReportForm.FormVersion;

    /// <summary>
    /// Mẫu của báo cáo (quyết định 131), ghi lúc lập báo cáo và không đổi theo cài đặt của khoa sau đó. Báo cáo lưu trước khi có
    /// mẫu riêng là mẫu Lâm sàng.
    /// </summary>
    public NursingReportFormKind Kind { get; init; } = NursingReportFormKind.Clinical;

    /// <summary>Các dòng của hai bảng theo khoa (mẫu Khám bệnh), theo thứ tự in; mẫu khác thì rỗng.</summary>
    public IReadOnlyList<NursingReportWardFigures> Wards { get; init; } = [];

    public static NursingReportFigures Empty { get; } =
        new(new Dictionary<string, int>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>Mẫu của báo cáo: các dòng, phần tick, công thức dùng để kiểm tra và đọc số liệu này.</summary>
    public NursingReportDefinition Definition => NursingReportForms.For(Kind);

    public int? Value(string key) => Values.TryGetValue(key, out var value) ? value : null;

    /// <summary>"ok", "issue" hoặc <c>null</c> (chưa chọn).</summary>
    public string? Check(string key) => Checks.TryGetValue(key, out var value) ? value : null;

    public bool AllChecksAnswered => Definition.CheckKeys.All(Checks.ContainsKey);

    /// <summary>
    /// Báo cáo lưu trước khi tách "Số ca nhập viện ngày hôm trước" (quyết định 38): có số tổng cũ, không có hai dòng mới.
    /// </summary>
    public bool HasOnlyLegacyAdmissions =>
        Values.ContainsKey(NursingReportForm.LegacyAdmissionsKey) && !NursingReportForm.AdmissionKeys.Any(Values.ContainsKey);

    /// <summary>
    /// Tổng số ca nhập khoa ngày hôm trước (từ PK và do CK, ô trống tính 0); báo cáo lưu trước khi tách hai dòng này (quyết định 38)
    /// dùng số tổng cũ; mẫu không có hai dòng này thì <c>null</c>.
    /// </summary>
    public int? Admissions =>
        HasOnlyLegacyAdmissions ? Value(NursingReportForm.LegacyAdmissionsKey) ?? 0
        : Definition.ValueKeys.Overlaps(NursingReportForm.AdmissionKeys) ? NursingReportForm.AdmissionKeys.Sum(k => Value(k) ?? 0)
        : null;

    /// <summary>
    /// Đọc JSON đã lưu. Bỏ qua khóa không còn trong mẫu của báo cáo (mẫu bớt dòng) và giá trị sai kiểu, để báo cáo cũ luôn mở
    /// được. Riêng số tổng "Số ca nhập viện ngày hôm trước" cũ được giữ để nhận ra báo cáo cũ
    /// (<see cref="HasOnlyLegacyAdmissions"/>). Không ghi mẫu hoặc ghi mẫu không biết thì đọc như mẫu Lâm sàng.
    /// </summary>
    public static NursingReportFigures Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return Empty;
        }

        var kind = ReadKind(root?["kind"]);
        var definition = NursingReportForms.For(kind);

        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        if (root?["values"] is JsonObject valueNodes)
        {
            foreach (var (key, node) in valueNodes)
            {
                if ((definition.ValueKeys.Contains(key) || key == NursingReportForm.LegacyAdmissionsKey)
                    && node is JsonValue value && value.TryGetValue<int>(out var number))
                {
                    values[key] = number;
                }
            }
        }

        var checks = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root?["checks"] is JsonObject checkNodes)
        {
            foreach (var (key, node) in checkNodes)
            {
                if (definition.CheckKeys.Contains(key) && node is JsonValue value && value.TryGetValue<string>(out var text)
                    && text is NursingReportForm.CheckOk or NursingReportForm.CheckIssue)
                {
                    checks[key] = text;
                }
            }
        }

        var version = root?["form"] is JsonValue form && form.TryGetValue<int>(out var formVersion) && formVersion > 0 ? formVersion : 1;
        return new NursingReportFigures(values, checks)
        {
            Version = version,
            Kind = kind,
            Wards = definition.HasWardTables ? ReadWards(root?["wards"]) : [],
        };
    }

    public string ToJson()
    {
        var values = new JsonObject();
        foreach (var (key, value) in Values.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            values[key] = value;
        }

        var checks = new JsonObject();
        foreach (var (key, value) in Checks.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            checks[key] = value;
        }

        var root = new JsonObject { ["values"] = values, ["checks"] = checks, ["form"] = Version };
        if (Kind != NursingReportFormKind.Clinical)
        {
            root["kind"] = Kind.ToString();
        }

        if (Wards.Count > 0 && Definition.HasWardTables)
        {
            var wards = new JsonArray();
            foreach (var ward in Wards)
            {
                var node = new JsonObject { ["id"] = ward.DepartmentId.ToString("D"), ["name"] = ward.Name };
                if (ward.Waiting is { } waiting)
                {
                    node["waiting"] = waiting;
                }

                if (ward.NoBed is { } noBed)
                {
                    node["noBed"] = noBed;
                }

                wards.Add(node);
            }

            root["wards"] = wards;
        }

        return root.ToJsonString();
    }

    /// <summary>
    /// Tính lại các dòng tính tự động (<see cref="NursingReportDefinition.FormulaItems"/>, quyết định 46) theo công thức, bỏ số
    /// gửi lên cho các dòng đó; chưa tính được thì để trống.
    /// </summary>
    public NursingReportFigures WithFormulas()
    {
        var values = new Dictionary<string, int>(Values, StringComparer.Ordinal);
        foreach (var item in Definition.FormulaItems)
        {
            values.Remove(item.Key);
            if (item.Formula!.Evaluate(values) is { } result)
            {
                values[item.Key] = result;
            }
        }

        return this with { Values = values };
    }

    /// <summary>
    /// Điền dòng tổng tự cộng (<see cref="NursingReportItem.SumOf"/>, quyết định 131) khi khoa để trống: tổng các dòng con có số;
    /// không dòng con nào có số thì để trống. Khoa đã nhập số ở dòng tổng thì giữ số đó.
    /// </summary>
    public NursingReportFigures WithSums()
    {
        var sums = Definition.SumItems.Where(i => !Values.ContainsKey(i.Key)).ToList();
        if (sums.Count == 0)
        {
            return this;
        }

        var values = new Dictionary<string, int>(Values, StringComparer.Ordinal);
        foreach (var item in sums)
        {
            var parts = item.SumOf!.Where(Values.ContainsKey).ToList();
            if (parts.Count > 0)
            {
                // Mỗi dòng con tối đa MaxValue nên tổng không tràn số.
                values[item.Key] = parts.Sum(k => Values[k]);
            }
        }

        return this with { Values = values };
    }

    /// <summary>
    /// Chỉ giữ các dòng điền sẵn cho báo cáo mới (nhân sự, chỉ tiêu) từ báo cáo trước. <paramref name="target"/>: mẫu của báo cáo
    /// mới (bỏ trống là mẫu của báo cáo này); chỉ điền các dòng mẫu mới có.
    /// </summary>
    public NursingReportFigures CarryOver(NursingReportDefinition? target = null)
    {
        target ??= Definition;
        return new(
            target.CarryOverKeys.Where(Values.ContainsKey).ToDictionary(k => k, k => Values[k], StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Kind = target.Kind,
        };
    }

    private static NursingReportFormKind ReadKind(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text switch
            {
                nameof(NursingReportFormKind.Outpatient) => NursingReportFormKind.Outpatient,
                nameof(NursingReportFormKind.DayTreatment) => NursingReportFormKind.DayTreatment,
                nameof(NursingReportFormKind.Procedure) => NursingReportFormKind.Procedure,
                _ => NursingReportFormKind.Clinical,
            }
            : NursingReportFormKind.Clinical;

    /// <summary>Đọc các dòng bảng theo khoa; bỏ qua dòng sai (mã khoa hỏng, trùng khoa, tên không phải chữ, số sai kiểu).</summary>
    private static List<NursingReportWardFigures> ReadWards(JsonNode? node)
    {
        var wards = new List<NursingReportWardFigures>();
        if (node is not JsonArray array)
        {
            return wards;
        }

        var seen = new HashSet<Guid>();
        foreach (var entry in array)
        {
            if (entry is JsonObject ward
                && ward["id"] is JsonValue idNode && idNode.TryGetValue<string>(out var idText)
                && Guid.TryParseExact(idText, "D", out var id)
                && ward["name"] is JsonValue nameNode && nameNode.TryGetValue<string>(out var name)
                && TryReadNumber(ward["waiting"], out var waiting)
                && TryReadNumber(ward["noBed"], out var noBed)
                && seen.Add(id))
            {
                wards.Add(new NursingReportWardFigures(id, name, waiting, noBed));
            }
        }

        return wards;
    }

    /// <summary>Không có số là ô trống (hợp lệ); có mà không phải số nguyên là sai.</summary>
    private static bool TryReadNumber(JsonNode? node, out int? number)
    {
        number = null;
        if (node is null)
        {
            return true;
        }

        if (node is JsonValue value && value.TryGetValue<int>(out var parsed))
        {
            number = parsed;
            return true;
        }

        return false;
    }
}
