using System.Net;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>Hình đại diện vẽ sẵn (quyết định 157) qua API, với SQL Server thật.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AvatarsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/avatars";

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

    private async Task<string> TokenAsync(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    [Fact]
    public async Task EachPersonChoosesTheirOwn_OtherStaffSeeIt_OutsidersDoNot()
    {
        var nurse = await TokenAsync("dieuduong.demo");
        var doctor = await TokenAsync("bacsi.demo");
        var unit = await TokenAsync("donvi.demo");
        var me = (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", nurse)).Body.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/mine", nurse, new { avatar = "nu-02" })).Status);
        var (status, list) = await _client.SendJsonAsync(HttpMethod.Get, Base, doctor);
        Assert.Equal(HttpStatusCode.OK, status);
        var only = Assert.Single(list.EnumerateObject());
        Assert.Equal((me.ToString(), "nu-02"), (only.Name, only.Value.GetString()));

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/mine", nurse, new { avatar = "anh.jpg" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, Base, unit)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/mine", unit, new { avatar = "nam-01" })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Base)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/mine", nurse, new { avatar = (string?)null })).Status);
        Assert.Empty((await _client.SendJsonAsync(HttpMethod.Get, Base, doctor)).Body.EnumerateObject());
    }
}
