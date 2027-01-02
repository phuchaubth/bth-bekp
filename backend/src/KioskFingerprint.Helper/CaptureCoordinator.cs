using System.Diagnostics;
using System.Security.Cryptography;
using KioskFingerprint.Helper.Readers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KioskFingerprint.Helper;

/// <summary>Kết quả GET /v1/status: máy đọc sẵn sàng, đang bận lấy dấu, hoặc một lỗi.</summary>
internal sealed record ReaderStatus(ReaderInfo? Reader, ReaderProblem? Problem, bool Busy)
{
    public bool Ready => !Busy && Problem is null && Reader is not null;

    public static ReaderStatus BusyNow { get; } = new(null, null, true);
}

/// <summary>
/// Kết quả lấy dấu: file PNG xám hoặc một lỗi. File PNG chỉ lấy ra được một lần, qua <see cref="TakeBase64"/> (đổi sang Base64
/// rồi xóa trắng mảng PNG ngay), nên không chỗ nào cầm được file PNG mà quên xóa.
/// </summary>
internal sealed class CaptureResult
{
    private byte[]? _png;

    private CaptureResult(byte[]? png, int width, int height, int dpi, int quality, CaptureError? error)
    {
        _png = png;
        Width = width;
        Height = height;
        Dpi = dpi;
        Quality = quality;
        Error = error;
    }

    public int Width { get; }

    public int Height { get; }

    public int Dpi { get; }

    /// <summary>Chất lượng ảnh 0–100.</summary>
    public int Quality { get; }

    public CaptureError? Error { get; }

    /// <summary>Còn file PNG chưa lấy ra.</summary>
    public bool HasImage => Volatile.Read(ref _png) is not null;

    public static CaptureResult Captured(byte[] png, int width, int height, int dpi, int quality)
    {
        ArgumentNullException.ThrowIfNull(png);
        return new(png, width, height, dpi, quality, null);
    }

    public static CaptureResult Failed(CaptureError error) => new(null, 0, 0, 0, 0, error);

    /// <summary>
    /// File PNG dạng Base64 (không có tiền tố <c>data:</c>); mảng PNG bị xóa trắng ngay sau khi đổi. Chỉ gọi được một lần, khi
    /// lấy dấu được.
    /// </summary>
    public string TakeBase64()
    {
        var png = Interlocked.Exchange(ref _png, null)
            ?? throw new InvalidOperationException("Không có ảnh để lấy: lấy dấu không được, hoặc ảnh đã được lấy ra.");
        try
        {
            return Convert.ToBase64String(png);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(png);
        }
    }
}

