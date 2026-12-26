using Consent.Application.Chat;

namespace Consent.Api.Background;

/// <summary>Mỗi giờ xóa tin nhắn, hình quá thời hạn lưu của Chat nội bộ (quyết định 145). Nhật ký chỉ ghi số tin.</summary>
internal sealed partial class ChatRetentionWorker(IServiceScopeFactory scopes, ILogger<ChatRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstDelay, stoppingToken).ConfigureAwait(false);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var deleted = await scope.ServiceProvider.GetRequiredService<ChatService>().PurgeExpiredAsync(stoppingToken).ConfigureAwait(false);
                    if (deleted > 0)
                    {
                        LogPurged(logger, deleted);
                    }
                }
#pragma warning disable CA1031 // Lỗi một lần (mất kết nối CSDL…) không được làm dừng việc dọn; giờ sau làm lại.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogFailed(logger, ex);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Dịch vụ đang dừng.
        }
    }

    [LoggerMessage(EventId = 14501, Level = LogLevel.Information, Message = "Trao đổi nội bộ: đã xóa {Count} tin quá thời hạn lưu.")]
    private static partial void LogPurged(ILogger logger, int count);

    [LoggerMessage(EventId = 14502, Level = LogLevel.Warning, Message = "Trao đổi nội bộ: xóa tin quá thời hạn không thành công, sẽ làm lại.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>Nhắc lại thông báo đẩy của tin ưu tiên chưa đọc, mỗi 2 phút trong 20 phút (quyết định 145).</summary>
internal sealed partial class ChatPriorityWorker(IServiceScopeFactory scopes, ILogger<ChatPriorityWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(ChatService.PriorityRepeatEvery);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<ChatService>().RemindPriorityAsync(stoppingToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Lỗi một lần (mất kết nối CSDL…) không được làm dừng việc nhắc; lượt sau làm lại.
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

    [LoggerMessage(EventId = 14503, Level = LogLevel.Warning, Message = "Trao đổi nội bộ: nhắc lại tin ưu tiên không thành công, sẽ làm lại.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>Tự chuyển tin ưu tiên chưa ai đọc cho người trực còn lại, rồi Trưởng khoa (quyết định 152).</summary>
internal sealed partial class ChatEscalationWorker(IServiceScopeFactory scopes, ILogger<ChatEscalationWorker> logger) : BackgroundService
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
                    await scope.ServiceProvider.GetRequiredService<ChatEscalator>().RunAsync(stoppingToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Lỗi một lần (mất kết nối CSDL…) không được làm dừng việc chuyển; lượt sau làm lại.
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

    [LoggerMessage(EventId = 14504, Level = LogLevel.Warning, Message = "Trao đổi nội bộ: tự chuyển tin ưu tiên không thành công, sẽ làm lại.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
