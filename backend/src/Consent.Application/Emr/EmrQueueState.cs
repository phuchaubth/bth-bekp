namespace Consent.Application.Emr;

/// <summary>Hàng tự gửi đang nghỉ vì HIS lỗi: từ lúc nào, bao giờ thử lại, vì sao.</summary>
/// <param name="NeedsFix">Sai cấu hình hoặc thiếu quyền trên HIS: tự thử lại cũng không hết, phải có người sửa.</param>
/// <param name="Unanswered">Dừng vì hỏi HIS không được (tra lượt tiếp nhận, hỏi bản đính kèm), chưa tới bước tải tệp hay ghi.</param>
public sealed record EmrQueueStop(DateTimeOffset SinceUtc, DateTimeOffset NextTryAtUtc, string Reason, bool NeedsFix, bool Unanswered);

/// <summary>
/// Hàng tự gửi đang chạy hay đang nghỉ (quyết định 206). HIS lỗi thì nghỉ 5, 10, 20 rồi 30 phút mỗi lần, để HIS vừa bật lại không bị dồn; HIS nhận lại
/// thì chạy bình thường. Giữ trong bộ nhớ: máy chủ khởi động lại thì thử ngay.
/// </summary>
public sealed class EmrQueueState
{
    /// <summary>Bao lâu xét một lần có gì cần báo người phụ trách không.</summary>
    private static readonly TimeSpan NoticeInterval = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private EmrQueueStop? _stop;
    private DateTimeOffset? _lastRunAtUtc;
    private DateTimeOffset? _noticeCheckedAtUtc;
    private int _rests;

    public EmrQueueStop? Stop
    {
        get
        {
            lock (_gate)
            {
                return _stop;
            }
        }
    }

    public bool IsResting(DateTimeOffset nowUtc) => Stop is { } stop && nowUtc < stop.NextTryAtUtc;

    public void Rest(string reason, bool needsFix, bool unanswered, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            _rests++;
            var pause = TimeSpan.FromMinutes(_rests switch { 1 => 5, 2 => 10, 3 => 20, _ => 30 });
            _stop = new EmrQueueStop(_stop?.SinceUtc ?? nowUtc, nowUtc + pause, reason, needsFix, unanswered);
        }
    }

    /// <summary>Vừa gửi được một phiếu qua đủ các bước của việc tự gửi, hoặc quản trị vừa đổi cấu hình: không còn gì phải nghỉ.</summary>
    public void Resume()
    {
        lock (_gate)
        {
            _stop = null;
            _rests = 0;
        }
    }

    /// <summary>
    /// HIS vừa trả lời được câu hỏi, nhưng phiếu đó có vấn đề riêng nên chưa gửi gì. Dừng vì hỏi không được thì hết dừng; dừng ở bước tải tệp hay ghi
    /// thì chưa biết đã hết lỗi chưa.
    /// </summary>
    public void Answered()
    {
        if (Stop is { Unanswered: true })
        {
            Resume();
        }
    }

    /// <summary>
    /// Có người vừa gửi tay được, nhưng không qua đủ các bước của việc tự gửi (bệnh án nội trú, câu tra không trả số file đã có, HIS đã có từ lần trước):
    /// hàng thử lại ngay. Đang dừng vì sai cấu hình thì vẫn nhớ dừng từ lúc nào, quên đi thì không bao giờ tới lúc báo người phụ trách.
    /// </summary>
    public void SentByHand(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_stop is { NeedsFix: true } stop)
            {
                _stop = stop with { NextTryAtUtc = nowUtc };
                return;
            }
        }

        Resume();
    }

    public void Ran(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            _lastRunAtUtc = nowUtc;
        }
    }

    /// <summary>Tới lúc xét việc báo người phụ trách chưa; hỏi được một lần thì tính luôn là đã xét.</summary>
    public bool TakeNoticeCheck(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_noticeCheckedAtUtc is { } last && nowUtc - last < NoticeInterval)
            {
                return false;
            }

            _noticeCheckedAtUtc = nowUtc;
            return true;
        }
    }

    /// <summary>Tình trạng để hiện trên trang Đẩy lên HIS; <c>null</c> khi không tự gửi.</summary>
    internal EmrAutoStatusDto? Describe(EmrAutoSettings? auto, DateTimeOffset nowUtc)
    {
        if (auto?.StartsAtUtc is not { } startsAt)
        {
            return null;
        }

        lock (_gate)
        {
            return new EmrAutoStatusDto(
                startsAt,
                auto.WaitMinutes,
                _lastRunAtUtc,
                _stop is { } stop
                    ? new EmrQueueStopDto(stop.SinceUtc, stop.NextTryAtUtc > nowUtc ? stop.NextTryAtUtc : null, stop.Reason, stop.NeedsFix)
                    : null);
        }
    }
}
