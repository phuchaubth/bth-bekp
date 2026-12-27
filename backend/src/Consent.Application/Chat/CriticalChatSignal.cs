namespace Consent.Application.Chat;

/// <summary>
/// Đánh thức tiến trình báo kết quả nguy cấp qua Trao đổi nội bộ ngay khi hồ sơ đổi bước (quyết định 156). Chỉ là lời gọi trong bộ nhớ:
/// mất thì lượt quét định kỳ vẫn làm, và gửi tin lỗi không ảnh hưởng việc lưu hồ sơ.
/// </summary>
public sealed class CriticalChatSignal : IDisposable
{
    private readonly SemaphoreSlim _raised = new(0, 1);

    public void Raise()
    {
        try
        {
            _raised.Release();
        }
        catch (SemaphoreFullException)
        {
            // Đã có lời gọi đang chờ.
        }
    }

    public Task WaitAsync(TimeSpan atMost, CancellationToken cancellationToken) => _raised.WaitAsync(atMost, cancellationToken);

    public void Dispose() => _raised.Dispose();
}
