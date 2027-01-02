using Consent.Application.Notifications;

namespace Consent.Api.Background;

/// <summary>
/// Gửi thông báo đẩy ở nền (quyết định 98): nghiệp vụ chỉ xếp vào hàng đợi sau khi đã lưu, người dùng không phải chờ dịch vụ thông báo của
/// Google, Apple. Lỗi gửi chỉ ghi nhật ký (số lượng, không ghi nội dung), không ảnh hưởng nghiệp vụ.
/// </summary>
internal sealed partial class PushWorker(PushQueue queue, IServiceScopeFactory scopes, ILogger<PushWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var dispatch in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<PushDispatcher>();
                var result = await dispatcher.DispatchAsync(dispatch, stoppingToken).ConfigureAwait(false);
                LogDispatched(logger, dispatch.Payload.Topic.ToString(), result.Sent, result.Removed, result.Failed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Một lần gửi lỗi (mất kết nối CSDL…) không được làm dừng tiến trình gửi nền.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex, dispatch.Payload.Topic.ToString());
            }
        }
    }

    [LoggerMessage(EventId = 9801, Level = LogLevel.Information, Message = "Thông báo đẩy {Topic}: đã gửi {Sent}, gỡ {Removed}, lỗi {Failed}.")]
    private static partial void LogDispatched(ILogger logger, string topic, int sent, int removed, int failed);

    [LoggerMessage(EventId = 9802, Level = LogLevel.Warning, Message = "Gửi thông báo đẩy {Topic} không thành công.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string topic);
}
