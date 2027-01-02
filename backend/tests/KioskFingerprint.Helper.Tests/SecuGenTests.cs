using System.Reflection;
using System.Runtime.InteropServices;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Readers.SecuGen;
using KioskFingerprint.Helper.Tests.Support;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Phần gọi SecuGen: chỉ khai báo đúng các hàm được phép (không trích mẫu, không đối chiếu, không WSQ); đổi mã lỗi của SDK
/// sang mã của trang kiosk; vòng chờ ngón tay (chạy được trên Linux, không cần máy đọc).
/// </summary>
public sealed class SecuGenTests
{
    private static readonly string[] SecuGenAllowlist =
    [
        "SGFPM_Create",
        "SGFPM_Terminate",
        "SGFPM_EnumerateDevice",
        "SGFPM_Init",
        "SGFPM_OpenDevice",
        "SGFPM_CloseDevice",
        "SGFPM_GetDeviceInfo",
        "SGFPM_GetImageEx",
        "SGFPM_GetImageQuality",
    ];

    private static readonly string[] Kernel32Allowlist = ["SetDefaultDllDirectories", "AddDllDirectory", "LoadLibraryExW"];

    private static readonly string[] Forbidden =
        ["Template", "Match", "Wsq", "Minutia", "Minutiae", "Extract", "Identify", "Verify", "Enroll", "Compare", "Fir", "Ansi", "Iso"];

    [Fact]
    public void NativeCalls_AreExactlyTheAllowlist()
    {
        var imports = typeof(KioskFingerprintHelperProgram).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.Attributes.HasFlag(MethodAttributes.PinvokeImpl))
            .Select(method =>
            {
                var import = method.GetCustomAttribute<DllImportAttribute>()!;
                return $"{import.Value}!{import.EntryPoint ?? method.Name}";
            })
            .Order(StringComparer.Ordinal)
            .ToArray();

