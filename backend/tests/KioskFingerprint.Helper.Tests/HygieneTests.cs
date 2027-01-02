using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Giữ gìn ảnh vân tay: ảnh thô, mảng trung gian của bộ ghi PNG và file PNG bị xóa trắng ngay sau khi dùng (cả khi lỗi), không
/// bao giờ vào nhật ký. Chương trình không tham chiếu mã nguồn phiếu đồng thuận, không có gói NuGet, cấu hình Development
/// không vào gói cài.
/// </summary>
public sealed partial class HygieneTests
{
    [Fact]
    public void Encode_Success_ZeroesRawPixels()
    {
        var pixels = SimulatedFingerprintReader.CreateImage();

        var result = CaptureCoordinator.Encode(CaptureOutcome.Captured(pixels, 300, 400, 500, 80), ImageBuffers.Pinned);

        Assert.Null(result.Error);
        Assert.True(result.HasImage);
        Assert.True(RecordingAllocator.IsZero(pixels), "Ảnh thô chưa bị xóa trắng.");
    }

    [Theory]
    [InlineData(299, 400)]
    [InlineData(300, 401)]
    [InlineData(0, 400)]
    [InlineData(300, -1)]
    public void Encode_SizeMismatch_IsReaderErrorAndStillZeroesPixels(int width, int height)
    {
        var pixels = SimulatedFingerprintReader.CreateImage();

        var result = CaptureCoordinator.Encode(CaptureOutcome.Captured(pixels, width, height, 500, 80), ImageBuffers.Pinned);

        Assert.Equal(CaptureError.ReaderError, result.Error);
        Assert.False(result.HasImage);
        Assert.True(RecordingAllocator.IsZero(pixels), "Ảnh thô chưa bị xóa trắng.");
    }

    [Fact]
    public void Encode_SideOverMaximum_IsReaderErrorAndStillZeroesPixels()
    {
        var pixels = new byte[GrayPng.MaxSide + 1];
        pixels.AsSpan().Fill(0x7F);

        var result = CaptureCoordinator.Encode(CaptureOutcome.Captured(pixels, GrayPng.MaxSide + 1, 1, 500, 80), ImageBuffers.Pinned);

        Assert.Equal(CaptureError.ReaderError, result.Error);
        Assert.True(RecordingAllocator.IsZero(pixels), "Ảnh thô chưa bị xóa trắng.");
    }

    [Fact]
    public void Encode_ZeroDpi_IsReaderError()
    {
        var result = CaptureCoordinator.Encode(CaptureOutcome.Captured(SimulatedFingerprintReader.CreateImage(), 300, 400, 0, 80), ImageBuffers.Pinned);

        Assert.Equal(CaptureError.ReaderError, result.Error);
    }

    [Fact]
    public void Encode_QualityIsClampedTo0To100()
    {
        var high = CaptureCoordinator.Encode(CaptureOutcome.Captured(SimulatedFingerprintReader.CreateImage(), 300, 400, 500, 250), ImageBuffers.Pinned);
        var low = CaptureCoordinator.Encode(CaptureOutcome.Captured(SimulatedFingerprintReader.CreateImage(), 300, 400, 500, -3), ImageBuffers.Pinned);

        Assert.Equal(100, high.Quality);
        Assert.Equal(0, low.Quality);
    }

    [Fact]
    public void Encode_FailedOutcome_CarriesNoPixelsAndNoImage()
    {
        foreach (var error in Enum.GetValues<CaptureError>())
        {
            var outcome = CaptureOutcome.Failed(error);

            var result = CaptureCoordinator.Encode(outcome, ImageBuffers.Pinned);

            Assert.Null(outcome.Pixels);
            Assert.Equal(error, result.Error);
            Assert.False(result.HasImage);
            Assert.Throws<InvalidOperationException>(result.TakeBase64);
        }
    }

    [Fact]
    public void TakeBase64_ReturnsBase64OnceAndZeroesPng()
    {
        var allocator = new RecordingAllocator();
        var result = CaptureCoordinator.Encode(CaptureOutcome.Captured(SimulatedFingerprintReader.CreateImage(), 300, 400, 500, 80), allocator.Allocate);
        var png = allocator.Buffers[^1];
        var expected = Convert.ToBase64String(png);

        var image = result.TakeBase64();

        Assert.Equal(expected, image);
        Assert.Equal(PngFile.Signature.ToArray(), Convert.FromBase64String(image)[..8]);
        Assert.True(RecordingAllocator.IsZero(png), "Mảng PNG chưa bị xóa trắng sau khi đổi sang Base64.");
        Assert.False(result.HasImage);
        Assert.Throws<InvalidOperationException>(result.TakeBase64);
    }

    [Fact]
    public async Task Capture_EveryImageBufferIsZeroedOnceTheAnswerIsWritten()
    {
        // Ảnh thô của máy đọc, mảng dòng ảnh, dữ liệu nén, file PNG: đều lấy từ một bộ cấp ghi lại từng mảng.
        var allocator = new RecordingAllocator();
        var reader = new ScriptedReader(image: allocator.SimulatedImage);
        await using var helper = await HelperHost.StartAsync(
            reader: reader,
            services: services => services.AddSingleton<ImageBufferAllocator>(allocator.Allocate));
        using var client = helper.CreateClient();

        using var response = await client.PostAsync("/v1/capture", HttpAssert.JsonBody());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var png = Convert.FromBase64String((await HttpAssert.JsonAsync(response)).GetProperty("image").GetString()!);
        Assert.Equal(PngFile.Signature.ToArray(), png[..8]);
        Assert.Equal(4, allocator.Buffers.Count);
        Assert.All(allocator.Buffers, buffer => Assert.True(RecordingAllocator.IsZero(buffer), $"Còn mảng {buffer.Length} byte chưa xóa trắng."));
    }

