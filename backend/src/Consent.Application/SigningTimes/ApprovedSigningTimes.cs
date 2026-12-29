using Consent.Domain.SigningTimes;
using Consent.Shared;

namespace Consent.Application.SigningTimes;

/// <summary>
/// Giờ được duyệt áp dụng khi nhân viên ký (quyết định 176). Người ký có đề xuất đang chờ duyệt thì chưa ký được (rút đề xuất để ký theo
/// giờ hiện tại); đã duyệt đủ thì ký với giờ đó; không có đề xuất thì ký như bình thường.
/// </summary>
public sealed class ApprovedSigningTimes(ISigningTimeRepository requests)
{
    public async Task<Result<SigningTimeRequest?>> ForSigningAsync(
        Guid subjectId, string? stepKey, Guid userId, DateTimeOffset earliestAtUtc, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var request = await requests.FindOpenAsync(subjectId, userId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.StepKey != stepKey)
        {
            return (SigningTimeRequest?)null;
        }

        if (request.IsPending)
        {
            return Error.Conflict(
                "signing_times.pending", "Đề xuất thời gian ký của bạn đang chờ duyệt. Chờ duyệt xong, hoặc rút đề xuất để ký theo giờ hiện tại.");
        }

        // Phiếu có thể đã được trả về nháp rồi người bệnh ký lại sau giờ được duyệt.
        return SigningTimeRequest.ValidateTime(request.ProposedAtUtc, earliestAtUtc, nowUtc) is { } error
            ? Error.Conflict("signing_times.outdated", $"{error} Hãy rút đề xuất rồi đề xuất lại.")
            : request;
    }
}
