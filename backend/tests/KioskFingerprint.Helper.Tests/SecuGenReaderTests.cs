using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Readers.SecuGen;
using KioskFingerprint.Helper.Tests.Support;
using Microsoft.Extensions.Logging;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Phần đọc của máy đọc SecuGen chạy với SDK giả (không cần Windows, máy đọc hay file nào của SecuGen): liệt kê máy đọc chỉ để
/// biết mã loại máy, không thấy máy nào vẫn mở máy đọc (H-06); luôn đóng máy và hủy đối tượng SDK; vùng nhớ lấy ảnh bị xóa
/// trắng kể cả khi lỗi; nạp thư viện lỗi thì báo sdk_missing và thử lại lần sau.
/// </summary>
public sealed class SecuGenReaderTests
{
    private static readonly string Close = $"CloseDevice({FakeSecuGenApi.Handle})";

    private static readonly string Terminate = $"Terminate({FakeSecuGenApi.Handle})";

    [Fact]
    public void Probe_DeviceListed_IsReadyAndClosesReader()
    {
        var sdk = new FakeSecuGenApi();
        var reader = CreateReader(sdk, out _);

        var probe = reader.Probe();

        Assert.Equal(ReaderProbe.Ready(new ReaderInfo("SecuGen", 300, 400, 500)), probe);
        Assert.Equal(
            ["EnsureLoaded", "Create", "EnumerateDevice", $"Init({SecuGenCodes.DeviceAuto})", $"OpenDevice({SecuGenCodes.UsbAutoDetect})", "GetDeviceInfo", Close, Terminate],
            sdk.Calls);
    }

