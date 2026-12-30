using Consent.Application.OutpatientAssessments;

namespace Consent.Api.Background;

/// <summary>
/// Nhắc bác sĩ (quyết định 181), điều dưỡng (quyết định 184) về phiếu nhận định. Mỗi 30 giây chỉ xem đã tới lúc chưa; số phút giữa hai lần hỏi HIS theo
/// Cấu hình hệ thống. Lần trước chưa xong thì không chạy lần mới.
/// </summary>
internal sealed partial class ExaminationAlertWorker(IServiceScopeFactory scopes, ILogger<ExaminationAlertWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Interval);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await RunAsync<ExaminationAlerts>("bác sĩ", alerts => alerts.RunAsync(stoppingToken)).ConfigureAwait(false);
                await RunAsync<NurseAssessmentAlerts>("điều dưỡng", alerts => alerts.RunAsync(stoppingToken)).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Dịch vụ đang dừng.
        }
    }

    private async Task RunAsync<T>(string who, Func<T, Task> run)
        where T : notnull
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await run(scope.ServiceProvider.GetRequiredService<T>()).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Lỗi một lần (mất kết nối CSDL…) không được làm dừng việc nhắc; lượt sau làm lại.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFailed(logger, who, ex);
        }
    }

    [LoggerMessage(EventId = 18101, Level = LogLevel.Warning, Message = "Nhắc {Who} về phiếu nhận định không thành công, sẽ làm lại.")]
    private static partial void LogFailed(ILogger logger, string who, Exception exception);
}
