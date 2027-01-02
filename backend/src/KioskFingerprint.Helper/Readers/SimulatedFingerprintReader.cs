using System.Diagnostics;

namespace KioskFingerprint.Helper.Readers;

/// <summary>Cách máy đọc giả lập trả lời (<c>Simulated:Behavior</c>), để chạy thử mọi nhánh của trang kiosk khi chưa có máy đọc.</summary>
internal enum SimulatedBehavior
{
    /// <summary>Lấy dấu được ngay.</summary>
    Ok,

    /// <summary>Không thấy ngón tay (như hết 15 giây chờ).</summary>
    NoFinger,

    /// <summary>Có ngón tay nhưng ảnh chưa đủ rõ.</summary>
    PoorQuality,

    /// <summary>Máy đọc nghi ngón giả.</summary>
    FakeFinger,

    /// <summary>Chưa cắm máy đọc.</summary>
    ReaderMissing,

    /// <summary>Chưa cài thư viện SecuGen.</summary>
    SdkMissing,

    /// <summary>Máy đọc báo lỗi.</summary>
    ReaderError,

    /// <summary>Ngón tay đặt lên sau vài giây: để thử trạng thái "Đang chờ ngón tay…", nút "Ký tay thay", hủy giữa chừng.</summary>
    Slow,
}

/// <summary>
/// Máy đọc giả lập (chỉ chạy ở môi trường Development, bản chính thức từ chối): trả ảnh vân tay tổng hợp, không lấy từ ngón
/// tay người thật, giống ảnh xám 8 bit 300 × 400 điểm ảnh, 500 dpi như máy đọc thật.
/// </summary>
internal sealed class SimulatedFingerprintReader(SimulatedBehavior behavior, TimeSpan? slowDelay = null) : IFingerprintReader
{
    public const string Model = "Máy đọc (giả lập)";

    public const int Width = 300;

    public const int Height = 400;

    public const int Dpi = 500;

    public const int Quality = 80;

    /// <summary>Với <see cref="SimulatedBehavior.Slow"/>: ngón tay "đặt lên" sau chừng này.</summary>
    public static readonly TimeSpan DefaultSlowDelay = TimeSpan.FromSeconds(8);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    private readonly TimeSpan _slowDelay = slowDelay ?? DefaultSlowDelay;

    public SimulatedBehavior Behavior => behavior;

    public string Description => $"giả lập ({behavior})";

    public ReaderProbe Probe() => behavior switch
    {
        SimulatedBehavior.ReaderMissing => ReaderProbe.Failed(ReaderProblem.ReaderMissing),
        SimulatedBehavior.SdkMissing => ReaderProbe.Failed(ReaderProblem.SdkMissing),
        SimulatedBehavior.ReaderError => ReaderProbe.Failed(ReaderProblem.ReaderError),
        _ => ReaderProbe.Ready(new ReaderInfo(Model, Width, Height, Dpi)),
    };

    public CaptureOutcome Capture(TimeSpan timeout, CancellationToken cancellationToken)
    {
        switch (behavior)
        {
            case SimulatedBehavior.NoFinger:
                return CaptureOutcome.Failed(CaptureError.NoFinger);
            case SimulatedBehavior.PoorQuality:
                return CaptureOutcome.Failed(CaptureError.PoorQuality);
            case SimulatedBehavior.FakeFinger:
                return CaptureOutcome.Failed(CaptureError.FakeFinger);
            case SimulatedBehavior.ReaderMissing:
                return CaptureOutcome.Failed(CaptureError.ReaderMissing);
            case SimulatedBehavior.SdkMissing:
                return CaptureOutcome.Failed(CaptureError.SdkMissing);
            case SimulatedBehavior.ReaderError:
                return CaptureOutcome.Failed(CaptureError.ReaderError);
            case SimulatedBehavior.Slow:
                // Như máy đọc thật: chờ từng quãng ngắn, kiểm tra trang kiosk còn chờ không, hết hạn thì báo không thấy ngón tay.
                var started = Stopwatch.GetTimestamp();
                while (Stopwatch.GetElapsedTime(started) < _slowDelay)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return CaptureOutcome.Failed(CaptureError.Cancelled);
                    }

                    if (Stopwatch.GetElapsedTime(started) >= timeout)
                    {
                        return CaptureOutcome.Failed(CaptureError.NoFinger);
                    }

                    cancellationToken.WaitHandle.WaitOne(PollInterval);
                }

                break;
        }

        return CaptureOutcome.Captured(CreateImage(), Width, Height, Dpi, Quality);
    }

    /// <summary>
    /// Ảnh vân tay tổng hợp, lần nào cũng như nhau: các vân hình sin đồng tâm (hơi lượn theo góc) trong một hình bầu dục trên nền
    /// trắng, thêm nhiễu từ một hạt cố định. Vân tối, rãnh sáng; khoảng một phần tư số điểm ảnh tối, trong ngưỡng máy chủ nhận
    /// (1–95%). Mảng nằm ở vùng nhớ không bị dời chỗ để xóa trắng được hết sau khi dùng.
    /// </summary>
    internal static byte[] CreateImage()
    {
        var pixels = GC.AllocateUninitializedArray<byte>(Width * Height, pinned: true);
        var noise = 130u;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                // xorshift32: dãy nhiễu cố định, không phụ thuộc phiên bản .NET.
                noise ^= noise << 13;
                noise ^= noise >> 17;
                noise ^= noise << 5;
                var jitter = (int)(noise % 25) - 12;

                var dx = (x - (Width / 2.0)) / (Width * 0.42);
                var dy = (y - (Height * 0.52)) / (Height * 0.44);
                var radius = Math.Sqrt((dx * dx) + (dy * dy));
                int shade;
                if (radius > 1)
                {
                    shade = 244 + (jitter / 2);
                }
                else
                {
                    var ridge = Math.Sin((radius * 2 * Math.PI * 13) + (0.7 * Math.Sin(Math.Atan2(dy, dx) * 3)));
                    shade = 140 - (int)(95 * ridge) + jitter;
                }

                pixels[(y * Width) + x] = (byte)Math.Clamp(shade, 0, 255);
            }
        }

        return pixels;
    }
}
