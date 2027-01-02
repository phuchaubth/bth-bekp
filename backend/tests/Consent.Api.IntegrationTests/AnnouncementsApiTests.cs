using System.Net;
using Consent.Api.Infrastructure;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>Thông báo toàn hệ thống (quyết định 144) qua API, với SQL Server thật. Dữ liệu giả lập.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AnnouncementsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    /// <summary>Hình giả lập (PNG vẽ bằng máy).</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAIAAAAlC+aJAAABq0lEQVR4nO1aQRLCMAhUx3949gX+/+gLPPuSeogzZhJCIJAAtXt1ZHdDk9LAedu2U2RcrAVIcVWP+LzdkV8f75cu3VnlEcJFt6BiRmRgTHcNiZNBA1rSc4zZYBvoSsd1CP9eg2egRT+2eCrRGAZAPvlGFIYlGZgkXYWib6AOrX6WS7g6BrgRiacTEoTLiJUSK9ceocAXhVELLVA/QNQ0UPheph6kQ5IAG7BVD5K2PAAGPKgHqUEPnT1gqJ4ooDQwo0pTRC0Py4D58icw3gPOlz+hENnMgJPlT0DEhP+o/xnIU+Nq+RNySbnUHWUgKPr3QjOOJlZM0jHqfAMkgNsg/CN0GLDGYcAahwFrHAas8TXQqvVcASwXwmegX8yxSiP53SgX4TPwM+B8G7Tq5R1loICrJFAvd91+yuQoRPIaHCbgNTicJ6GW19nE5knoCgAM0Lsjs0HpVMAZ8OCB2GehXu4u9kDvEjFeZMs8sIh4DY4FHjQb3eCfp3rQHzVoxaWEZmHisIecY2rYfxp4wlmJ9MYjZ3QdA1g09Jcj8NhlgaiDryBCjh4bIvxH/Qc4GQtKXacLhQAAAABJRU5ErkJggg==";

    private readonly DatabaseApiFactory _factory = new(sql);
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<HttpResponseMessage> GetImageAsync(string id, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/announcements/images/{id}");
        if (token is not null)
        {
            request.Headers.Authorization = new("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task AdminPublishes_StaffReadOnce_OutsidersCannot()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var doctor = (await _client.LoginAsync("bacsi.demo", TestSettings.DemoPassword)).AccessToken!;
        var unit = (await _client.LoginAsync("donvi.demo", TestSettings.DemoPassword)).AccessToken!;

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/announcements/images", nurse, new { image = Png })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", null)).Status);
        var (unitStatus, unitBody) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", unit);
        Assert.Equal(HttpStatusCode.Forbidden, unitStatus);
        Assert.Equal(SampleUnitAccessMiddleware.ErrorCode, unitBody.GetProperty("code").GetString());

        var (_, uploaded) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/announcements/images", admin, new { image = Png });
        var (_, unusedImage) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/announcements/images", admin, new { image = Png });
        var imageId = uploaded.GetProperty("id").GetString()!;
        var unusedId = unusedImage.GetProperty("id").GetString()!;
        object Body(string text, bool withSecond, bool showAgain = false) => new
        {
            kind = "General",
            title = "Thông báo thử (giả lập)",
            icon = "🐻",
            theme = "pink",
            startsAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            endsAtUtc = DateTimeOffset.UtcNow.AddDays(1),
            showAgain,
            blocks = new object[]
            {
                new { type = "Heading", align = "Center", runs = new[] { new { text, bold = true, color = "Pink", size = "Large" } } },
                new { type = "Image", imageId, width = "Medium" },
            }.Concat(withSecond ? [new { type = "Image", imageId = unusedId, width = "Small" }] : []).ToArray(),
        };
        var (createdStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/announcements", admin, Body("Xin chào 🐻", withSecond: true));
        Assert.True(createdStatus == HttpStatusCode.OK, created.ToString());
        var id = created.GetProperty("id").GetString()!;

        // Bản nháp: chưa ai thấy, chưa xem được hình.
        Assert.Equal(0, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", nurse)).Body.GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await GetImageAsync(imageId, nurse)).StatusCode);

        var (_, published) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/announcements/{id}/publish", admin);
        Assert.Equal("Showing", published.GetProperty("status").GetString());
        var seen = (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", nurse)).Body[0];
        var run = seen.GetProperty("blocks")[0].GetProperty("runs")[0];
        Assert.Equal(("Xin chào 🐻", "Pink", "Large"), (run.GetProperty("text").GetString(), run.GetProperty("color").GetString(), run.GetProperty("size").GetString()));
        using (var image = await GetImageAsync(imageId, nurse))
        {
            Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Convert.FromBase64String(Png), await image.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetImageAsync(imageId, null)).StatusCode);

        // Bấm "Đã hiểu" ở nhiều thẻ cùng lúc: không lỗi, chỉ ghi một lần; người khác vẫn thấy.
        var reads = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/announcements/{id}/read", nurse)));
        Assert.All(reads, r => Assert.True((int)r.Status is 200 or 204, r.Body.ToString()));
        Assert.Equal(0, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", nurse)).Body.GetArrayLength());
        Assert.Equal(1, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", doctor)).Body.GetArrayLength());
        Assert.Equal(1, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements", admin)).Body[0].GetProperty("readCount").GetInt32());

        // Sửa, hiện lại cho mọi người; hình bỏ ra thì bị xóa.
        await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/announcements/{id}", admin, Body("Nội dung mới", withSecond: false, showAgain: true));
        Assert.Equal(1, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", nurse)).Body.GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await GetImageAsync(unusedId, admin)).StatusCode);

        await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/announcements/{id}/stop", admin);
        Assert.Equal(0, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/announcements/active", doctor)).Body.GetArrayLength());

        // Bản nháp chưa đăng thì xóa được (cùng hình của nó).
        var (_, draftImage) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/announcements/images", admin, new { image = Png });
        var draftImageId = draftImage.GetProperty("id").GetString()!;
        var (_, draft) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/announcements", admin, new
        {
            kind = "Update",
            title = "Nháp (giả lập)",
            theme = "blue",
            startsAtUtc = DateTimeOffset.UtcNow,
            endsAtUtc = DateTimeOffset.UtcNow.AddDays(1),
            releaseThrough = 144,
            blocks = new[] { new { type = "Image", imageId = draftImageId } },
        });
        var (deleted, _) = await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/announcements/{draft.GetProperty("id").GetString()}", admin);
        Assert.True((int)deleted is 200 or 204);
        Assert.Equal(HttpStatusCode.NotFound, (await GetImageAsync(draftImageId, admin)).StatusCode);
    }
}
