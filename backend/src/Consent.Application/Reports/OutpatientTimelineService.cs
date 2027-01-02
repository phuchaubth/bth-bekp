using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Application.SigningTimes;
using Consent.Domain.Authorization;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;
using Consent.Shared;

namespace Consent.Application.Reports;

/// <summary>Loại phiếu ngoại trú: đăng ký khám bệnh, nhận định của điều dưỡng, nhận định của bác sĩ.</summary>
public enum OutpatientFormKind
{
    Registration,
    Nurse,
    Doctor,
}

public enum OutpatientMilestone
{
    Created,
    PatientSigned,
    Completed,
}

/// <summary>Các mốc của một phiếu đọc từ CSDL, không có thông tin người bệnh.</summary>
public sealed record OutpatientTimelineRecord(
    Guid Id,
    string Number,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PatientSignedAtUtc,
    DateTimeOffset? CompletedAtUtc);

/// <param name="Reached">Số phiếu đã qua mốc.</param>
/// <param name="Waiting">Số phiếu đã qua mốc trước, đang chờ mốc này.</param>
/// <param name="MedianMinutes">Trung vị số phút từ mốc trước (mốc đầu: từ lúc tiếp nhận); <c>null</c> khi chưa có phiếu để tính.</param>
public sealed record OutpatientTimelineStep(OutpatientMilestone Milestone, int Reached, int Waiting, int? MedianMinutes);

public sealed record OutpatientTimelineHour(int Hour, int Created, int Completed);

/// <param name="Overdue">Hoàn tất sau hạn ký, hoặc chưa hoàn tất mà đã quá hạn ký (quyết định 178).</param>
public sealed record OutpatientTimelineItem(
    Guid Id,
    string Number,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PatientSignedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    bool Overdue);

/// <param name="LimitMinutes">Hạn ký đang đặt; 0 là không giới hạn (khi đó <paramref name="Overdue"/> = 0).</param>
/// <param name="MedianMinutes">Trung vị số phút từ tiếp nhận đến hoàn tất.</param>
public sealed record OutpatientTimelineDto(
    OutpatientFormKind Kind,
    DateOnly From,
    DateOnly To,
    int Total,
    IReadOnlyList<OutpatientTimelineStep> Steps,
    int? MedianMinutes,
    int? MaxMinutes,
    int LimitMinutes,
    int Overdue,
    IReadOnlyList<OutpatientTimelineHour> Hours,
    IReadOnlyList<OutpatientTimelineItem> Items);

