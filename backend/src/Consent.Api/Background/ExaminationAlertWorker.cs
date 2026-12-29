using Consent.Application.OutpatientAssessments;

namespace Consent.Api.Background;

/// <summary>
/// Báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181). Mỗi 30 giây chỉ xem đã tới lúc chưa; số phút giữa hai lần hỏi HIS theo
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
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<ExaminationAlerts>().RunAsync(stoppingToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Lỗi một lần (mất kết nối CSDL…) không được làm dừng việc báo; lượt sau làm lại.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogFailed(logger, ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Dịch vụ đang dừng.
        }
    }

    [LoggerMessage(EventId = 18101, Level = LogLevel.Warning, Message = "Báo bác sĩ chưa lập phiếu nhận định không thành công, sẽ làm lại.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
