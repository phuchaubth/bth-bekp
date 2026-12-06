using System.Text.RegularExpressions;
using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>
/// Cách xác định mức hao mòn hằng năm của tài sản đã theo dõi trên sổ trước năm bộ quy định bắt đầu áp dụng (quyết định 91). Lưu
/// trong CSDL theo tên.
/// </summary>
public enum DepreciationTransitionMethod
{
    /// <summary>
    /// (Nguyên giá − hao mòn lũy kế đến 31/12 năm liền trước) ÷ thời gian sử dụng còn lại theo quy định mới (khoản 1 Điều 18 Thông tư
    /// 141/2025/TT-BTC). Mặc định.
    /// </summary>
    RemainingValueOverRemainingYears,

    /// <summary>Nguyên giá × tỷ lệ hao mòn như tài sản mới, tính đến khi hết giá trị còn lại.</summary>
    CostTimesRate,
}

/// <summary>Phòng TCKT đánh dấu cách ghi sổ của một tài sản.</summary>
public enum AssetAccountingKind
{
    /// <summary>Theo tiêu chuẩn của bộ quy định: đủ nguyên giá và thời gian sử dụng tối thiểu là tài sản cố định, không đủ là công cụ, dụng cụ.</summary>
    Auto,

    /// <summary>Tài sản cố định đặc thù: ghi sổ, không tính hao mòn.</summary>
    Special,
}

/// <summary>Kết quả phân loại một tài sản theo bộ quy định của năm.</summary>
public enum AssetClassification
{
    FixedAsset,
    Tool,
    Special,
}

/// <summary>Căn cứ của số hao mòn một năm của một tài sản. Lưu trong CSDL theo tên.</summary>
public enum DepreciationBasis
{
    /// <summary>Nguyên giá × tỷ lệ hao mòn (hoặc nguyên giá ÷ thời gian sử dụng khi tài sản có thời gian sử dụng riêng).</summary>
    Rate,

    /// <summary>Tài sản có trước năm áp dụng bộ quy định: giá trị còn lại ÷ thời gian sử dụng còn lại.</summary>
    Transition,

    /// <summary>Năm cuối của thời gian sử dụng: bằng giá trị còn lại.</summary>
    FinalYear,

    /// <summary>Đã hết thời gian sử dụng mà còn giá trị còn lại: tính hết trong năm.</summary>
    Expired,

    /// <summary>Đã tính đủ hao mòn, còn sử dụng: không tính.</summary>
    FullyDepreciated,

    /// <summary>Hư hỏng không tiếp tục sử dụng được (đang chờ thanh lý): không tính.</summary>
    NotUsable,

    /// <summary>Tài sản cố định đặc thù: không tính.</summary>
    Special,

    /// <summary>Thanh lý, ghi giảm trong năm: không tính.</summary>
    Disposed,

    /// <summary>Thiếu thông tin, chưa tính được.</summary>
    Missing,
}

public enum DepreciationPeriodStatus
{
    Draft,
    Closed,
}

/// <summary>Lý do thay đổi nguyên giá (Điều 9 Thông tư 141/2025/TT-BTC). Lưu trong CSDL theo tên.</summary>
public enum CostChangeReason
{
    /// <summary>Nâng cấp, mở rộng theo dự án được duyệt.</summary>
    Upgrade,

    /// <summary>Tháo dỡ một hoặc một số bộ phận.</summary>
    Dismantle,

    /// <summary>Lắp đặt thêm một hoặc một số bộ phận.</summary>
    AddPart,

    /// <summary>Mất một phần hoặc hư hỏng nghiêm trọng do thiên tai, sự cố bất khả kháng.</summary>
    Damage,

    /// <summary>Đánh giá lại giá trị tài sản.</summary>
    Revaluation,

    /// <summary>Điều chỉnh khác (quyết toán, sửa số liệu ghi sổ…).</summary>
    Other,
}

/// <summary>Nhãn tiếng Việt dùng chung cho thông báo, Excel, PDF.</summary>
public static class DepreciationLabels
{
    public static string Classification(AssetClassification value) => value switch
    {
        AssetClassification.FixedAsset => "Tài sản cố định",
        AssetClassification.Tool => "Công cụ, dụng cụ",
        _ => "Tài sản cố định đặc thù",
    };

