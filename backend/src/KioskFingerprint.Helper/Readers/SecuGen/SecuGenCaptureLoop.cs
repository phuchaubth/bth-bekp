namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Kết quả vòng lấy dấu: có ảnh đủ rõ (kèm chất lượng 0–100) hoặc một lỗi; <see cref="SdkCode"/> là mã của SDK làm vòng dừng
/// (0 nếu không do SDK), chỉ để ghi nhật ký.
/// </summary>
internal readonly record struct CaptureLoopResult(CaptureError? Error, uint Quality, uint SdkCode);

/// <summary>
/// Vòng chờ ngón tay của máy đọc SecuGen, tách khỏi lời gọi thư viện để kiểm thử được trên Linux. Mỗi lần gọi
/// SGFPM_GetImageEx chờ tối đa một lát (1 giây); giữa hai lát kiểm tra trang kiosk còn chờ không, nên hủy (người bệnh bấm "Ký
/// tay thay", rời màn hình, hết giờ chờ) dừng trong khoảng 1 giây. Có ảnh thì đo chất lượng: đủ ngưỡng là xong, chưa đủ thì thử
/// tiếp tới hết hạn rồi báo ảnh chưa rõ; không lần nào thấy ngón tay thì báo không thấy ngón tay.
/// </summary>
internal static class SecuGenCaptureLoop
{
    /// <summary>Lấy một ảnh vào vùng nhớ của máy đọc, chờ tối đa <paramref name="milliseconds"/>; trả mã của SDK.</summary>
    public delegate uint GetImage(uint milliseconds);

    /// <summary>Đo chất lượng ảnh vừa lấy (0–100); trả mã của SDK.</summary>
    public delegate uint GetQuality(out uint quality);

    public static CaptureLoopResult Run(
        TimeSpan timeout,
        TimeSpan slice,
        int qualityMinimum,
        TimeProvider time,
        CancellationToken cancellationToken,
        GetImage getImage,
        GetQuality getQuality)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(getImage);
        ArgumentNullException.ThrowIfNull(getQuality);
        var started = time.GetTimestamp();
        var sawFinger = false;
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new CaptureLoopResult(CaptureError.Cancelled, 0, SecuGenCodes.ErrorNone);
            }

            var remaining = timeout - time.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                return new CaptureLoopResult(sawFinger ? CaptureError.PoorQuality : CaptureError.NoFinger, 0, SecuGenCodes.ErrorNone);
            }

            var wait = remaining < slice ? remaining : slice;
            var code = getImage((uint)Math.Max(1, Math.Ceiling(wait.TotalMilliseconds)));
            if (code == SecuGenCodes.ErrorTimeout)
            {
                continue;
            }

            if (code != SecuGenCodes.ErrorNone)
            {
                return new CaptureLoopResult(SecuGenCodes.CaptureErrorFor(code), 0, code);
            }

            var qualityCode = getQuality(out var quality);
            if (qualityCode != SecuGenCodes.ErrorNone)
            {
                return new CaptureLoopResult(CaptureError.ReaderError, 0, qualityCode);
            }

            if (quality >= qualityMinimum)
            {
                return new CaptureLoopResult(null, Math.Min(quality, 100), SecuGenCodes.ErrorNone);
            }

            sawFinger = true;
        }
    }
}
