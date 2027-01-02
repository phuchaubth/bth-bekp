using Consent.Application.Settings;
using Consent.Application.Tests.Fakes;

namespace Consent.Application.Tests;

public sealed class DictationSettingsServiceTests
{
    [Fact]
    public async Task Dictation_IsOffByDefault_TurnsOnAndOff_AndKeepsTheLastChange()
    {
        var context = new AppTestContext();
        var service = context.CreateDictationSettingsService();

        var initial = await service.GetAsync(CancellationToken.None);
        var offAgain = await service.UpdateAsync(new UpdateDictationSettingsRequest(false), CancellationToken.None);
        var on = await service.UpdateAsync(new UpdateDictationSettingsRequest(true), CancellationToken.None);
        var enabled = await service.IsEnabledAsync(CancellationToken.None);
        var off = await service.UpdateAsync(new UpdateDictationSettingsRequest(false), CancellationToken.None);

        Assert.False(initial.Enabled);
        Assert.Null(initial.UpdatedAtUtc);
        // Tắt khi chưa từng bật: không tạo dòng cấu hình.
        Assert.True(offAgain.IsSuccess);
        Assert.Null(offAgain.Value.UpdatedAtUtc);
        Assert.True(on.Value.Enabled);
        Assert.True(enabled);
        Assert.False(off.Value.Enabled);
        Assert.NotNull(off.Value.UpdatedAtUtc);
        Assert.False(await service.IsEnabledAsync(CancellationToken.None));
    }
}