    public static string Basis(DepreciationBasis value) => value switch
    {
        DepreciationBasis.Rate => "Nguyên giá × tỷ lệ",
        DepreciationBasis.Transition => "Giá trị còn lại ÷ số năm còn lại",
        DepreciationBasis.FinalYear => "Năm cuối: bằng giá trị còn lại",
        DepreciationBasis.Expired => "Hết thời gian sử dụng: tính hết giá trị còn lại",
        DepreciationBasis.FullyDepreciated => "Đã tính đủ hao mòn",
        DepreciationBasis.NotUsable => "Hư hỏng, chờ thanh lý: không tính",
        DepreciationBasis.Special => "Tài sản đặc thù: không tính",
        DepreciationBasis.Disposed => "Thanh lý trong năm: không tính",
        _ => "Thiếu thông tin",
    };

    public static string Reason(CostChangeReason value) => value switch
    {
        CostChangeReason.Upgrade => "Nâng cấp, mở rộng",
        CostChangeReason.Dismantle => "Tháo dỡ bộ phận",
        CostChangeReason.AddPart => "Lắp đặt thêm bộ phận",
        CostChangeReason.Damage => "Mất một phần, hư hỏng do thiên tai, sự cố",
        CostChangeReason.Revaluation => "Đánh giá lại",
        _ => "Điều chỉnh khác",
    };

    public static string Transition(DepreciationTransitionMethod value) => value switch
    {
        DepreciationTransitionMethod.RemainingValueOverRemainingYears => "Giá trị còn lại ÷ số năm sử dụng còn lại",
        _ => "Nguyên giá × tỷ lệ hao mòn",
    };
}

/// <summary>Thông tin của một bộ quy định do Phòng TCKT nhập.</summary>
public sealed record DepreciationRegulationDetails(
    string Name,
    string? DocumentNumber,
    DateOnly EffectiveFrom,
    int AppliesFromYear,
    decimal MinCost,
    int MinLifeYears,
    DepreciationTransitionMethod TransitionMethod,
    string? Note);

/// <summary>
/// Bộ quy định quản lý, tính hao mòn tài sản cố định (quyết định 91): văn bản, ngày hiệu lực, năm tài chính bắt đầu áp dụng, tiêu chuẩn
/// tài sản cố định (nguyên giá, thời gian sử dụng tối thiểu), cách tính chuyển tiếp và danh mục loại tài sản riêng. Mỗi năm tính theo bộ
/// quy định có năm áp dụng lớn nhất không sau năm đó; quy định đổi thì lập bộ mới, số liệu các năm đã chốt giữ nguyên.
/// </summary>
public sealed class DepreciationRegulation : Entity, IAuditableEntity
{
    public const int NameMaxLength = 200;
    public const int DocumentMaxLength = 100;
    public const int NoteMaxLength = 1000;
    public const int MinYear = 2000;
    public const int MaxYear = 2100;
    public const int MaxMinLifeYears = 10;

