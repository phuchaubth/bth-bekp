using Consent.Application.Emr;

namespace Consent.Api.Background;

/// <summary>
/// Tự gửi phiếu đã ký lên HIS (quyết định 206): mỗi phút chạy một lượt của hàng tự gửi. Công tắc tắt hoặc chưa có phiếu tới lượt thì không gọi HIS.
/// Lượt trước chưa xong thì không chạy lượt mới.
/// </summary>
internal sealed partial class EmrWorker(EmrQueueRunner queue, ILogger<EmrWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Interval);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await queue.RunAsync(stoppingToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Lỗi một lượt (mất kết nối CSDL…) không được làm dừng việc tự gửi; lượt sau làm lại.
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
                {
                    LogFailed(logger, ex);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dịch vụ đang dừng.
        }
    }

    [LoggerMessage(EventId = 20601, Level = LogLevel.Warning, Message = "Tự gửi phiếu lên HIS có lỗi, lượt sau làm lại.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