/// <summary>
/// Điều phối máy đọc: mỗi lúc chỉ một việc (kiểm tra hoặc lấy dấu) chạm vào máy đọc, trên một luồng riêng. Lấy dấu khi đang
/// bận thì báo bận ngay (409); kiểm tra trạng thái khi đang bận cũng dùng chung khóa (TryWait(0), ISS-20) và báo
/// <c>busy:true</c> mà không mở máy đọc.
/// <para>
/// Vùng nhớ chứa ảnh vân tay là mảng ghim (<see cref="ImageBufferAllocator"/>), bị xóa trắng ngay sau khi dùng, kể cả khi lỗi:
/// vùng nhớ lấy ảnh của máy đọc SecuGen (cả phần canh tràn), ảnh thô (<see cref="Encode"/>), mảng dòng ảnh và dữ liệu nén của
/// <see cref="GrayPng"/>, file PNG (<see cref="CaptureResult.TakeBase64"/>). Còn lại trong bộ nhớ tới khi bị ghi đè, chấp nhận:
/// vùng đệm 8 KB mà bộ nén mượn của ArrayPool và vùng nhớ của zlib bên trong .NET, chuỗi Base64 (chuỗi .NET không sửa được),
/// vùng đệm của System.Text.Json và Kestrel khi gửi trả lời, vùng nhớ bên trong sgfplib.dll và trình điều khiển máy đọc.
/// </para>
/// </summary>
internal sealed class CaptureCoordinator(
    IFingerprintReader reader,
    ReaderWatchdog watchdog,
    ImageBufferAllocator allocate,
    ILogger<CaptureCoordinator> logger) : IDisposable
{
    /// <summary>Máy đọc chờ ngón tay tối đa 15 giây; trang kiosk chờ cả lượt lấy dấu tối đa 20 giây.</summary>
    public static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _stateLock = new();
    private string? _lastReaderState;

    public async Task<ReaderStatus> ProbeAsync()
    {
        if (!_gate.Wait(0))
        {
            return ReaderStatus.BusyNow;
        }

        try
        {
            var probe = await RunAsync("kiểm tra máy đọc", reader.Probe, ReaderProbe.Failed(ReaderProblem.ReaderError)).ConfigureAwait(false);
            NoteReaderState(probe.Reader, probe.Problem);
            return new ReaderStatus(probe.Reader, probe.Problem, Busy: false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CaptureResult> CaptureAsync(CancellationToken cancellationToken)
    {
        if (!_gate.Wait(0))
        {
            logger.LogInformation("BTH-DOP DiemChi: từ chối lấy dấu vì máy đọc đang bận (busy).");
            return CaptureResult.Failed(CaptureError.Busy);
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            var outcome = await RunAsync(
                "lấy dấu",
                () => reader.Capture(CaptureTimeout, cancellationToken),
                CaptureOutcome.Failed(CaptureError.ReaderError)).ConfigureAwait(false);
            var result = Encode(outcome, allocate);
            var milliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (result.Error is { } error)
            {
                logger.LogInformation("BTH-DOP DiemChi: lấy dấu không được ({Code}) sau {Milliseconds} ms.", HelperEndpoints.ErrorCode(error), milliseconds);
                if (error is CaptureError.ReaderMissing or CaptureError.SdkMissing or CaptureError.ReaderError)
                {
                    NoteReaderState(null, error switch
                    {
                        CaptureError.ReaderMissing => ReaderProblem.ReaderMissing,
                        CaptureError.SdkMissing => ReaderProblem.SdkMissing,
                        _ => ReaderProblem.ReaderError,
                    });
                }
            }
            else
            {
                logger.LogInformation(
                    "BTH-DOP DiemChi: đã lấy dấu ({Width} × {Height}, {Dpi} dpi) sau {Milliseconds} ms, chất lượng {Quality}.",
                    result.Width,
                    result.Height,
                    result.Dpi,
                    milliseconds,
                    result.Quality);
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Mã hóa ảnh thô thành PNG (mảng lấy từ <paramref name="allocate"/>) rồi xóa trắng ảnh thô, cả khi kích thước sai hay mã
    /// hóa lỗi. Kết quả lỗi không có ảnh (<see cref="CaptureOutcome.Failed"/> không mang điểm ảnh).
    /// </summary>
    internal static CaptureResult Encode(CaptureOutcome outcome, ImageBufferAllocator allocate)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(allocate);
        if (outcome.Error is { } error)
        {
            return CaptureResult.Failed(error);
        }

        var pixels = outcome.Pixels!;
        try
        {
            if (outcome.Width is < 1 or > GrayPng.MaxSide || outcome.Height is < 1 or > GrayPng.MaxSide
                || pixels.Length != outcome.Width * outcome.Height || outcome.Dpi < 1)
            {
                return CaptureResult.Failed(CaptureError.ReaderError);
            }

            var png = GrayPng.Encode(pixels, outcome.Width, outcome.Height, allocate);
            return CaptureResult.Captured(png, outcome.Width, outcome.Height, outcome.Dpi, Math.Clamp(outcome.Quality, 0, 100));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pixels);
        }
    }

    /// <summary>
    /// Chạy việc của máy đọc trên một luồng riêng (thư viện của hãng có thể chặn lâu), có canh giờ: quá giới hạn thì
    /// <see cref="ReaderWatchdog"/> dừng chương trình. Lỗi bất ngờ của máy đọc trả <paramref name="onError"/>, không làm hỏng
    /// yêu cầu; chỉ ghi loại lỗi vào nhật ký.
    /// </summary>
    private async Task<T> RunAsync<T>(string operation, Func<T> work, T onError)
    {
        using var watch = watchdog.Watch(operation);
        try
        {
            return await Task.Factory.StartNew(
                work,
                CancellationToken.None,
                TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach,
                TaskScheduler.Default).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Lỗi bất ngờ của máy đọc (thư viện hãng) không được làm sập chương trình: báo reader_error.
            logger.LogError("BTH-DOP DiemChi: máy đọc báo lỗi khi {Operation} ({Error}).", operation, ex.GetType().Name);
            return onError;
        }
    }

    /// <summary>Ghi nhật ký khi máy đọc đổi trạng thái (cắm, rút, lỗi), không ghi mỗi lần kiểm tra.</summary>
    private void NoteReaderState(ReaderInfo? info, ReaderProblem? problem)
    {
        var state = problem is { } p
            ? HelperEndpoints.ProblemCode(p)
            : info is null ? "unknown" : $"{info.Model} {info.Width}x{info.Height} {info.Dpi}dpi";
        lock (_stateLock)
        {
            if (state == _lastReaderState)
            {
                return;
            }

            _lastReaderState = state;
        }

        if (problem is null)
        {
            logger.LogInformation("BTH-DOP DiemChi: máy đọc sẵn sàng ({State}).", state);
        }
        else
        {
            logger.LogWarning("BTH-DOP DiemChi: máy đọc chưa dùng được ({State}).", state);
        }
    }
}

/// <summary>Giới hạn thời gian một lần kiểm tra hoặc lấy dấu (<see cref="ReaderWatchdog"/>).</summary>
internal sealed class ReaderWatchdogOptions
{
    public TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Canh giờ máy đọc: một lần kiểm tra hay lấy dấu (gồm các lần gọi thư viện, mỗi lần chờ tối đa 1 giây, tổng tối đa 15 giây)
/// mà quá 30 giây thì thư viện đã treo. Khi đó ghi nhật ký và dừng chương trình với mã 4; Task Scheduler bật lại trong vòng
/// 1 phút.
/// </summary>
internal sealed class ReaderWatchdog(HelperExit exit, IOptions<ReaderWatchdogOptions> options, ILogger<ReaderWatchdog> logger)
{
    public IDisposable Watch(string operation)
    {
        var limit = options.Value.Limit;
        return new Timer(_ => Expire(operation, limit), null, limit, Timeout.InfiniteTimeSpan);
    }

    private void Expire(string operation, TimeSpan limit)
    {
        logger.LogCritical(
            "BTH-DOP DiemChi: máy đọc không trả lời sau {Seconds} giây ({Operation}); dừng chương trình để Task Scheduler bật lại.",
            limit.TotalSeconds,
            operation);
        exit.Request(KioskFingerprintHelperProgram.ExitWatchdog);
    }
}

/// <summary>Mã thoát khi chương trình tự dừng (canh giờ máy đọc), trả về từ Main sau khi dừng xong.</summary>
internal sealed class HelperExit(IHostApplicationLifetime lifetime)
{
    private int _code;

    public int Code => Volatile.Read(ref _code);

    public void Request(int code)
    {
        Interlocked.CompareExchange(ref _code, code, 0);
        lifetime.StopApplication();
    }
}
