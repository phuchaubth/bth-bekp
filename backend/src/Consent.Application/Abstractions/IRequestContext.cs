namespace Consent.Application.Abstractions;

/// <summary>Thông tin về yêu cầu hiện tại, dùng cho nhật ký audit.</summary>
public interface IRequestContext
{
    string? IpAddress { get; }

    string? UserAgent { get; }

    /// <summary>Mã của yêu cầu đang xử lý; <c>null</c> khi không có yêu cầu nào (việc chạy nền).</summary>
    string? CorrelationId { get; }
}