/// <summary>
/// Thống kê theo từng mốc thời gian của phiếu ngoại trú trên trang Tổng quan (quyết định 180): các phiếu lập trong 1, 7 hoặc 30 ngày gần
/// nhất, trong phạm vi khoa của người xem. Giờ là giờ thực tế, không phải giờ ký được duyệt. Phiếu đã hủy, đã thu hồi không tính.
/// </summary>
public sealed class OutpatientTimelineService(
    IConsentStatisticsRepository forms,
    IConsentTemplateRepository templates,
    IOutpatientAssessmentRepository assessments,
    SigningTimeSettingsService signingSettings,
    IClock clock,
    ICurrentUser currentUser)
{
    public const int ItemCount = 10;

    private static readonly int[] AllowedDays = [1, 7, 30];

    public async Task<Result<OutpatientTimelineDto>> GetAsync(OutpatientFormKind kind, int days, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(kind))
        {
            return Error.ValidationField("kind", "Loại phiếu không hợp lệ.");
        }

        if (!AllowedDays.Contains(days))
        {
            return Error.ValidationField("days", "Chọn 1, 7 hoặc 30 ngày.");
        }

        if (!CanRead(kind))
        {
            return Error.Forbidden("dashboard.outpatient_forbidden", "Tài khoản không có quyền xem loại phiếu này.");
        }

        var today = ReportDates.Today(clock.UtcNow);
        var from = today.AddDays(1 - days);
        var records = await LoadAsync(
            kind, ConsentFormService.StartOfDayUtc(from)!.Value, ConsentFormService.StartOfDayUtc(today.AddDays(1))!.Value, cancellationToken)
            .ConfigureAwait(false);
        var limit = (await signingSettings.GetAsync(cancellationToken).ConfigureAwait(false)).LimitMinutes;
        return Build(kind, from, today, records, limit, clock.UtcNow);
    }

    private bool CanRead(OutpatientFormKind kind) => kind == OutpatientFormKind.Registration
        ? currentUser.HasPermission(Permissions.ConsentsRead)
        : currentUser.HasPermission(Permissions.AssessmentsRead)
          || currentUser.HasPermission(Permissions.AssessmentsRecord)
          || currentUser.HasPermission(Permissions.AssessmentsRecordDoctor);

    private async Task<IReadOnlyList<OutpatientTimelineRecord>> LoadAsync(
        OutpatientFormKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var scopeAll = currentUser.HasPermission(Permissions.ScopeAllDepartments);
        if (kind != OutpatientFormKind.Registration)
        {
            return await assessments.ListTimelineAsync(
                new OutpatientAssessmentSearch(
                    scopeAll ? null : [.. currentUser.DepartmentIds],
                    Status: null,
                    fromUtc,
                    toUtc,
                    Keyword: null,
                    kind == OutpatientFormKind.Doctor ? OutpatientAssessmentKind.Doctor : OutpatientAssessmentKind.Nurse),
                cancellationToken).ConfigureAwait(false);
        }

        // Mẫu đã ngưng dùng vẫn thống kê được phiếu đã lập.
        var template = (await templates.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(t => t.Code == DefaultConsentTemplates.OutpatientRegistrationCode);
        return template is null
            ? []
            : await forms.ListTimelineAsync(
                new ConsentFormSearch(
                    Status: null, template.Id, PatientId: null, DepartmentId: null, fromUtc, toUtc, Keyword: null,
                    Page: 1, PageSize: 1, scopeAll, currentUser.DepartmentIds, currentUser.UserId),
                cancellationToken).ConfigureAwait(false);
    }

    public static OutpatientTimelineDto Build(
        OutpatientFormKind kind, DateOnly from, DateOnly to, IReadOnlyList<OutpatientTimelineRecord> records, int limitMinutes, DateTimeOffset nowUtc)
    {
        OutpatientMilestone[] milestones = kind == OutpatientFormKind.Registration
            ? [OutpatientMilestone.Created, OutpatientMilestone.PatientSigned, OutpatientMilestone.Completed]
            : [OutpatientMilestone.Created, OutpatientMilestone.Completed];
        List<OutpatientTimelineStep> steps = [];
        for (var i = 0; i < milestones.Length; i++)
        {
            var milestone = milestones[i];
            Func<OutpatientTimelineRecord, DateTimeOffset?> previous = i == 0 ? r => r.ReceivedAt : r => At(r, milestones[i - 1]);
            steps.Add(new OutpatientTimelineStep(
                milestone,
                records.Count(r => At(r, milestone) is not null),
                i == 0 ? 0 : records.Count(r => At(r, milestone) is null && previous(r) is not null),
                Median(records.Select(r => Minutes(previous(r), At(r, milestone))))));
        }

        var totals = records.Select(r => Minutes(r.ReceivedAt, r.CompletedAtUtc)).OfType<int>().ToList();
        return new OutpatientTimelineDto(
            kind,
            from,
            to,
            records.Count,
            steps,
            Median(totals.Select(m => (int?)m)),
            totals.Count == 0 ? null : totals.Max(),
            limitMinutes,
            records.Count(IsOverdue),
            [.. Enumerable.Range(0, 24).Select(hour => new OutpatientTimelineHour(
                hour, records.Count(r => HourOf(r.CreatedAtUtc) == hour), records.Count(r => r.CompletedAtUtc is { } at && HourOf(at) == hour)))],
            [.. records
                .OrderByDescending(r => r.CreatedAtUtc)
                .ThenByDescending(r => r.Number, StringComparer.Ordinal)
                .Take(ItemCount)
                .Select(r => new OutpatientTimelineItem(
                    r.Id, r.Number, r.ReceivedAt, r.CreatedAtUtc, r.PatientSignedAtUtc, r.CompletedAtUtc, IsOverdue(r)))]);

        bool IsOverdue(OutpatientTimelineRecord record) => limitMinutes > 0
            && (record.CompletedAtUtc ?? nowUtc) > SigningLimitStart.Of(record.ReceivedAt, record.CreatedAtUtc).AtUtc.AddMinutes(limitMinutes);
    }

    private static DateTimeOffset? At(OutpatientTimelineRecord record, OutpatientMilestone milestone) => milestone switch
    {
        OutpatientMilestone.Created => record.CreatedAtUtc,
        OutpatientMilestone.PatientSigned => record.PatientSignedAtUtc,
        _ => record.CompletedAtUtc,
    };

    private static int HourOf(DateTimeOffset at) => at.ToOffset(ConsentFormService.VietnamOffset).Hour;

    /// <summary>
    /// Số phút giữa hai mốc, tính theo giờ:phút hiện trên màn hình (bỏ giây). Mốc sau xảy ra trước mốc trước (phiếu làm trên kiosk rồi mới
    /// tiếp nhận) thì không tính.
    /// </summary>
    private static int? Minutes(DateTimeOffset? start, DateTimeOffset? end)
    {
        if (start is not { } s || end is not { } e)
        {
            return null;
        }

        var minutes = (e.UtcTicks / TimeSpan.TicksPerMinute) - (s.UtcTicks / TimeSpan.TicksPerMinute);
        return minutes < 0 ? null : (int)minutes;
    }

    private static int? Median(IEnumerable<int?> values)
    {
        var sorted = values.OfType<int>().Order().ToList();
        if (sorted.Count == 0)
        {
            return null;
        }

        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1
            ? sorted[middle]
            : (int)Math.Round((sorted[middle - 1] + sorted[middle]) / 2.0, MidpointRounding.AwayFromZero);
    }
}
