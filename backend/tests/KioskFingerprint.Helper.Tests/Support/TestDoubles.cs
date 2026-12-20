using System.Collections.Concurrent;
using KioskFingerprint.Helper.Readers;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace KioskFingerprint.Helper.Tests.Support;

/// <summary>Một dòng nhật ký đã ghi.</summary>
internal sealed record LogEntry(string Category, LogLevel Level, string Message);

/// <summary>Bộ ghi nhật ký giữ mọi dòng trong bộ nhớ.</summary>
internal sealed class LogCapture : ILoggerProvider
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyList<LogEntry> Entries => [.. _entries];

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(_entries, categoryName);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(ConcurrentQueue<LogEntry> entries, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            var message = formatter(state, exception);
            entries.Enqueue(new LogEntry(category, logLevel, exception is null ? message : $"{message} {exception}"));
        }
    }
}

/// <summary>Đồng hồ chỉnh tay: thời gian chỉ chạy khi test gọi <see cref="Advance"/>.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private long _ticks = new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.Zero).UtcTicks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    public void Advance(TimeSpan duration) => Interlocked.Add(ref _ticks, duration.Ticks);
}

/// <summary>
/// Máy đọc thử: đếm lần kiểm tra và lấy dấu, đo số lời gọi chạy cùng lúc, ghi lại luồng chạy từng lời gọi; có thể giữ lời gọi
/// lại tới khi test cho đi tiếp (hủy từ trang kiosk thì lấy dấu dừng ngay). Ảnh trả về là ảnh tổng hợp của máy đọc giả lập,
/// hoặc ảnh do <paramref name="image"/> cấp.
/// </summary>
internal sealed class ScriptedReader(TimeSpan? workDuration = null, Func<byte[]>? image = null) : IFingerprintReader
{
    private static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(30);

    private readonly ManualResetEventSlim _captureGate = new(initialState: true);
    private readonly ManualResetEventSlim _probeGate = new(initialState: true);
    private readonly ConcurrentQueue<ReaderThread> _threads = new();
    private readonly ConcurrentQueue<TimeSpan> _timeouts = new();
    private int _active;
    private int _maxActive;
    private int _probes;
    private int _captures;
    private int _cancelled;

    public TaskCompletionSource CaptureStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource ProbeStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lỗi trả về khi lấy dấu; null là lấy được.</summary>
    public CaptureError? Failure { get; set; }

    public string Description => "máy đọc thử (giả lập)";

    public int Probes => Volatile.Read(ref _probes);

    public int Captures => Volatile.Read(ref _captures);

    public int Calls => Probes + Captures;

    public int Cancelled => Volatile.Read(ref _cancelled);

    public int MaxActive => Volatile.Read(ref _maxActive);

    /// <summary>Luồng đã chạy từng lời gọi (kiểm tra, lấy dấu), theo thứ tự.</summary>
    public IReadOnlyList<ReaderThread> Threads => [.. _threads];

    /// <summary>Thời gian chờ ngón tay chương trình giao cho máy đọc ở từng lần lấy dấu, theo thứ tự.</summary>
    public IReadOnlyList<TimeSpan> Timeouts => [.. _timeouts];

    public void HoldCaptures() => _captureGate.Reset();

    public void ReleaseCaptures() => _captureGate.Set();

    public void HoldProbes() => _probeGate.Reset();

    public void ReleaseProbes() => _probeGate.Set();

