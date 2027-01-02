using Consent.Domain.Common;

namespace Consent.Domain.CriticalResults;

/// <summary>Một chỉ số ghi thêm vào hồ sơ: mục danh mục, giá trị (hoặc chữ) và đơn vị.</summary>
public sealed record CriticalIndicatorInput(CriticalTest Test, string? Value, string? Unit);

/// <summary>Một chỉ số của hồ sơ (chỉ số đầu hoặc chỉ số ghi thêm), để hiện và in.</summary>
public sealed record CriticalIndicator(
    Guid TestId, string TestName, string TestAdultRange, string? TestChildRange, bool TextResult, string Value, string? Unit)
{
    /// <summary>Giá trị kèm đơn vị, ví dụ "6,8 mmol/L".</summary>
    public string ValueWithUnit => Unit is { Length: > 0 } unit ? $"{Value} {unit}" : Value;
}

/// <summary>
/// Chỉ số ghi thêm của một hồ sơ kết quả nguy cấp (quyết định 134): một lần ghi nhận, một lần báo cho nhiều chỉ số của cùng người
/// bệnh. Chỉ số đầu nằm ngay trên hồ sơ (<see cref="CriticalResult.TestName"/>, <see cref="CriticalResult.Value"/>); các chỉ số
/// tiếp theo là các dòng này, thứ tự từ 2. Chép tên và khoảng nguy cấp lúc ghi như chỉ số đầu. Không sửa sau khi ghi.
/// </summary>
public sealed class CriticalResultItem : Entity
{
    private CriticalResultItem(Guid id)
        : base(id)
    {
    }

    public Guid ResultId { get; private set; }

    /// <summary>Thứ tự trong hồ sơ, từ 2 (chỉ số đầu là 1).</summary>
    public int Sequence { get; private set; }

    public Guid TestId { get; private set; }

    public string TestName { get; private set; } = string.Empty;

    public string TestAdultRange { get; private set; } = string.Empty;

    public string? TestChildRange { get; private set; }

    public bool TextResult { get; private set; }

    public string Value { get; private set; } = string.Empty;

    public string? Unit { get; private set; }

    internal static CriticalResultItem Create(Guid resultId, int sequence, CriticalTest test, string value, string? unit) =>
        new(Guid.CreateVersion7())
        {
            ResultId = resultId,
            Sequence = sequence,
            TestId = test.Id,
            TestName = test.Name,
            TestAdultRange = test.AdultRange,
            TestChildRange = test.ChildRange,
            TextResult = test.TextResult,
            Value = value,
            Unit = unit,
        };

    internal CriticalIndicator ToIndicator() => new(TestId, TestName, TestAdultRange, TestChildRange, TextResult, Value, Unit);
}
