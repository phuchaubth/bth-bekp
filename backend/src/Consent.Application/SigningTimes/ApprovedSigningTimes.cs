using System.Globalization;
using Consent.Application.ConsentForms;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;
using Consent.Shared;

namespace Consent.Application.SigningTimes;

/// <summary>
/// Giờ được duyệt áp dụng khi nhân viên ký (quyết định 176). Người ký có đề xuất đang chờ duyệt thì chưa ký được (rút đề xuất để ký theo
/// giờ hiện tại); đã duyệt đủ thì ký với giờ đó; không có đề xuất thì ký như bình thường.
/// </summary>
public sealed class ApprovedSigningTimes(ISigningTimeRepository requests, SigningTimeSettingsService settings, SigningOrderRules order)
{
    /// <summary>
    /// Hạn ký (quyết định 178): quá số phút quản trị đặt, tính từ <paramref name="start"/>, mà chưa có giờ được duyệt thì không ký được.
    /// </summary>
    public async Task<Error?> CheckLimitAsync(
        SigningTimeRequest? approved, SigningLimitStart start, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        if (approved is not null)
        {
            return null;
        }

        var minutes = (await settings.GetAsync(cancellationToken).ConfigureAwait(false)).LimitMinutes;
        return minutes > 0 && IsOverdue(start, minutes, nowUtc)
            ? Error.Conflict(
                "signing_times.overdue",
                $"Đã quá {minutes} phút kể từ lúc {(start.FromEncounter ? "tiếp nhận" : "lập phiếu")} ({VietnamText(start.AtUtc)}) nên chưa ký được. "
                + "Hãy bấm nút ⋯ cạnh nút ký để đề xuất thời gian ký và chờ duyệt; không thấy nút thì báo quản trị cấp quyền.")
            : null;
    }

    /// <summary>Phiếu đăng ký khám bệnh phải ký trước giờ tiếp nhận (quyết định 185); đã được duyệt thời gian ký thì không xét.</summary>
    public async Task<Error?> CheckOrderAsync(
        SigningTimeRequest? approved, ConsentForm form, string templateCode, DateTimeOffset? receivedAt, CancellationToken cancellationToken) =>
        approved is null ? OutOfOrder(await order.RegistrationAsync(form, templateCode, receivedAt, cancellationToken).ConfigureAwait(false)) : null;

    public async Task<Error?> CheckOrderAsync(
        SigningTimeRequest? approved, OutpatientAssessment assessment, CancellationToken cancellationToken) =>
        approved is null ? OutOfOrder(await order.AssessmentAsync(assessment, cancellationToken).ConfigureAwait(false)) : null;

    private static Error? OutOfOrder(string? issue) => issue is null
        ? null
        : Error.Conflict(
            "signing_times.out_of_order",
            $"{issue} nên chưa ký được. Hãy bấm nút ⋯ cạnh nút ký để đề xuất thời gian ký và chờ duyệt; không thấy nút thì báo quản trị cấp quyền.");

    internal static bool IsOverdue(SigningLimitStart start, int minutes, DateTimeOffset nowUtc) => nowUtc > start.AtUtc.AddMinutes(minutes);

    private static string VietnamText(DateTimeOffset value) =>
        value.ToOffset(ConsentFormService.VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);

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