    private DepreciationRegulation(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Số, ký hiệu văn bản (ví dụ 141/2025/TT-BTC).</summary>
    public string? DocumentNumber { get; private set; }

    /// <summary>Tên bộ quy định kèm số văn bản; tên đã có số văn bản thì không ghi lặp.</summary>
    public string Label =>
        DocumentNumber is { } number && !Name.Contains(number, StringComparison.OrdinalIgnoreCase) ? $"{Name} ({number})" : Name;

    /// <summary>Ngày văn bản có hiệu lực (để ghi nhận).</summary>
    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>Năm tài chính đầu tiên áp dụng bộ quy định.</summary>
    public int AppliesFromYear { get; private set; }

    /// <summary>Nguyên giá tối thiểu của tài sản cố định (VNĐ).</summary>
    public decimal MinCost { get; private set; }

    /// <summary>Thời gian sử dụng tối thiểu của tài sản cố định (năm).</summary>
    public int MinLifeYears { get; private set; }

    public DepreciationTransitionMethod TransitionMethod { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static DepreciationRegulation Create(DepreciationRegulationDetails details, DateTimeOffset nowUtc)
    {
        var regulation = new DepreciationRegulation(Guid.CreateVersion7()) { CreatedAtUtc = nowUtc };
        regulation.Update(details, nowUtc);
        return regulation;
    }

    public void Update(DepreciationRegulationDetails details, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        var name = EquipmentText.Required(details.Name, NameMaxLength, "Tên bộ quy định");
        var document = EquipmentText.Optional(details.DocumentNumber, DocumentMaxLength, "Số văn bản");
        var note = EquipmentText.Multiline(details.Note, NoteMaxLength, "Ghi chú");
        if (details.AppliesFromYear is < MinYear or > MaxYear)
        {
            throw new DomainException($"Năm bắt đầu áp dụng: từ {MinYear} đến {MaxYear}.");
        }

        if (details.EffectiveFrom.Year is < MinYear or > MaxYear)
        {
            throw new DomainException("Ngày hiệu lực không hợp lệ.");
        }

        if (details.MinCost is < 0 or > Asset.MaxCost || details.MinCost != decimal.Truncate(details.MinCost))
        {
            throw new DomainException("Nguyên giá tối thiểu của tài sản cố định: số nguyên không âm (VNĐ).");
        }

        if (details.MinLifeYears is < 0 or > MaxMinLifeYears)
        {
            throw new DomainException($"Thời gian sử dụng tối thiểu: từ 0 đến {MaxMinLifeYears} năm.");
        }

        if (!Enum.IsDefined(details.TransitionMethod))
        {
            throw new DomainException("Chọn cách tính chuyển tiếp.");
        }

        Name = name;
        DocumentNumber = document;
        EffectiveFrom = details.EffectiveFrom;
        AppliesFromYear = details.AppliesFromYear;
        MinCost = details.MinCost;
        MinLifeYears = details.MinLifeYears;
        TransitionMethod = details.TransitionMethod;
        Note = note;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Bộ quy định áp dụng cho năm: bộ có năm bắt đầu áp dụng lớn nhất không sau năm đó; chưa có bộ nào thì <c>null</c>.</summary>
    public static DepreciationRegulation? For(IEnumerable<DepreciationRegulation> regulations, int year)
    {
        ArgumentNullException.ThrowIfNull(regulations);
        return regulations.Where(r => r.AppliesFromYear <= year).OrderByDescending(r => r.AppliesFromYear).FirstOrDefault();
    }
}

/// <summary>Thông tin một loại tài sản trong danh mục của bộ quy định.</summary>
public sealed record DepreciationCategoryDetails(string Code, string Name, string GroupName, int? LifeYears, decimal? RatePercent, int SortOrder);

/// <summary>
/// Loại tài sản cố định trong danh mục của một bộ quy định (Phụ lục I Thông tư 141/2025/TT-BTC): thời gian sử dụng để tính hao mòn và
/// tỷ lệ hao mòn. Loại không có thời gian sử dụng (máy móc, thiết bị chuyên dùng theo pháp luật có liên quan; tài sản vô hình do Bộ,
/// tỉnh quy định) thì từng tài sản ghi thời gian sử dụng riêng, tỷ lệ là 100 ÷ thời gian sử dụng.
/// </summary>
public sealed partial class DepreciationCategory : Entity, IAuditableEntity
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 300;
    public const int GroupMaxLength = 200;
    public const int MaxLifeYears = 100;

    private DepreciationCategory(Guid id)
        : base(id)
    {
    }

    public Guid RegulationId { get; private set; }

    /// <summary>Mã loại, không trùng trong một bộ quy định; bộ quy định mới giữ mã cũ thì tài sản chọn riêng loại vẫn khớp.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Nhóm trong danh mục (Nhà, công trình xây dựng; Máy móc, thiết bị…), dùng để cộng theo nhóm trên báo cáo.</summary>
    public string GroupName { get; private set; } = string.Empty;

    public int? LifeYears { get; private set; }

    /// <summary>Tỷ lệ hao mòn (% năm), 2 chữ số thập phân; trống khi loại không có thời gian sử dụng chung.</summary>
    public decimal? RatePercent { get; private set; }

    public int SortOrder { get; private set; }

    public static DepreciationCategory Create(Guid regulationId, DepreciationCategoryDetails details)
    {
        if (regulationId == Guid.Empty)
        {
            throw new DomainException("Chọn bộ quy định.");
        }

        var category = new DepreciationCategory(Guid.CreateVersion7()) { RegulationId = regulationId };
        category.Update(details);
        return category;
    }

    public void Update(DepreciationCategoryDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var code = EquipmentText.NormalizeCode(details.Code);
        if (!CodePattern().IsMatch(code))
        {
            throw new DomainException($"Mã loại tài sản: 1 đến {CodeMaxLength} ký tự gồm chữ cái không dấu, chữ số và . - _");
        }

        var name = EquipmentText.Required(details.Name, NameMaxLength, "Tên loại tài sản");
        var group = EquipmentText.Required(details.GroupName, GroupMaxLength, "Nhóm tài sản");
        if (details.LifeYears is < 1 or > MaxLifeYears)
        {
            throw new DomainException($"Thời gian sử dụng: từ 1 đến {MaxLifeYears} năm.");
        }

        decimal? rate = null;
        if (details.LifeYears is { } years)
        {
            rate = details.RatePercent ?? DefaultRate(years);
            if (rate is <= 0 or > 100 || rate != Math.Round(rate.Value, 2))
            {
                throw new DomainException("Tỷ lệ hao mòn: lớn hơn 0, không quá 100 (% năm), tối đa 2 chữ số thập phân.");
            }
        }
        else if (details.RatePercent is not null)
        {
            throw new DomainException("Loại không có thời gian sử dụng chung thì để trống tỷ lệ: tỷ lệ tính theo thời gian sử dụng của từng tài sản.");
        }

        Code = code;
        Name = name;
        GroupName = group;
        LifeYears = details.LifeYears;
        RatePercent = rate;
        SortOrder = Math.Clamp(details.SortOrder, 0, 100_000);
    }

    /// <summary>Tỷ lệ hao mòn mặc định của thời gian sử dụng: 100 ÷ số năm, làm tròn 2 chữ số.</summary>
    public static decimal DefaultRate(int lifeYears) => Math.Round(100m / lifeYears, 2, MidpointRounding.AwayFromZero);

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9._-]{0,19}$")]
    private static partial Regex CodePattern();
}

/// <summary>Loại thiết bị thuộc loại tài sản nào trong một bộ quy định (mỗi loại thiết bị một dòng cho mỗi bộ quy định).</summary>
public sealed class DepreciationTypeMapping : Entity
{
    private DepreciationTypeMapping(Guid id)
        : base(id)
    {
    }

