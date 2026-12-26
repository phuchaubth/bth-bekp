using System.Diagnostics;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Tests.Support;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Máy đọc giả lập: ảnh vân tay tổng hợp (không lấy từ ngón tay người thật), lần nào cũng như nhau, máy chủ nhận được (1–95%
/// điểm ảnh tối); mỗi cách trả lời ra đúng lỗi.
/// </summary>
public sealed class SimulatedReaderTests
{
    [Fact]
    public void CreateImage_IsDeterministicSyntheticRidgesTheServerAccepts()
    {
        var first = SimulatedFingerprintReader.CreateImage();
        var second = SimulatedFingerprintReader.CreateImage();

        Assert.Equal(300 * 400, first.Length);
        Assert.Equal(first, second);
        Assert.InRange(PngFile.DarkRatio(first), 0.10, 0.60);
        // Góc ảnh là nền sáng (ngoài hình bầu dục), giữa ảnh có vân tối.
        Assert.True(first[0] > 200 && first[^1] > 200);
        Assert.Contains(first.AsSpan(150 * 300, 300).ToArray(), value => value < 80);
    }

    [Theory]
    [InlineData("Ok", null)]
    [InlineData("NoFinger", null)]
    [InlineData("PoorQuality", null)]
    [InlineData("FakeFinger", null)]
    [InlineData("Slow", null)]
    [InlineData("ReaderMissing", "reader_missing")]
    [InlineData("SdkMissing", "sdk_missing")]
    [InlineData("ReaderError", "reader_error")]
    public void Probe_FollowsBehavior(string behavior, string? problem)
    {
        var reader = new SimulatedFingerprintReader(Enum.Parse<SimulatedBehavior>(behavior));

        var probe = reader.Probe();

        Assert.Equal(problem, probe.Problem is { } value ? HelperEndpoints.ProblemCode(value) : null);
        Assert.Equal(problem is null, probe.Reader == new ReaderInfo("Máy đọc (giả lập)", 300, 400, 500));
    }

    [Theory]
    [InlineData("NoFinger", "no_finger")]
    [InlineData("PoorQuality", "poor_quality")]
    [InlineData("FakeFinger", "fake_finger")]
    [InlineData("ReaderMissing", "reader_missing")]
    [InlineData("SdkMissing", "sdk_missing")]
    [InlineData("ReaderError", "reader_error")]
    public void Capture_FailureBehavior_ReturnsErrorWithoutImage(string behavior, string code)
    {
        var outcome = new SimulatedFingerprintReader(Enum.Parse<SimulatedBehavior>(behavior)).Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Equal(code, HelperEndpoints.ErrorCode(outcome.Error!.Value));
        Assert.Null(outcome.Pixels);
    }

    [Fact]
    public void Capture_Ok_ReturnsSyntheticImage()
    {
        var outcome = new SimulatedFingerprintReader(SimulatedBehavior.Ok).Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Null(outcome.Error);
        Assert.Equal(SimulatedFingerprintReader.CreateImage(), outcome.Pixels);
        Assert.Equal((300, 400, 500, 80), (outcome.Width, outcome.Height, outcome.Dpi, outcome.Quality));
    }

    [Fact]
    public void Capture_SlowFingerAfterTimeout_IsNoFinger()
    {
        var reader = new SimulatedFingerprintReader(SimulatedBehavior.Slow, TimeSpan.FromSeconds(30));

        var outcome = reader.Capture(TimeSpan.FromMilliseconds(150), CancellationToken.None);

        Assert.Equal(CaptureError.NoFinger, outcome.Error);
    }

    [Fact]
    public void Capture_SlowFingerCancelled_StopsQuickly()
    {
        var reader = new SimulatedFingerprintReader(SimulatedBehavior.Slow, TimeSpan.FromSeconds(30));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var watch = Stopwatch.StartNew();

        var outcome = reader.Capture(TimeSpan.FromSeconds(15), cancel.Token);

        Assert.Equal(CaptureError.Cancelled, outcome.Error);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Dừng sau {watch.Elapsed}.");
    }

    [Fact]
    public void Capture_SlowFingerBeforeTimeout_ReturnsImage()
    {
        var reader = new SimulatedFingerprintReader(SimulatedBehavior.Slow, TimeSpan.FromMilliseconds(100));

        var outcome = reader.Capture(TimeSpan.FromSeconds(15), CancellationToken.None);

        Assert.Null(outcome.Error);
        Assert.NotNull(outcome.Pixels);
    }
}