    public ReaderProbe Probe()
    {
        Enter("probe");
        try
        {
            Interlocked.Increment(ref _probes);
            ProbeStarted.TrySetResult();
            _probeGate.Wait(HoldLimit);
            Work(CancellationToken.None);
            return ReaderProbe.Ready(new ReaderInfo(SimulatedFingerprintReader.Model, 300, 400, 500));
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }

    public CaptureOutcome Capture(TimeSpan timeout, CancellationToken cancellationToken)
    {
        Enter("capture");
        try
        {
            _timeouts.Enqueue(timeout);
            Interlocked.Increment(ref _captures);
            CaptureStarted.TrySetResult();
            try
            {
                _captureGate.Wait(HoldLimit, cancellationToken);
                Work(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref _cancelled);
                return CaptureOutcome.Failed(CaptureError.Cancelled);
            }

            return Failure is { } failure
                ? CaptureOutcome.Failed(failure)
                : CaptureOutcome.Captured(image?.Invoke() ?? SimulatedFingerprintReader.CreateImage(), 300, 400, 500, 80);
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }

    private void Work(CancellationToken cancellationToken)
    {
        if (workDuration is { } duration)
        {
            Task.Delay(duration, cancellationToken).GetAwaiter().GetResult();
        }
    }

    private void Enter(string call)
    {
        var thread = Thread.CurrentThread;
        _threads.Enqueue(new ReaderThread(call, thread.IsThreadPoolThread, thread.IsBackground));
        var now = Interlocked.Increment(ref _active);
        var max = Volatile.Read(ref _maxActive);
        while (now > max)
        {
            var seen = Interlocked.CompareExchange(ref _maxActive, now, max);
            if (seen == max)
            {
                break;
            }

            max = seen;
        }
    }
}

/// <summary>Luồng chạy một lời gọi máy đọc: có thuộc nhóm luồng dùng chung (thread pool) không, có phải luồng nền không.</summary>
internal sealed record ReaderThread(string Call, bool IsThreadPoolThread, bool IsBackground);

/// <summary>
/// Bộ cấp vùng nhớ ảnh ghi lại mọi mảng đã cấp (vẫn là mảng ghim như bản thật), để kiểm tra mảng nào đã bị xóa trắng. Có thể
/// cho lần cấp thứ <see cref="FailAt"/> ném lỗi.
/// </summary>
internal sealed class RecordingAllocator
{
    private readonly ConcurrentQueue<byte[]> _buffers = new();
    private int _count;

    /// <summary>Lần cấp (đếm từ 1) ném <see cref="InsufficientMemoryException"/>; null là không bao giờ.</summary>
    public int? FailAt { get; init; }

    public IReadOnlyList<byte[]> Buffers => [.. _buffers];

    public byte[] Allocate(int length)
    {
        if (Interlocked.Increment(ref _count) == FailAt)
        {
            throw new InsufficientMemoryException("Hết bộ nhớ (giả lập).");
        }

        var buffer = GC.AllocateUninitializedArray<byte>(length, pinned: true);
        // Tô sẵn khác 0 để mảng nào không được ghi đè rồi xóa trắng thì test thấy ngay.
        buffer.AsSpan().Fill(0x5A);
        _buffers.Enqueue(buffer);
        return buffer;
    }

    /// <summary>Ảnh tổng hợp của máy đọc giả lập, đặt trong một mảng của bộ cấp này.</summary>
    public byte[] SimulatedImage()
    {
        var source = SimulatedFingerprintReader.CreateImage();
        var pixels = Allocate(source.Length);
        source.CopyTo(pixels);
        Array.Clear(source);
        return pixels;
    }

    public static bool IsZero(byte[] buffer) => buffer.AsSpan().IndexOfAnyExcept((byte)0) < 0;
}

/// <summary>Bọc một máy đọc, báo cho test biết lúc lấy dấu đã bắt đầu (đã giữ khóa máy đọc).</summary>
internal sealed class SignallingReader(IFingerprintReader inner) : IFingerprintReader
{
    public TaskCompletionSource CaptureStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Description => inner.Description;

    public ReaderProbe Probe() => inner.Probe();

    public CaptureOutcome Capture(TimeSpan timeout, CancellationToken cancellationToken)
    {
        CaptureStarted.TrySetResult();
        return inner.Capture(timeout, cancellationToken);
    }
}

/// <summary>Thư mục tạm cho file cấu hình; xóa khi xong.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder() => FullPath = Directory.CreateTempSubdirectory("bthdop-diemchi-").FullName;

    public string FullPath { get; }

    public void Write(string name, string content) => File.WriteAllText(Path.Combine(FullPath, name), content);

    public void Dispose()
    {
        try
        {
            Directory.Delete(FullPath, recursive: true);
        }
        catch (IOException)
        {
            // Thư mục tạm: xóa không được thì để hệ điều hành dọn.
        }
    }
}

/// <summary>
/// Thư mục cấu hình có appsettings.json nhưng mở file thì lỗi (giả lập tài khoản chạy chương trình không được đọc, file đang
/// bị khóa). PhysicalPath null để bộ đọc cấu hình mở file qua <see cref="IFileInfo.CreateReadStream"/>.
/// </summary>
internal sealed class UnreadableFileProvider(Exception error) : IFileProvider
{
    public IFileInfo GetFileInfo(string subpath) => new UnreadableFile(Path.GetFileName(subpath), error);

    public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

    private sealed class UnreadableFile(string name, Exception error) : IFileInfo
    {
        public bool Exists => true;

        public long Length => 2;

        public string? PhysicalPath => null;

        public string Name => name;

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public bool IsDirectory => false;

        public Stream CreateReadStream() => throw error;
    }
}

/// <summary>
/// Test cần hệ điều hành thật sự chặn đọc file không có quyền (mode 000): bỏ qua trên Windows và khi chạy bằng root (root đọc
/// được mọi file); chạy trên máy CI Linux (tài khoản thường).
/// </summary>
internal sealed class UnreadableFileFactAttribute : FactAttribute
{
    public UnreadableFileFactAttribute()
    {
        if (!FileModeBlocksReading())
        {
            Skip = "Máy này (Windows, hoặc tài khoản root) không chặn đọc file mode 000.";
        }
    }

    private static bool FileModeBlocksReading()
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        var path = Path.Combine(Path.GetTempPath(), $"bthdop-diemchi-quyen-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{}");
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
            using var stream = File.OpenRead(path);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        finally
        {
            File.Delete(path);
        }
    }
}

/// <summary>SDK SecuGen giả lập trong cấu hình.</summary>
internal static class FakeSdk
{
    /// <summary>Đường dẫn sgfplib.dll đúng quy tắc D5 (ổ đĩa, đường dẫn đầy đủ) nhưng không có file thật trên máy nào.</summary>
    public const string LibraryPath = @"C:\gia-lap\khong-co-sdk\sgfplib.dll";
}

/// <summary>Đường dẫn trong kho mã (tìm từ thư mục chạy test đi lên).</summary>
internal static class RepoPaths
{
    public static string HelperProject { get; } = FindHelperProject();

    private static string FindHelperProject()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "KioskFingerprint.Helper");
            if (File.Exists(Path.Combine(candidate, "KioskFingerprint.Helper.csproj")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Không tìm thấy thư mục src/KioskFingerprint.Helper.");
    }
}