    public Guid RegulationId { get; private set; }

    public Guid EquipmentTypeId { get; private set; }

    public Guid CategoryId { get; private set; }

    public static DepreciationTypeMapping Create(Guid regulationId, Guid equipmentTypeId, Guid categoryId) =>
        new(Guid.CreateVersion7()) { RegulationId = regulationId, EquipmentTypeId = equipmentTypeId, CategoryId = categoryId };

    public void SetCategory(Guid categoryId) => CategoryId = categoryId;
}

/// <summary>Thông tin ghi sổ của một tài sản do Phòng TCKT nhập.</summary>
/// <param name="CategoryCode">Mã loại tài sản chọn riêng cho tài sản này; trống là theo loại thiết bị.</param>
/// <param name="LifeYears">Thời gian sử dụng riêng (năm): loại chuyên dùng, mua tài sản đã qua sử dụng, sau nâng cấp; trống là theo danh mục.</param>
/// <param name="StartYear">Năm bắt đầu tính hao mòn; trống là năm đưa vào sử dụng (không có thì năm mua).</param>
/// <param name="OpeningYear">Năm của số dư đầu kỳ: hao mòn lũy kế tính đến 31/12 năm này theo sổ kế toán.</param>
public sealed record AssetFinanceDetails(
    AssetAccountingKind Kind,
    string? CategoryCode,
    int? LifeYears,
    int? StartYear,
    int? OpeningYear,
    decimal? OpeningAccumulated,
    string? Note);

/// <summary>
/// Thông tin ghi sổ tài sản cố định của một thiết bị (quyết định 91): cách ghi sổ, loại tài sản chọn riêng, thời gian sử dụng riêng,
/// năm bắt đầu tính hao mòn và số dư đầu kỳ (hao mòn lũy kế đến 31/12 năm trước khi tính trên phần mềm). Thiết bị chưa có dòng này thì
/// theo mặc định: phân loại theo loại thiết bị, năm bắt đầu là năm đưa vào sử dụng, không có số dư đầu kỳ.
/// </summary>
public sealed class AssetFinance : Entity, IAuditableEntity
{
    public const int NoteMaxLength = 500;

    private AssetFinance(Guid id)
        : base(id)
    {
    }

    public Guid AssetId { get; private set; }

    public AssetAccountingKind Kind { get; private set; }

