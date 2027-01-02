namespace Consent.Domain.Equipment;

/// <summary>Dòng hao mòn năm liền trước của cùng tài sản, tính theo cùng bộ quy định (để giữ mức hao mòn hằng năm).</summary>
public sealed record DepreciationPrevious(decimal Cost, int? LifeYears, string? CategoryCode, decimal AnnualAmount, DepreciationBasis Basis);

/// <summary>Số liệu để tính hao mòn một năm của một tài sản cố định.</summary>
/// <param name="StartYear">Năm bắt đầu tính hao mòn (năm đưa vào sử dụng).</param>
/// <param name="RatePercent">Tỷ lệ hao mòn (% năm); trống thì mức hằng năm là nguyên giá ÷ thời gian sử dụng.</param>
/// <param name="Cost">Nguyên giá tại 31/12 của năm.</param>
/// <param name="PriorAccumulated">Hao mòn lũy kế đến 31/12 năm liền trước.</param>
/// <param name="Previous">Dòng năm liền trước theo cùng bộ quy định; trống là năm đầu tính theo bộ quy định này.</param>
/// <param name="CostChangedBeforeExpiry">Nguyên giá đã thay đổi khi tài sản chưa hết thời gian sử dụng (điểm d.1 khoản 1 Điều 13).</param>
public sealed record DepreciationInput(
    int Year,
    int StartYear,
    int LifeYears,
    decimal? RatePercent,
    decimal Cost,
    decimal PriorAccumulated,
    string? CategoryCode,
    DepreciationPrevious? Previous,
    DepreciationTransitionMethod Method,
    bool CostChangedBeforeExpiry);

public sealed record DepreciationOutcome(decimal AnnualAmount, decimal Amount, DepreciationBasis Basis);

/// <summary>
/// Tính hao mòn một năm của một tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91). Mọi số tiền là số nguyên (Điều 5).
/// <list type="bullet">
/// <item>Mức hao mòn hằng năm = nguyên giá × tỷ lệ hao mòn (khoản 1 Điều 14); nguyên giá đổi thì tính trên nguyên giá sau thay đổi (khoản 6, 7).</item>
/// <item>Tài sản đã dùng từ trước, năm đầu tính theo bộ quy định: (nguyên giá − hao mòn lũy kế) ÷ thời gian sử dụng còn lại (khoản 1 Điều 18), các năm sau giữ mức đó.</item>
/// <item>Năm cuối của thời gian sử dụng: bằng giá trị còn lại (khoản 11 Điều 14). Đã hết thời gian sử dụng mà còn giá trị: tính hết trong năm (khoản 1 Điều 18, điểm b khoản 7 Điều 14).</item>
/// <item>Nguyên giá thay đổi khi chưa hết thời gian sử dụng: tính tiếp theo mức hằng năm đến khi giá trị còn lại không lớn hơn mức hằng năm (điểm d.1 khoản 1 Điều 13).</item>
/// <item>Đã tính đủ hao mòn: không tính (điểm c khoản 3 Điều 11). Số hao mòn năm không vượt giá trị còn lại.</item>
/// </list>
/// </summary>
public static class DepreciationCalculator
{
    public static DepreciationOutcome Compute(DepreciationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.LifeYears < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "Thời gian sử dụng phải từ 1 năm.");
        }

        var used = Math.Max(0, input.Year - input.StartYear);
        var remainingYears = input.LifeYears - used;
        var remainingValue = input.Cost - input.PriorAccumulated;
        if (remainingValue <= 0)
        {
            return new DepreciationOutcome(0, 0, DepreciationBasis.FullyDepreciated);
        }

        decimal annual;
        DepreciationBasis basis;
        if (input.Previous is { AnnualAmount: > 0, Basis: DepreciationBasis.Rate or DepreciationBasis.Transition } previous
            && previous.Cost == input.Cost
            && previous.LifeYears == input.LifeYears
            && string.Equals(previous.CategoryCode, input.CategoryCode, StringComparison.Ordinal))
        {
            (annual, basis) = (previous.AnnualAmount, previous.Basis);
        }
        else if (input.Previous is null
            && used > 0
            && remainingYears > 0
            && input.Method == DepreciationTransitionMethod.RemainingValueOverRemainingYears)
        {
            (annual, basis) = (Round(remainingValue / remainingYears), DepreciationBasis.Transition);
        }
        else
        {
            annual = input.RatePercent is { } rate ? Round(input.Cost * rate / 100m) : Round(input.Cost / input.LifeYears);
            basis = DepreciationBasis.Rate;
        }

        if (remainingYears <= 1 && !(input.CostChangedBeforeExpiry && remainingValue > annual))
        {
            return new DepreciationOutcome(annual, remainingValue, remainingYears <= 0 ? DepreciationBasis.Expired : DepreciationBasis.FinalYear);
        }

        return annual >= remainingValue
            ? new DepreciationOutcome(annual, remainingValue, DepreciationBasis.FinalYear)
            : new DepreciationOutcome(annual, annual, basis);
    }

    /// <summary>Làm tròn đến đồng: từ 0,5 trở lên làm tròn lên.</summary>
    public static decimal Round(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);
}
