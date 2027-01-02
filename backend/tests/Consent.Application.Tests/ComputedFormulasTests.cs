using Consent.Application.ConsentTemplates;

namespace Consent.Application.Tests;

public sealed class ComputedFormulasTests
{
    [Theory]
    [InlineData("50", "160", "19,5")]
    [InlineData("58,5", "165", "21,5")]
    [InlineData("58.5", "165.0", "21,5")]
    [InlineData("70", "175", "22,9")]
    [InlineData("45", "170", "15,6")]
    [InlineData("100", "160", "39,1")]
    public void Bmi_IsWeightOverHeightInMetresSquared_RoundedToOneDecimal(string weight, string height, string expected) =>
        Assert.Equal(expected, ComputedFormulas.Compute(ComputedFormulas.Bmi, [weight, height]));

    [Theory]
    [InlineData(null, "160")]
    [InlineData("50", null)]
    [InlineData("", "160")]
    [InlineData("abc", "160")]
    [InlineData("50", "0")]
    [InlineData("-50", "160")]
    public void Bmi_WithMissingOrInvalidInput_IsEmpty(string? weight, string? height) =>
        Assert.Null(ComputedFormulas.Compute(ComputedFormulas.Bmi, [weight, height]));

    [Fact]
    public void UnknownFormula_IsEmpty() => Assert.Null(ComputedFormulas.Compute("bsa", ["50", "160"]));

    /// <summary>
    /// Phần trăm sụt cân trong 3 tháng theo công thức in trên phiếu nhận định ban đầu ngoại trú (quyết định 137):
    /// (cân nặng 3 tháng trước − cân nặng hiện tại) × 100 / cân nặng hiện tại.
    /// </summary>
    [Theory]
    [InlineData("55", "60", "9,1")]
    [InlineData("50", "55", "10,0")]
    [InlineData("57", "60", "5,3")]
    [InlineData("60", "60", "0,0")]
    [InlineData("62,5", "60", "0,0")]
    [InlineData("55.5", "60", "8,1")]
    public void WeightLoss_IsLossOverCurrentWeight_RoundedToOneDecimal_AndZeroWhenNoLoss(string current, string before, string expected) =>
        Assert.Equal(expected, ComputedFormulas.Compute(ComputedFormulas.WeightLoss, [current, before]));

    [Theory]
    [InlineData(null, "60")]
    [InlineData("55", null)]
    [InlineData("55", "")]
    [InlineData("0", "60")]
    [InlineData("55", "-1")]
    [InlineData("abc", "60")]
    public void WeightLoss_WithMissingOrInvalidInput_IsEmpty(string? current, string? before) =>
        Assert.Null(ComputedFormulas.Compute(ComputedFormulas.WeightLoss, [current, before]));
}