    public string? CategoryCode { get; private set; }

    public int? LifeYears { get; private set; }

    public int? StartYear { get; private set; }

    public int? OpeningYear { get; private set; }

    public decimal? OpeningAccumulated { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static AssetFinance Create(Guid assetId, AssetFinanceDetails details, DateTimeOffset nowUtc)
    {
        if (assetId == Guid.Empty)
        {
            throw new DomainException("Chọn tài sản.");
        }

        var finance = new AssetFinance(Guid.CreateVersion7()) { AssetId = assetId };
        finance.Update(details, nowUtc);
        return finance;
    }

    public void Update(AssetFinanceDetails details, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (!Enum.IsDefined(details.Kind))
        {
            throw new DomainException("Chọn cách ghi sổ.");
        }

        var code = string.IsNullOrWhiteSpace(details.CategoryCode) ? null : EquipmentText.NormalizeCode(details.CategoryCode);
        if (code is { Length: > DepreciationCategory.CodeMaxLength })
        {
            throw new DomainException("Mã loại tài sản không hợp lệ.");
        }

        if (details.LifeYears is < 1 or > DepreciationCategory.MaxLifeYears)
        {
            throw new DomainException($"Thời gian sử dụng riêng: từ 1 đến {DepreciationCategory.MaxLifeYears} năm.");
        }

        if (details.StartYear is < 1950 or > DepreciationRegulation.MaxYear)
        {
            throw new DomainException("Năm bắt đầu tính hao mòn không hợp lệ.");
        }

        if ((details.OpeningYear is null) != (details.OpeningAccumulated is null))
        {
            throw new DomainException("Số dư đầu kỳ: nhập đủ năm và hao mòn lũy kế đến 31/12 năm đó, hoặc để trống cả hai.");
        }

        if (details.OpeningYear is < 1950 or > DepreciationRegulation.MaxYear)
        {
            throw new DomainException("Năm của số dư đầu kỳ không hợp lệ.");
        }

        if (details.OpeningAccumulated is { } opening && (opening < 0 || opening > Asset.MaxCost || opening != decimal.Truncate(opening)))
        {
            throw new DomainException("Hao mòn lũy kế đầu kỳ: số nguyên không âm (VNĐ).");
        }

        Kind = details.Kind;
        CategoryCode = code;
        LifeYears = details.LifeYears;
        StartYear = details.StartYear;
        OpeningYear = details.OpeningYear;
        OpeningAccumulated = details.OpeningAccumulated;
        Note = EquipmentText.Optional(details.Note, NoteMaxLength, "Ghi chú");
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>Một lần thay đổi nguyên giá do Phòng TCKT ghi theo biên bản (Điều 9, Điều 10 Thông tư 141/2025/TT-BTC).</summary>
public sealed record CostChangeDetails(DateOnly ChangedOn, CostChangeReason Reason, decimal Amount, string? DocumentNumber, string? Note);

/// <summary>Lần thay đổi nguyên giá của một tài sản: ngày, lý do, số tiền tăng (+) hoặc giảm (−), nguyên giá trước và sau, số biên bản.</summary>
public sealed class AssetCostChange : Entity, IAuditableEntity
{
    public const int DocumentMaxLength = 100;
    public const int NoteMaxLength = 500;

    private AssetCostChange(Guid id)
        : base(id)
    {
    }

    public Guid AssetId { get; private set; }

    public DateOnly ChangedOn { get; private set; }

    public CostChangeReason Reason { get; private set; }

    /// <summary>Số tiền thay đổi: dương là tăng, âm là giảm.</summary>
    public decimal Amount { get; private set; }

    public decimal CostBefore { get; private set; }

    public decimal CostAfter { get; private set; }

    public string? DocumentNumber { get; private set; }

    public string? Note { get; private set; }

    public Guid? RecordedById { get; private set; }

    public string RecordedByName { get; private set; } = string.Empty;

    public DateTimeOffset RecordedAtUtc { get; private set; }

    public static AssetCostChange Create(Guid assetId, decimal costBefore, CostChangeDetails details, RepairActor by, DateOnly today, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(by);
        if (!Enum.IsDefined(details.Reason))
        {
            throw new DomainException("Chọn lý do thay đổi nguyên giá.");
        }

        if (details.ChangedOn > today)
        {
            throw new DomainException("Ngày thay đổi nguyên giá không sau hôm nay.");
        }

        if (details.Amount == 0 || details.Amount != decimal.Truncate(details.Amount))
        {
            throw new DomainException("Số tiền thay đổi: số nguyên khác 0 (VNĐ); tăng ghi số dương, giảm ghi số âm.");
        }

        var after = costBefore + details.Amount;
        if (after < 0 || after > Asset.MaxCost)
        {
            throw new DomainException("Nguyên giá sau thay đổi không được âm và không vượt mức tối đa.");
        }

        return new AssetCostChange(Guid.CreateVersion7())
        {
            AssetId = assetId,
            ChangedOn = details.ChangedOn,
            Reason = details.Reason,
            Amount = details.Amount,
            CostBefore = costBefore,
            CostAfter = after,
            DocumentNumber = EquipmentText.Optional(details.DocumentNumber, DocumentMaxLength, "Số biên bản"),
            Note = EquipmentText.Optional(details.Note, NoteMaxLength, "Ghi chú"),
            RecordedById = by.UserId,
            RecordedByName = by.Name,
            RecordedAtUtc = nowUtc,
        };
    }
}

/// <summary>
/// Kỳ tính hao mòn của một năm tài chính (quyết định 91): tính theo bộ quy định áp dụng cho năm đó (ghi lại trên kỳ), xem lại rồi
/// chốt; đã chốt thì số liệu không đổi, mở chốt phải ghi lý do. Mỗi năm một kỳ.
/// </summary>
public sealed class DepreciationPeriod : Entity, IAuditableEntity
{
    public const int ReasonMaxLength = 500;

    private DepreciationPeriod(Guid id)
        : base(id)
    {
    }

    public int Year { get; private set; }

    public Guid RegulationId { get; private set; }

    /// <summary>Tên và số văn bản của bộ quy định lúc tính (giữ nguyên dù sau này bộ quy định đổi tên).</summary>
    public string RegulationName { get; private set; } = string.Empty;

    public DepreciationPeriodStatus Status { get; private set; }

    /// <summary>Số thiết bị là công cụ, dụng cụ (không đủ tiêu chuẩn tài sản cố định) lúc tính: không vào sổ.</summary>
    public int ToolCount { get; private set; }

    public DateTimeOffset ComputedAtUtc { get; private set; }

    public string ComputedByName { get; private set; } = string.Empty;

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public string? ClosedByName { get; private set; }

    public DateTimeOffset? ReopenedAtUtc { get; private set; }

    public string? ReopenedByName { get; private set; }

    public string? ReopenReason { get; private set; }

    public bool IsClosed => Status == DepreciationPeriodStatus.Closed;

    public static DepreciationPeriod Create(int year, DepreciationRegulation regulation, int toolCount, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(regulation);
        if (year is < DepreciationRegulation.MinYear or > DepreciationRegulation.MaxYear)
        {
            throw new DomainException("Năm tính hao mòn không hợp lệ.");
        }

        var period = new DepreciationPeriod(Guid.CreateVersion7()) { Year = year, Status = DepreciationPeriodStatus.Draft };
        period.MarkComputed(regulation, toolCount, by, nowUtc);
        return period;
    }

    /// <summary>Tính lại (kỳ chưa chốt): ghi bộ quy định, người và lúc tính.</summary>
    public void MarkComputed(DepreciationRegulation regulation, int toolCount, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(regulation);
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen();
        RegulationId = regulation.Id;
        ToolCount = Math.Max(0, toolCount);
        RegulationName = regulation.Label;
        ComputedAtUtc = nowUtc;
        ComputedByName = by.Name;
    }

    public void Close(RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        EnsureOpen();
        Status = DepreciationPeriodStatus.Closed;
        ClosedAtUtc = nowUtc;
        ClosedByName = by.Name;
    }

    public void Reopen(string? reason, RepairActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (!IsClosed)
        {
            throw new DomainException("Kỳ hao mòn chưa chốt.");
        }

        ReopenReason = EquipmentText.Required(reason, ReasonMaxLength, "Lý do mở chốt");
        Status = DepreciationPeriodStatus.Draft;
        ReopenedAtUtc = nowUtc;
        ReopenedByName = by.Name;
        ClosedAtUtc = null;
        ClosedByName = null;
    }

    private void EnsureOpen()
    {
        if (IsClosed)
        {
            throw new DomainException($"Hao mòn năm {Year} đã chốt: mở chốt (ghi lý do) rồi mới tính lại.");
        }
    }
}

/// <summary>Số liệu một dòng của bảng tính hao mòn năm (chụp lại thông tin tài sản lúc tính).</summary>
public sealed record DepreciationLineData(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    Guid? DepartmentId,
    string DepartmentName,
    string TypeName,
    EquipmentGroup Group,
    AssetClassification Classification,
    string? CategoryCode,
    string? CategoryName,
    string? CategoryGroup,
    int? StartYear,
    int? LifeYears,
    decimal? RatePercent,
    decimal Cost,
    decimal CostIncrease,
    decimal CostDecrease,
    decimal OpeningAccumulated,
    decimal AnnualAmount,
    decimal Amount,
    DepreciationBasis Basis,
    string? Issue);

/// <summary>
/// Một dòng của bảng tính hao mòn năm: tài sản, loại tài sản, nguyên giá cuối năm, tăng giảm trong năm, hao mòn lũy kế đầu năm, mức
/// hao mòn hằng năm, số hao mòn năm, lũy kế cuối năm, giá trị còn lại. Tính lại thì thay toàn bộ dòng của kỳ.
/// </summary>
public sealed class DepreciationLine : Entity
{
    public const int IssueMaxLength = 300;

    private DepreciationLine(Guid id)
        : base(id)
    {
    }

    public Guid PeriodId { get; private set; }

    public int Year { get; private set; }

    public Guid AssetId { get; private set; }

    public string AssetCode { get; private set; } = string.Empty;

    public string AssetName { get; private set; } = string.Empty;

    public Guid? DepartmentId { get; private set; }

    public string DepartmentName { get; private set; } = string.Empty;

    public string TypeName { get; private set; } = string.Empty;

    public EquipmentGroup Group { get; private set; }

    public AssetClassification Classification { get; private set; }

    public string? CategoryCode { get; private set; }

    public string? CategoryName { get; private set; }

    public string? CategoryGroup { get; private set; }

    public int? StartYear { get; private set; }

    public int? LifeYears { get; private set; }

    public decimal? RatePercent { get; private set; }

    /// <summary>Nguyên giá tại 31/12 của năm.</summary>
    public decimal Cost { get; private set; }

    public decimal CostIncrease { get; private set; }

    public decimal CostDecrease { get; private set; }

    /// <summary>Hao mòn lũy kế đến 31/12 năm liền trước.</summary>
    public decimal OpeningAccumulated { get; private set; }

    /// <summary>Mức hao mòn hằng năm (căn cứ để năm sau tính tiếp).</summary>
    public decimal AnnualAmount { get; private set; }

    /// <summary>Số hao mòn của năm.</summary>
    public decimal Amount { get; private set; }

    public decimal ClosingAccumulated { get; private set; }

    public decimal RemainingValue { get; private set; }

    public DepreciationBasis Basis { get; private set; }

    public string? Issue { get; private set; }

    public static DepreciationLine Create(DepreciationPeriod period, DepreciationLineData data)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(data);
        var closing = data.OpeningAccumulated + data.Amount;
        return new DepreciationLine(Guid.CreateVersion7())
        {
            PeriodId = period.Id,
            Year = period.Year,
            AssetId = data.AssetId,
            AssetCode = data.AssetCode,
            AssetName = data.AssetName,
            DepartmentId = data.DepartmentId,
            DepartmentName = data.DepartmentName,
            TypeName = data.TypeName,
            Group = data.Group,
            Classification = data.Classification,
            CategoryCode = data.CategoryCode,
            CategoryName = data.CategoryName,
            CategoryGroup = data.CategoryGroup,
            StartYear = data.StartYear,
            LifeYears = data.LifeYears,
            RatePercent = data.RatePercent,
            Cost = data.Cost,
            CostIncrease = data.CostIncrease,
            CostDecrease = data.CostDecrease,
            OpeningAccumulated = data.OpeningAccumulated,
            AnnualAmount = data.AnnualAmount,
            Amount = data.Amount,
            ClosingAccumulated = closing,
            RemainingValue = data.Basis == DepreciationBasis.Disposed ? 0 : data.Cost - closing,
            Basis = data.Basis,
            Issue = data.Issue is { Length: > IssueMaxLength } issue ? issue[..IssueMaxLength] : data.Issue,
        };
    }
}