        var expected = SecuGenAllowlist.Select(name => $"sgfplib!{name}")
            .Concat(Kernel32Allowlist.Select(name => $"kernel32.dll!{name}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(expected, imports.Distinct());
    }

    [Fact]
    public void SecuGenDeclarations_AreOwnLibraryImportsOfAllowedFunctionsOnly()
    {
        var declared = typeof(SecuGenNative).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(method => method.GetCustomAttribute<LibraryImportAttribute>())
            .OfType<LibraryImportAttribute>()
            .ToArray();

        Assert.All(declared, import => Assert.Equal("sgfplib", import.LibraryName));
        Assert.Equal(SecuGenAllowlist.Order(StringComparer.Ordinal), declared.Select(import => import.EntryPoint!).Order(StringComparer.Ordinal));
        Assert.True(typeof(SecuGenNative).GetCustomAttribute<System.Runtime.Versioning.SupportedOSPlatformAttribute>()?.PlatformName == "windows");
    }

    [Fact]
    public void NoTemplateMatchingOrWsqFunctionNameAnywhere()
    {
        var assembly = typeof(KioskFingerprintHelperProgram).Assembly;
        var names = assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.Attributes.HasFlag(MethodAttributes.PinvokeImpl))
            .Select(method => method.GetCustomAttribute<DllImportAttribute>()!.EntryPoint ?? method.Name);
        // Tên hàm SDK nằm trong hằng chuỗi (hàm tìm lúc chạy) cũng phải trong danh sách được phép.
        var constants = assembly.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(value => value.StartsWith("SGFPM_", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal([SecuGenCodes.SetFakeDetectionLevelEntryPoint], constants.Except(SecuGenAllowlist));
        foreach (var name in names.Concat(constants))
        {
            Assert.DoesNotContain(Forbidden, word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [InlineData(SecuGenCodes.ErrorDeviceNotFound, "reader_missing")]
    [InlineData(SecuGenCodes.ErrorCreationFailed, "sdk_missing")]
    [InlineData(SecuGenCodes.ErrorDllLoadFailed, "sdk_missing")]
    [InlineData(SecuGenCodes.ErrorDriverDllLoadFailed, "sdk_missing")]
    [InlineData(SecuGenCodes.ErrorAlgorithmDllLoadFailed, "sdk_missing")]
    [InlineData(SecuGenCodes.ErrorSystemLoadFailed, "sdk_missing")]
    [InlineData(SecuGenCodes.ErrorDriverLoadFailed, "sdk_missing")]
    [InlineData(2u, "reader_error")]
    [InlineData(3u, "reader_error")]
    [InlineData(52u, "reader_error")]
    [InlineData(53u, "reader_error")]
    [InlineData(57u, "reader_error")]
    [InlineData(SecuGenCodes.HelperBufferOverrun, "reader_error")]
    public void ProblemFor_MapsSdkCodeToStatusProblem(uint code, string problem) =>
        Assert.Equal(problem, HelperEndpoints.ProblemCode(SecuGenCodes.ProblemFor(code)));

    [Theory]
    [InlineData(SecuGenCodes.ErrorFakeFinger, "fake_finger")]
    [InlineData(SecuGenCodes.ErrorDeviceNotFound, "reader_missing")]
    [InlineData(SecuGenCodes.ErrorDllLoadFailed, "sdk_missing")]
    [InlineData(53u, "reader_error")]
    [InlineData(SecuGenCodes.HelperBufferOverrun, "reader_error")]
    public void CaptureErrorFor_MapsSdkCodeToCaptureError(uint code, string error) =>
        Assert.Equal(error, HelperEndpoints.ErrorCode(SecuGenCodes.CaptureErrorFor(code)));

    [Theory]
    [InlineData(300u, 400u, 500u, true)]
    [InlineData(260u, 300u, 500u, true)]
    [InlineData(100u, 100u, 200u, true)]
    [InlineData(1000u, 1000u, 1200u, true)]
    [InlineData(99u, 400u, 500u, false)]
    [InlineData(300u, 1001u, 500u, false)]
    [InlineData(300u, 400u, 199u, false)]
    [InlineData(300u, 400u, 1201u, false)]
    [InlineData(0u, 0u, 0u, false)]
    [InlineData(uint.MaxValue, 400u, 500u, false)]
    public void IsPlausible_AcceptsOnlyImageSizesTheServerTakes(uint width, uint height, uint dpi, bool plausible) =>
        Assert.Equal(plausible, SecuGenCodes.IsPlausible(width, height, dpi));

    [Fact]
    public void ModelName_UnknownDevice_IsGenericSecuGen()
    {
        Assert.Equal("SecuGen", SecuGenCodes.ModelName(null));
        Assert.Equal("SecuGen", SecuGenCodes.ModelName(0x0A));
    }

    [Fact]
    public void Loop_GoodImageAtOnce_ReturnsQuality()
    {
        var time = new ManualTimeProvider();
        var waits = new List<uint>();

        var result = Run(time, milliseconds =>
        {
            waits.Add(milliseconds);
            return SecuGenCodes.ErrorNone;
        }, () => (SecuGenCodes.ErrorNone, 80u));

        Assert.Equal(new CaptureLoopResult(null, 80, 0), result);
        Assert.Equal([1000u], waits);
    }

    [Fact]
    public void Loop_NoFingerFor15Seconds_IsNoFingerAfterOneSecondSlices()
    {
        var time = new ManualTimeProvider();
        var waits = new List<uint>();

        var result = Run(time, milliseconds =>
        {
            waits.Add(milliseconds);
            time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            return SecuGenCodes.ErrorTimeout;
        });

        Assert.Equal(CaptureError.NoFinger, result.Error);
        Assert.Equal(Enumerable.Repeat(1000u, 15), waits);
    }

    [Fact]
    public void Loop_LastSliceIsShortened()
    {
        var time = new ManualTimeProvider();
        var waits = new List<uint>();

        var result = Run(time, milliseconds =>
        {
            waits.Add(milliseconds);
            time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            return SecuGenCodes.ErrorTimeout;
        }, timeout: TimeSpan.FromMilliseconds(1500));

        Assert.Equal(CaptureError.NoFinger, result.Error);
        Assert.Equal([1000u, 500u], waits);
    }

    [Fact]
    public void Loop_FingerButAlwaysPoorImage_IsPoorQualityAtDeadline()
    {
        var time = new ManualTimeProvider();
        var calls = 0;

        var result = Run(time, _ =>
        {
            calls++;
            time.Advance(TimeSpan.FromMilliseconds(300));
            return SecuGenCodes.ErrorNone;
        }, () => (SecuGenCodes.ErrorNone, 30u));

        Assert.Equal(CaptureError.PoorQuality, result.Error);
        Assert.Equal(50, calls);
    }

    [Fact]
    public void Loop_PoorThenGoodImage_ReturnsGoodImage()
    {
        var time = new ManualTimeProvider();
        var qualities = new Queue<uint>([30, 49, 50]);

        var result = Run(time, _ => SecuGenCodes.ErrorNone, () => (SecuGenCodes.ErrorNone, qualities.Dequeue()));

        Assert.Equal(new CaptureLoopResult(null, 50, 0), result);
        Assert.Empty(qualities);
    }

    [Fact]
    public void Loop_QualityOver100_IsClamped()
    {
        var result = Run(new ManualTimeProvider(), _ => SecuGenCodes.ErrorNone, () => (SecuGenCodes.ErrorNone, 150u));

        Assert.Equal(100u, result.Quality);
    }

    [Theory]
    [InlineData(SecuGenCodes.ErrorFakeFinger, "fake_finger")]
    [InlineData(SecuGenCodes.ErrorDeviceNotFound, "reader_missing")]
    [InlineData(53u, "reader_error")]
    [InlineData(SecuGenCodes.HelperBufferOverrun, "reader_error")]
    public void Loop_SdkError_StopsAtOnce(uint code, string error)
    {
        var calls = 0;

        var result = Run(new ManualTimeProvider(), _ =>
        {
            calls++;
            return code;
        });

        Assert.Equal(error, HelperEndpoints.ErrorCode(result.Error!.Value));
        Assert.Equal(code, result.SdkCode);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Loop_QualityCallFails_IsReaderError()
    {
        var result = Run(new ManualTimeProvider(), _ => SecuGenCodes.ErrorNone, () => (2u, 0u));

        Assert.Equal(new CaptureLoopResult(CaptureError.ReaderError, 0, 2), result);
    }

    [Fact]
    public void Loop_CancelledBeforeStart_NeverCallsReader()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var calls = 0;

        var result = Run(new ManualTimeProvider(), _ =>
        {
            calls++;
            return SecuGenCodes.ErrorNone;
        }, token: cancel.Token);

        Assert.Equal(CaptureError.Cancelled, result.Error);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Loop_CancelledWhileWaiting_StopsAfterCurrentSlice()
    {
        using var cancel = new CancellationTokenSource();
        var time = new ManualTimeProvider();
        var calls = 0;

        var result = Run(time, milliseconds =>
        {
            calls++;
            time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            if (calls == 3)
            {
                cancel.Cancel();
            }

            return SecuGenCodes.ErrorTimeout;
        }, token: cancel.Token);

        Assert.Equal(CaptureError.Cancelled, result.Error);
        Assert.Equal(3, calls);
    }

    private static CaptureLoopResult Run(
        ManualTimeProvider time,
        Func<uint, uint> getImage,
        Func<(uint Code, uint Quality)>? getQuality = null,
        CancellationToken token = default,
        TimeSpan? timeout = null)
    {
        var quality = getQuality ?? (() => (SecuGenCodes.ErrorNone, 80u));
        return SecuGenCaptureLoop.Run(
            timeout ?? TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(1),
            qualityMinimum: 50,
            time,
            token,
            milliseconds => getImage(milliseconds),
            (out uint value) =>
            {
                var (code, measured) = quality();
                value = measured;
                return code;
            });
    }
}