    [Fact]
    public async Task Logs_NeverContainTheImage()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient();
        using (var status = await client.GetAsync("/v1/status"))
        {
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        }

        string image;
        using (var capture = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            Assert.Equal(HttpStatusCode.OK, capture.StatusCode);
            image = (await HttpAssert.JsonAsync(capture)).GetProperty("image").GetString()!;
        }

        var entries = helper.Logs.Entries;
        Assert.Contains(entries, entry => entry.Message.Contains("đã lấy dấu (300 × 400, 500 dpi)", StringComparison.Ordinal));
        foreach (var entry in entries)
        {
            Assert.DoesNotContain("iVBORw0KGgo", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(image[..64], entry.Message, StringComparison.Ordinal);
            Assert.False(LongBase64().IsMatch(entry.Message), $"Nhật ký có chuỗi giống Base64: {entry.Message}");
        }
    }

    [Fact]
    public async Task CaptureResults_AreLoggedAtInformationSoTheyReachTheEventLog()
    {
        var reader = new ScriptedReader();
        await using var helper = await HelperHost.StartAsync(reader: reader);
        using var client = helper.CreateClient();

        // Lần lấy dấu đầu tiên bị giữ lại (CaptureStarted chỉ báo lần lấy dấu đầu tiên), nên lần thứ hai chắc chắn gặp máy
        // đọc đang bận.
        reader.HoldCaptures();
        var held = client.PostAsync("/v1/capture", HttpAssert.JsonBody());
        await reader.CaptureStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using (var busy = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            await HttpAssert.ErrorAsync(busy, HttpStatusCode.Conflict, "busy");
        }

        reader.ReleaseCaptures();
        using (var success = await held.WaitAsync(TimeSpan.FromSeconds(10)))
        {
            Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        }

        reader.Failure = CaptureError.NoFinger;
        using (var failure = await client.PostAsync("/v1/capture", HttpAssert.JsonBody()))
        {
            await HttpAssert.ErrorAsync(failure, HttpStatusCode.UnprocessableEntity, "no_finger");
        }

        var entries = helper.Logs.Entries;
        foreach (var text in (string[])["đã lấy dấu (300 × 400, 500 dpi)", "lấy dấu không được (no_finger)", "từ chối lấy dấu vì máy đọc đang bận (busy)"])
        {
            Assert.All(
                entries.Where(entry => entry.Message.Contains(text, StringComparison.Ordinal)),
                entry => Assert.Equal(LogLevel.Information, entry.Level));
            Assert.Contains(entries, entry => entry.Message.Contains(text, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void HelperProject_UsesOnlyTheSharedFrameworkAndNeverPublishesDevelopmentSettings()
    {
        var project = XDocument.Load(Path.Combine(RepoPaths.HelperProject, "KioskFingerprint.Helper.csproj"));
        var root = project.Root!;

        Assert.Equal("Microsoft.NET.Sdk", root.Attribute("Sdk")?.Value);
        Assert.Empty(root.Descendants("PackageReference"));
        Assert.Empty(root.Descendants("ProjectReference"));
        Assert.Equal(["Microsoft.AspNetCore.App"], root.Descendants("FrameworkReference").Select(item => item.Attribute("Include")?.Value));
        Assert.Equal("false", root.Descendants("UseAppHost").Single().Value);
        var settings = root.Descendants("None").ToDictionary(item => item.Attribute("Update")?.Value ?? string.Empty);
        Assert.Equal("PreserveNewest", settings["appsettings.json"].Attribute("CopyToPublishDirectory")?.Value);
        Assert.Equal("PreserveNewest", settings["appsettings.json"].Attribute("CopyToOutputDirectory")?.Value);
        Assert.Equal("Never", settings["appsettings.Development.json"].Attribute("CopyToPublishDirectory")?.Value);

        var references = typeof(KioskFingerprintHelperProgram).Assembly.GetReferencedAssemblies().Select(name => name.Name ?? string.Empty);
        Assert.All(references, name => Assert.True(
            name.StartsWith("System", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal),
            $"Tham chiếu ngoài thư viện có sẵn của .NET: {name}"));
        Assert.DoesNotContain(references, name => name.StartsWith("Consent", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SecuGenReader_WithoutSdkOnThisMachine_ReportsSdkMissing()
    {
        await using var helper = await HelperHost.StartAsync(
            new Dictionary<string, string?>
            {
                ["Reader:Kind"] = "SecuGen",
                ["SecuGen:LibraryPath"] = FakeSdk.LibraryPath,
            },
            environment: "Production");
        using var client = helper.CreateClient();

        using (var status = await client.GetAsync("/v1/status"))
        {
            var body = await HttpAssert.JsonAsync(status);
            Assert.False(body.GetProperty("ready").GetBoolean());
            Assert.Equal("sdk_missing", body.GetProperty("problem").GetString());
        }

        using var capture = await client.PostAsync("/v1/capture", HttpAssert.JsonBody());
        await HttpAssert.ErrorAsync(capture, HttpStatusCode.ServiceUnavailable, "sdk_missing");
    }

    [GeneratedRegex("[A-Za-z0-9+/]{64,}")]
    private static partial Regex LongBase64();
}
