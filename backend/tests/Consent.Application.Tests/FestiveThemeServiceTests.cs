using Consent.Application.Settings;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Settings;

namespace Consent.Application.Tests;

public sealed class FestiveThemeServiceTests
{
    private readonly AppTestContext _context = new();

    private FestiveThemeService Service => _context.CreateFestiveThemeService();

    private async Task<FestiveThemeDto> On(int year, int month, int day, int hour = 12)
    {
        // Giờ bệnh viện (UTC+7).
        _context.Clock.UtcNow = new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        return await Service.GetCurrentAsync(CancellationToken.None);
    }

    private Task Save(DateOnly? founded = null, params UpdateFestiveOccasionRequest[] occasions) =>
        Service.UpdateAsync(new UpdateFestiveSettingsRequest(true, founded, occasions), CancellationToken.None);

    [Fact]
    public async Task IsOffByDefault_WithEveryOccasionReadyToUse()
    {
        Assert.Null((await On(2026, 12, 25)).Code);
        var settings = await Service.GetAsync(CancellationToken.None);
        Assert.False(settings.Enabled);
        Assert.Null(settings.UpdatedAtUtc);
        Assert.Equal(12, settings.Occasions.Count);
        Assert.All(settings.Occasions, o => Assert.True(o.Enabled));
        Assert.Null(settings.Occasions.Single(o => o.Code == FestiveCalendar.Founding).Date);
    }

    [Fact]
    public async Task ChangesByHospitalDate_AndReturnsToNormal()
    {
        await On(2026, 12, 1);
        await Save();

        Assert.Null((await On(2026, 12, 19, 23)).Code);
        Assert.Equal("giang-sinh", (await On(2026, 12, 20, 0)).Code);
        Assert.Equal("giang-sinh", (await On(2026, 12, 26, 23)).Code);
        Assert.Null((await On(2026, 12, 27, 0)).Code);
        // Khoảng ngày qua năm mới.
        Assert.Equal("tet-duong", (await On(2026, 12, 31)).Code);
        Assert.Equal("tet-duong", (await On(2027, 1, 2)).Code);
        // Tết Đinh Mùi: mùng 1 là 06/02/2027; Tết 2030 theo lịch Việt Nam là 02/02 (lịch Trung Quốc 03/02).
        Assert.Null((await On(2027, 1, 29)).Code);
        Assert.Equal("tet", (await On(2027, 1, 30)).Code);
        Assert.Equal("tet", (await On(2027, 2, 11)).Code);
        Assert.Equal(new DateOnly(2030, 2, 2), FestiveCalendar.DateIn("tet", 2030, null));
        Assert.Equal("trung-thu", (await On(2027, 9, 15)).Code);
        Assert.Equal("thay-thuoc", (await On(2027, 2, 27)).Code);
        Assert.Null((await On(2027, 11, 21)).Code);
        Assert.Equal("van-hoa", (await On(2027, 11, 24)).Code);
        Assert.Null((await On(2027, 11, 25)).Code);
        Assert.Null((await On(2060, 2, 2)).Code);
    }

    [Fact]
    public async Task Founding_CountsYears_AndComesFirst()
    {
        await On(2026, 12, 1);
        await Save(new DateOnly(1980, 2, 27));

        Assert.Equal(new FestiveThemeDto(FestiveCalendar.Founding, 47), await On(2027, 2, 27));
        await Save(new DateOnly(2000, 2, 29));
        Assert.Equal(new DateOnly(2027, 2, 28), FestiveCalendar.DateIn(FestiveCalendar.Founding, 2027, new DateOnly(2000, 2, 29)));
    }

    [Fact]
    public async Task OccasionsCanBeTurnedOffAndResized()
    {
        await On(2026, 12, 1);
        await Save(null, new UpdateFestiveOccasionRequest("giang-sinh", false, 5, 1), new UpdateFestiveOccasionRequest("tet-duong", true, 10, 0));

        Assert.Equal("tet-duong", (await On(2026, 12, 25)).Code);
        Assert.Null((await On(2027, 1, 2)).Code);
        var saved = (await Service.GetAsync(CancellationToken.None)).Occasions;
        Assert.False(saved.Single(o => o.Code == "giang-sinh").Enabled);
        Assert.True(saved.Single(o => o.Code == "tet").Enabled);
    }

    [Fact]
    public async Task RejectsUnknownOccasions_BadDays_AndFutureFounding()
    {
        await On(2026, 12, 1);
        UpdateFestiveSettingsRequest[] bad =
        [
            new(true, null, [new("la", true, 1, 1)]),
            new(true, null, [new("tet", true, 1, 1), new("tet", true, 2, 1)]),
            new(true, null, [new("tet", true, 31, 1)]),
            new(true, null, [new("tet", true, 1, null)]),
            new(true, null, [null!]),
            new(true, new DateOnly(2026, 12, 2), null),
        ];
        foreach (var request in bad)
        {
            Assert.True((await Service.UpdateAsync(request, CancellationToken.None)).IsFailure);
        }

        Assert.Null((await Service.GetAsync(CancellationToken.None)).UpdatedAtUtc);
        // Mọi dịp với số ngày lớn nhất vẫn vừa một giá trị cấu hình.
        var all = FestiveCalendar.Occasions.Select(o => new UpdateFestiveOccasionRequest(o.Code, true, 30, 30)).ToArray();
        Assert.True((await Service.UpdateAsync(new UpdateFestiveSettingsRequest(true, null, all), CancellationToken.None)).IsSuccess);
    }
}