    [Fact]
    public void Probe_NoDeviceListed_StillOpensReaderWithAutoDetect()
    {
        var sdk = new FakeSecuGenApi { DeviceCount = 0, FirstDeviceName = null };
        var reader = CreateReader(sdk, out var logs);

        var first = reader.Probe();
        var second = reader.Probe();

        Assert.Equal(ReaderProbe.Ready(new ReaderInfo("SecuGen", 300, 400, 500)), first);
        Assert.Equal(first, second);
        Assert.Equal(2, sdk.Calls.Count(call => call == $"OpenDevice({SecuGenCodes.UsbAutoDetect})"));
        var entry = Assert.Single(logs.Entries, entry => entry.Message.Contains("không liệt kê được máy đọc nào", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, entry.Level);
    }

    [Fact]
    public void Probe_NoDeviceListedAndOpenFails_ReportsWhatOpenDeviceSays()
    {
        var sdk = new FakeSecuGenApi { DeviceCount = 0, FirstDeviceName = null, OpenCode = SecuGenCodes.ErrorDeviceNotFound };
        var reader = CreateReader(sdk, out _);

        Assert.Equal(ReaderProbe.Failed(ReaderProblem.ReaderMissing), reader.Probe());
        sdk.OpenCode = 53;
        Assert.Equal(ReaderProbe.Failed(ReaderProblem.ReaderError), reader.Probe());

        // Chưa mở được thì không đóng máy, nhưng luôn hủy đối tượng SDK.
        Assert.DoesNotContain(Close, sdk.Calls);
        Assert.Equal(2, sdk.Calls.Count(call => call == Terminate));
    }

    [Fact]
    public void Probe_EnumerationError_StillOpensReaderAndLogsOnce()
    {
        var sdk = new FakeSecuGenApi { EnumerateCode = 2 };
        var reader = CreateReader(sdk, out var logs);

        Assert.True(reader.Probe().Reader is not null);
        Assert.True(reader.Probe().Reader is not null);

        var entry = Assert.Single(logs.Entries, entry => entry.Message.Contains("khi liệt kê máy đọc", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("trả mã 2", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_DeviceType_IsLoggedOncePerChange()
    {
        var sdk = new FakeSecuGenApi { FirstDeviceName = 0x0A };
        var reader = CreateReader(sdk, out var logs);

        reader.Probe();
        reader.Probe();
        sdk.FirstDeviceName = 0x0B;
        reader.Probe();

        var entries = logs.Entries.Where(entry => entry.Message.Contains("mã loại", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, entries.Length);
        Assert.Contains("mã loại 10 (0x0A)", entries[0].Message, StringComparison.Ordinal);
        Assert.Contains("mã loại 11 (0x0B)", entries[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_OddImageSize_IsReaderErrorAndLoggedOnce()
    {
        var sdk = new FakeSecuGenApi { Width = 50 };
        var reader = CreateReader(sdk, out var logs);

        Assert.Equal(ReaderProbe.Failed(ReaderProblem.ReaderError), reader.Probe());
        Assert.Equal(ReaderProbe.Failed(ReaderProblem.ReaderError), reader.Probe());

        Assert.Single(logs.Entries, entry => entry.Message.Contains("kích thước ảnh lạ", StringComparison.Ordinal));
        Assert.Equal(2, sdk.Calls.Count(call => call == Close));
    }

    [Fact]
    public void Probe_LibraryMissing_IsSdkMissingAndRetriedNextTime()
    {
        var sdk = new FakeSecuGenApi();
        sdk.LoadErrors.Enqueue(new DllNotFoundException("Không thấy sgfplib.dll (giả lập)."));
        sdk.LoadErrors.Enqueue(new DllNotFoundException("Không thấy sgfplib.dll (giả lập)."));
        var reader = CreateReader(sdk, out var logs);

        Assert.Equal(ReaderProbe.Failed(ReaderProblem.SdkMissing), reader.Probe());
        Assert.Equal(CaptureError.SdkMissing, reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None).Error);
        Assert.DoesNotContain("Create", sdk.Calls);

        Assert.True(reader.Probe().Reader is not null);
        Assert.True(reader.Probe().Reader is not null);

        Assert.Single(logs.Entries, entry => entry.Message.Contains("không dùng được thư viện SecuGen", StringComparison.Ordinal));
        Assert.Single(logs.Entries, entry => entry.Message.Contains("đã nạp thư viện SecuGen", StringComparison.Ordinal));
    }

    [Fact]
    public void Capture_Success_ReturnsImageAndZeroesReaderBuffer()
    {
        var sdk = new FakeSecuGenApi();
        var allocator = new RecordingAllocator();
        var reader = CreateReader(sdk, out _, allocator);

        var outcome = reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Null(outcome.Error);
        Assert.Equal((300, 400, 500, 80), (outcome.Width, outcome.Height, outcome.Dpi, outcome.Quality));
        Assert.Equal(sdk.Image(), outcome.Pixels);
        // Vùng nhớ lấy ảnh (ảnh + phần canh tràn) đã xóa trắng; ảnh trả về là mảng riêng của bộ cấp, bên gọi xóa sau.
        Assert.Equal(2, allocator.Buffers.Count);
        Assert.Equal((300 * 400) + SecuGenFingerprintReader.CanarySize, allocator.Buffers[0].Length);
        Assert.True(RecordingAllocator.IsZero(allocator.Buffers[0]), "Vùng nhớ lấy ảnh của máy đọc chưa bị xóa trắng.");
        Assert.Same(allocator.Buffers[1], outcome.Pixels);
        Assert.Equal([Close, Terminate], sdk.Calls.TakeLast(2));
    }

    [Theory]
    [InlineData(SecuGenCodes.ErrorFakeFinger, "fake_finger")]
    [InlineData(SecuGenCodes.ErrorDeviceNotFound, "reader_missing")]
    public void Capture_SdkError_ZeroesReaderBufferAndClosesReader(uint code, string error)
    {
        var sdk = new FakeSecuGenApi();
        sdk.ImageCodes.Enqueue(code);
        var allocator = new RecordingAllocator();
        var reader = CreateReader(sdk, out _, allocator);

        var outcome = reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Equal(error, HelperEndpoints.ErrorCode(outcome.Error!.Value));
        Assert.Null(outcome.Pixels);
        Assert.True(RecordingAllocator.IsZero(Assert.Single(allocator.Buffers)), "Vùng nhớ lấy ảnh của máy đọc chưa bị xóa trắng.");
        Assert.Equal([Close, Terminate], sdk.Calls.TakeLast(2));
    }

    [Fact]
    public void Capture_SdkWritesPastImage_IsReaderErrorAndZeroesWholeBuffer()
    {
        var sdk = new FakeSecuGenApi { Overrun = 1 };
        var allocator = new RecordingAllocator();
        var reader = CreateReader(sdk, out _, allocator);

        var outcome = reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Equal(CaptureError.ReaderError, outcome.Error);
        Assert.True(RecordingAllocator.IsZero(Assert.Single(allocator.Buffers)), "Vùng nhớ lấy ảnh (cả phần canh tràn) chưa bị xóa trắng.");
    }

    [Fact]
    public void Capture_SdkFunctionMissing_IsSdkMissingAndZeroesBuffer()
    {
        var sdk = new FakeSecuGenApi { ImageException = new EntryPointNotFoundException("SGFPM_GetImageEx (giả lập)") };
        var allocator = new RecordingAllocator();
        var reader = CreateReader(sdk, out _, allocator);

        var outcome = reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Equal(CaptureError.SdkMissing, outcome.Error);
        Assert.True(RecordingAllocator.IsZero(Assert.Single(allocator.Buffers)), "Vùng nhớ lấy ảnh của máy đọc chưa bị xóa trắng.");
        Assert.Equal([Close, Terminate], sdk.Calls.TakeLast(2));
    }

    [Fact]
    public void Capture_FakeDetectionOff_NeverCallsSdkFunction()
    {
        var sdk = new FakeSecuGenApi();
        var reader = CreateReader(sdk, out _);

        Assert.Null(reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None).Error);

        Assert.DoesNotContain(sdk.Calls, call => call.StartsWith("SetFakeDetectionLevel", StringComparison.Ordinal));
    }

    [Fact]
    public void Capture_FakeDetectionOn_SetsLevelBeforeTakingImage()
    {
        var sdk = new FakeSecuGenApi { FakeDetectionCode = SecuGenCodes.ErrorNone };
        var reader = CreateReader(sdk, out _, fakeDetectionLevel: 5);

        Assert.Null(reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None).Error);

        var calls = sdk.Calls.ToList();
        Assert.InRange(calls.IndexOf("SetFakeDetectionLevel(5)"), 0, calls.IndexOf("GetImageEx") - 1);
    }

    [Fact]
    public void Capture_FakeDetectionMissingInSdk_CapturesAndLogsOnce()
    {
        var sdk = new FakeSecuGenApi { FakeDetectionCode = null };
        var reader = CreateReader(sdk, out var logs, fakeDetectionLevel: 3);

        Assert.Null(reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None).Error);
        Assert.Null(reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None).Error);

        var entry = Assert.Single(logs.Entries, entry => entry.Message.Contains(SecuGenCodes.SetFakeDetectionLevelEntryPoint, StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
    }

    [Fact]
    public void DllDirectoryList_AddsEachFolderOnceAndRetriesAfterFailure()
    {
        var list = new DllDirectoryList();
        var added = new List<string>();
        nint next = 41;

        nint Add(string folder)
        {
            added.Add(folder);
            return ++next;
        }

        Assert.Equal((nint)42, list.GetOrAdd(@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64", Add));
        Assert.Equal((nint)42, list.GetOrAdd(@"c:\program files\secugen\fdx sdk pro\BIN\X64", Add));
        Assert.Equal((nint)43, list.GetOrAdd(@"D:\SDK", Add));
        Assert.Equal([@"C:\Program Files\SecuGen\FDx SDK Pro\bin\x64", @"D:\SDK"], added);

        // AddDllDirectory lỗi (cookie 0): không ghi nhớ, lần sau thêm lại.
        var failing = new DllDirectoryList();
        var attempts = 0;
        nint AddOnSecondTry(string folder) => ++attempts == 1 ? 0 : 7;
        Assert.Equal((nint)0, failing.GetOrAdd(@"C:\SDK", AddOnSecondTry));
        Assert.Equal((nint)7, failing.GetOrAdd(@"C:\SDK", AddOnSecondTry));
        Assert.Equal((nint)7, failing.GetOrAdd(@"C:\SDK", AddOnSecondTry));
        Assert.Equal(2, attempts);
    }

    private static SecuGenFingerprintReader CreateReader(
        FakeSecuGenApi sdk,
        out LogCapture logs,
        RecordingAllocator? allocator = null,
        int fakeDetectionLevel = 0)
    {
        var capture = new LogCapture();
        logs = capture;
        var factory = LoggerFactory.Create(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        return new SecuGenFingerprintReader(
            sdk,
            FakeSdk.LibraryPath,
            qualityMinimum: 50,
            fakeDetectionLevel,
            new ManualTimeProvider(),
            allocator is null ? ImageBuffers.Pinned : allocator.Allocate,
            factory.CreateLogger<SecuGenFingerprintReader>());
    }
}
