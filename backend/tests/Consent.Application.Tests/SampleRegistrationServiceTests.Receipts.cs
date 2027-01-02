using Consent.Application.SampleRegistrations;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Domain.SampleRegistrations;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Quyết định 119: bệnh viện nhận mẫu theo phiếu (mẫu chưa có phiếu còn hạn không ghi nhận được), hủy nhận mẫu ghi nhầm, thu hồi
/// phiếu khi chưa nhận mẫu, hạn nhận mẫu có tham số, tra phiếu theo số, danh sách PDF. Giờ của test: phiếu lập 15:00 11/11/2026 (giờ
/// Việt Nam), hạn nhận mẫu mặc định 24 giờ. Dữ liệu giả lập.
/// </summary>
public sealed partial class SampleRegistrationServiceTests
{
    private const string Reason = "Ghi nhận nhầm phiếu";

    private void AsFullReceiver() =>
        SignIn(_receiver, Permissions.SamplesRead, Permissions.SamplesReceive, Permissions.SamplesManage);

    private async Task<SampleRegistrationDto> ReceiveAsync(Guid id)
    {
        AsReceiver();
        var result = await Service.ReceiveAsync(id, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private async Task SetValidHoursAsync(int hours)
    {
        AsManager();
        var result = await _ctx.CreateSampleSettingsService().UpdateAsync(new SaveSampleSettingsRequest(hours), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    [Fact]
    public async Task NewForm_WaitsForTheSample_UntilItsDeadline()
    {
        var created = await CreateAsync();

        Assert.Equal(SampleRegistrationStatus.Pending, created.Status);
        Assert.Equal(_ctx.Clock.UtcNow.AddHours(24), created.ReceiveDeadlineUtc);
        Assert.Null(created.ReceivedAtUtc);
        Assert.Null(created.ReceivedByName);
        Assert.True(created.SampleUnitIsActive);
        Assert.False(created.CanReceive);
        Assert.False(created.CanUndoReceive);

        var row = Assert.Single((await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None)).Value.Items);
        Assert.Equal(SampleRegistrationStatus.Pending, row.Status);
        Assert.Equal(created.ReceiveDeadlineUtc, row.ReceiveDeadlineUtc);
        Assert.Null(row.ReceivedAtUtc);
    }

    [Fact]
    public async Task Receiver_ReceivesAWaitingForm_ItIsRecordedAudited_AndLocked()
    {
        var created = await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromHours(2));
        AsReceiver();

        var before = await Service.GetAsync(created.Id, CancellationToken.None);
        Assert.True(before.Value.CanReceive);
        Assert.False(before.Value.CanEdit);
        Assert.False(before.Value.CanCancel);

        var received = await Service.ReceiveAsync(created.Id, CancellationToken.None);

        Assert.True(received.IsSuccess, received.Error?.Message);
        Assert.Equal(SampleRegistrationStatus.Received, received.Value.Status);
        Assert.Equal(_ctx.Clock.UtcNow, received.Value.ReceivedAtUtc);
        Assert.Equal("nhanmau.demo Demo", received.Value.ReceivedByName);
        Assert.False(received.Value.CanReceive);
        Assert.False(received.Value.CanUndoReceive);
        var stored = Assert.Single(_ctx.Store.SampleRegistrations);
        Assert.Equal(_receiver.Id, stored.ReceivedByUserId);
        Assert.Equal(created.UpdatedAtUtc, stored.UpdatedAtUtc);
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationReceived);
        Assert.Equal(created.Id.ToString(), audit.EntityId);
        Assert.Equal(_receiver.Id, audit.UserId);
        Assert.Contains("\"number\":\"CLS-2026-000001\"", audit.Details, StringComparison.Ordinal);

        var row = Assert.Single((await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None)).Value.Items);
        Assert.Equal(SampleRegistrationStatus.Received, row.Status);
        Assert.Equal("nhanmau.demo Demo", row.ReceivedByName);

        // Đã nhận mẫu: đơn vị không sửa, không thu hồi được; người quản lý cũng không thu hồi được (phải hủy nhận mẫu trước).
        AsUnit();
        var detail = await Service.GetAsync(created.Id, CancellationToken.None);
        Assert.False(detail.Value.CanEdit);
        Assert.False(detail.Value.CanCancel);
        Assert.Equal("samples.received", (await Service.UpdateAsync(created.Id, Request("Tên Khác (giả lập)"), CancellationToken.None)).Error!.Code);
        Assert.Equal(
            "samples.received",
            (await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None)).Error!.Code);
        AsManager();
        Assert.Equal(
            "samples.received",
            (await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None)).Error!.Code);
        Assert.Equal("Nguyễn Văn Mẫu (giả lập)", stored.FullName);
        Assert.False(stored.IsCancelled);
    }

    [Fact]
    public async Task OnlyTheReceivePermission_Receives_NotReadersManagersOrUnitAccounts()
    {
        var created = await CreateAsync();
        var theirs = await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));

        AsReader();
        Assert.Equal(ErrorType.Forbidden, (await Service.ReceiveAsync(created.Id, CancellationToken.None)).Error!.Type);
        AsManager();
        Assert.Equal(ErrorType.Forbidden, (await Service.ReceiveAsync(created.Id, CancellationToken.None)).Error!.Type);
        Assert.False((await Service.GetAsync(created.Id, CancellationToken.None)).Value.CanReceive);
        AsUnit();
        Assert.Equal(ErrorType.Forbidden, (await Service.ReceiveAsync(created.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Service.ReceiveAsync(theirs.Id, CancellationToken.None)).Error!.Type);
        var doctor = _ctx.AddUser("bacsi.nhanmau");
        SignIn(doctor, Permissions.ConsentsRead);
        Assert.Equal(ErrorType.Forbidden, (await Service.ReceiveAsync(created.Id, CancellationToken.None)).Error!.Type);

        Assert.All(_ctx.Store.SampleRegistrations, r => Assert.False(r.IsReceived));
        Assert.DoesNotContain(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationReceived);
        AsReceiver();
        Assert.Equal(ErrorType.NotFound, (await Service.ReceiveAsync(Guid.NewGuid(), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Receive_IsRefused_ForWithdrawnReceivedOrExpiredForms_SoASampleWithoutAValidFormIsBlocked()
    {
        var withdrawn = await CreateAsync();
        await Service.CancelAsync(withdrawn.Id, new CancelSampleRegistrationRequest("Không gửi mẫu nữa"), CancellationToken.None);
        var taken = await CreateAsync(request: Request("Lê Văn Đã Nhận (giả lập)", citizenId: null));
        var late = await CreateAsync(request: Request("Phạm Văn Trễ (giả lập)", citizenId: null));
        await ReceiveAsync(taken.Id);
        var second = _ctx.AddUser("nhanmau2.demo", SystemRoles.SampleReceiver);

        AsReceiver(second);
        var onWithdrawn = await Service.ReceiveAsync(withdrawn.Id, CancellationToken.None);
        var onTaken = await Service.ReceiveAsync(taken.Id, CancellationToken.None);
        _ctx.Clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));
        var onLate = await Service.ReceiveAsync(late.Id, CancellationToken.None);

        Assert.Equal((ErrorType.BusinessRule, "samples.cancelled"), (onWithdrawn.Error!.Type, onWithdrawn.Error.Code));
        Assert.Equal((ErrorType.BusinessRule, "samples.received"), (onTaken.Error!.Type, onTaken.Error.Code));
        Assert.Equal((ErrorType.BusinessRule, "samples.expired"), (onLate.Error!.Type, onLate.Error.Code));
        Assert.Contains("24 giờ kể từ lúc lập", onLate.Error.Message, StringComparison.Ordinal);
        Assert.Equal(_receiver.Id, _ctx.Store.SampleRegistrations.Single(r => r.Id == taken.Id).ReceivedByUserId);
        Assert.False(_ctx.Store.SampleRegistrations.Single(r => r.Id == withdrawn.Id).IsReceived);
        Assert.False(_ctx.Store.SampleRegistrations.Single(r => r.Id == late.Id).IsReceived);
        Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationReceived);
    }

    [Fact]
    public async Task Receive_IsAcceptedExactlyAtTheDeadline()
    {
        var created = await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromHours(24));

        var received = await ReceiveAsync(created.Id);

        Assert.Equal(SampleRegistrationStatus.Received, received.Status);
    }

    [Fact]
    public async Task ExpiredForm_IsShownExpired_CannotBeEdited_CanBeWithdrawn()
    {
        var created = await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));

        var detail = await Service.GetAsync(created.Id, CancellationToken.None);
        var edit = await Service.UpdateAsync(created.Id, Request("Tên Khác (giả lập)"), CancellationToken.None);

        Assert.Equal(SampleRegistrationStatus.Expired, detail.Value.Status);
        Assert.False(detail.Value.CanEdit);
        Assert.True(detail.Value.CanCancel);
        Assert.Equal((ErrorType.BusinessRule, "samples.expired"), (edit.Error!.Type, edit.Error.Code));
        Assert.Equal("Nguyễn Văn Mẫu (giả lập)", Assert.Single(_ctx.Store.SampleRegistrations).FullName);
        AsReceiver();
        Assert.False((await Service.GetAsync(created.Id, CancellationToken.None)).Value.CanReceive);

        AsUnit();
        Assert.Equal(
            "samples.rule",
            (await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest(" "), CancellationToken.None)).Error!.Code);
        var withdrawn = await Service.CancelAsync(created.Id, new CancelSampleRegistrationRequest("Quá hạn, lập phiếu mới"), CancellationToken.None);
        Assert.Equal(SampleRegistrationStatus.Cancelled, withdrawn.Value.Status);
        Assert.True(withdrawn.Value.IsCancelled);
    }

    [Fact]
    public async Task ValidHours_AreAParameter_ChangingItAppliesAtOnceToWaitingForms()
    {
        var created = await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromHours(30));
        AsReceiver();
        Assert.Equal(SampleRegistrationStatus.Expired, (await Service.GetAsync(created.Id, CancellationToken.None)).Value.Status);

        await SetValidHoursAsync(48);

        AsReceiver();
        var detail = await Service.GetAsync(created.Id, CancellationToken.None);
        Assert.Equal(SampleRegistrationStatus.Pending, detail.Value.Status);
        Assert.Equal(created.CreatedAtUtc.AddHours(48), detail.Value.ReceiveDeadlineUtc);
        Assert.True(detail.Value.CanReceive);
        Assert.Equal(48, (await Service.GetContextAsync(CancellationToken.None)).Value.ValidHours);
        Assert.True((await Service.ReceiveAsync(created.Id, CancellationToken.None)).IsSuccess);

        // Rút ngắn hạn: phiếu đã nhận mẫu không bị ảnh hưởng, phiếu đang chờ thì quá hạn ngay.
        var waiting = await CreateAsync(request: Request("Lê Văn Chờ (giả lập)", citizenId: null));
        _ctx.Clock.Advance(TimeSpan.FromHours(2));
        await SetValidHoursAsync(1);
        AsReceiver();
        Assert.Equal(SampleRegistrationStatus.Received, (await Service.GetAsync(created.Id, CancellationToken.None)).Value.Status);
        Assert.Equal(SampleRegistrationStatus.Expired, (await Service.GetAsync(waiting.Id, CancellationToken.None)).Value.Status);
        Assert.Equal("samples.expired", (await Service.ReceiveAsync(waiting.Id, CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task UndoReceive_IsForTheManager_NeedsAReason_IsAudited_AndTheFormWaitsAgain()
    {
        var created = await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromHours(1));
        var receivedAt = _ctx.Clock.UtcNow;
        await ReceiveAsync(created.Id);
        _ctx.Clock.Advance(TimeSpan.FromMinutes(10));
        var request = new UndoSampleReceiptRequest(Reason);

        Assert.Equal(ErrorType.Forbidden, (await Service.UndoReceiveAsync(created.Id, request, CancellationToken.None)).Error!.Type);
        AsReader();
        Assert.Equal(ErrorType.Forbidden, (await Service.UndoReceiveAsync(created.Id, request, CancellationToken.None)).Error!.Type);
        AsUnit();
        Assert.Equal(ErrorType.Forbidden, (await Service.UndoReceiveAsync(created.Id, request, CancellationToken.None)).Error!.Type);
        Assert.True(Assert.Single(_ctx.Store.SampleRegistrations).IsReceived);

        AsManager();
        Assert.True((await Service.GetAsync(created.Id, CancellationToken.None)).Value.CanUndoReceive);
        var noReason = await Service.UndoReceiveAsync(created.Id, new UndoSampleReceiptRequest(" "), CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, "samples.rule"), (noReason.Error!.Type, noReason.Error.Code));
        Assert.True(Assert.Single(_ctx.Store.SampleRegistrations).IsReceived);

        var undone = await Service.UndoReceiveAsync(created.Id, request, CancellationToken.None);

        Assert.True(undone.IsSuccess, undone.Error?.Message);
        Assert.Equal(SampleRegistrationStatus.Pending, undone.Value.Status);
        Assert.Null(undone.Value.ReceivedAtUtc);
        Assert.Null(undone.Value.ReceivedByName);
        Assert.False(undone.Value.CanUndoReceive);
        Assert.True(undone.Value.CanCancel);
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationReceiptUndone);
        Assert.Equal(created.Id.ToString(), audit.EntityId);
        Assert.Contains("\"number\":\"CLS-2026-000001\"", audit.Details, StringComparison.Ordinal);
        Assert.Contains($"\"reason\":\"{Reason}\"", AuditText(audit), StringComparison.Ordinal);
        Assert.Contains("nhanmau.demo Demo", AuditText(audit), StringComparison.Ordinal);
        Assert.Contains(receivedAt.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), audit.Details, StringComparison.Ordinal);

        var again = await Service.UndoReceiveAsync(created.Id, request, CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, "samples.not_received"), (again.Error!.Type, again.Error.Code));

        // Phiếu trở lại chờ nhận mẫu: đơn vị sửa được, người nhận mẫu nhận lại được.
        AsUnit();
        Assert.True((await Service.UpdateAsync(created.Id, Request("Nguyễn Văn Sửa (giả lập)"), CancellationToken.None)).IsSuccess);
        Assert.Equal(SampleRegistrationStatus.Received, (await ReceiveAsync(created.Id)).Status);
    }

    [Fact]
    public async Task UndoReceive_AfterTheDeadline_LeavesTheFormExpired()
    {
        var created = await CreateAsync();
        await ReceiveAsync(created.Id);
        _ctx.Clock.Advance(TimeSpan.FromHours(25));
        AsManager();

        var undone = await Service.UndoReceiveAsync(created.Id, new UndoSampleReceiptRequest(Reason), CancellationToken.None);

        Assert.Equal(SampleRegistrationStatus.Expired, undone.Value.Status);
        AsReceiver();
        Assert.Equal("samples.expired", (await Service.ReceiveAsync(created.Id, CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task Search_ByStatus_SeparatesWaitingExpiredReceivedAndWithdrawnForms()
    {
        var expired = await CreateAsync(request: Request("Phiếu Quá Hạn (giả lập)", citizenId: null));
        var receivedOld = await CreateAsync(request: Request("Phiếu Đã Nhận (giả lập)", citizenId: null));
        await ReceiveAsync(receivedOld.Id);
        _ctx.Clock.Advance(TimeSpan.FromHours(25));
        var waiting = await CreateAsync(request: Request("Phiếu Đang Chờ (giả lập)", citizenId: null));
        var withdrawn = await CreateAsync(request: Request("Phiếu Thu Hồi (giả lập)", citizenId: null));
        await Service.CancelAsync(withdrawn.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None);
        AsReceiver();

        async Task<List<Guid>> IdsAsync(SampleRegistrationState? state) =>
            [.. (await Service.SearchAsync(new SampleRegistrationQuery(State: state), CancellationToken.None)).Value.Items.Select(i => i.Id).Order()];

        Assert.Equal([waiting.Id], await IdsAsync(SampleRegistrationState.Pending));
        Assert.Equal(_ctx.Clock.UtcNow.AddHours(-24), _ctx.Store.LastSampleSearch!.ExpiredBeforeUtc);
        Assert.Equal([expired.Id], await IdsAsync(SampleRegistrationState.Expired));
        Assert.Equal([receivedOld.Id], await IdsAsync(SampleRegistrationState.Received));
        Assert.Equal([withdrawn.Id], await IdsAsync(SampleRegistrationState.Cancelled));
        Assert.Equal(new[] { expired.Id, receivedOld.Id, waiting.Id }.Order(), await IdsAsync(SampleRegistrationState.Active));
        Assert.Equal(4, (await IdsAsync(null)).Count);

        var rows = (await Service.SearchAsync(new SampleRegistrationQuery(), CancellationToken.None)).Value.Items.ToDictionary(i => i.Id, i => i.Status);
        Assert.Equal(SampleRegistrationStatus.Expired, rows[expired.Id]);
        Assert.Equal(SampleRegistrationStatus.Received, rows[receivedOld.Id]);
        Assert.Equal(SampleRegistrationStatus.Pending, rows[waiting.Id]);
        Assert.Equal(SampleRegistrationStatus.Cancelled, rows[withdrawn.Id]);
    }

    [Theory]
    [InlineData("CLS-2026-000001")]
    [InlineData("  cls-2026-000001 ")]
    [InlineData("1")]
    [InlineData("000001")]
    public async Task ByNumber_FindsTheForm_ByFullNumberOrBareSequence_AndIsAudited(string typed)
    {
        var created = await CreateAsync();
        await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        AsReceiver();

        var found = await Service.GetByNumberAsync(typed, CancellationToken.None);

        Assert.True(found.IsSuccess, found.Error?.Message);
        Assert.Equal(created.Id, found.Value.Id);
        Assert.Equal("001085000123", found.Value.CitizenId);
        Assert.True(found.Value.CanReceive);
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationViewed);
        Assert.Equal(created.Id.ToString(), audit.EntityId);
    }

    [Fact]
    public async Task ByNumber_UnknownEmptyOrAmbiguous_IsRefused_AndASampleWithoutAFormFindsNothing()
    {
        await CreateAsync();
        AsReceiver();

        var unknown = await Service.GetByNumberAsync("CLS-2026-000099", CancellationToken.None);
        var unknownSequence = await Service.GetByNumberAsync("99", CancellationToken.None);
        var empty = await Service.GetByNumberAsync("  ", CancellationToken.None);
        var overlong = await Service.GetByNumberAsync(new string('9', 31), CancellationToken.None);

        Assert.Equal((ErrorType.NotFound, "samples.not_found"), (unknown.Error!.Type, unknown.Error.Code));
        Assert.Contains("CLS-2026-000099", unknown.Error.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorType.NotFound, unknownSequence.Error!.Type);
        Assert.Contains("number", empty.Error!.FieldErrors!.Keys);
        Assert.Contains("number", overlong.Error!.FieldErrors!.Keys);
        Assert.DoesNotContain(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationViewed);

        // Hai phiếu trùng số thứ tự (khác năm): phải nhập đủ số phiếu.
        _ctx.Store.SampleRegistrations.Add(SampleRegistration.Create(
            "CLS-2025-000001",
            _otherUnit.Id,
            new SampleRegistrationDetails("Người bệnh năm trước (giả lập)", Gender.Female, new DateOnly(1990, 1, 1), "Kinh", "Không", null, null,
                null, null, "Địa chỉ (giả lập)", null, "0900000000"),
            _otherUnitUser.Id,
            "donvi2.demo Demo",
            _ctx.Clock.UtcNow,
            new DateOnly(2026, 11, 11)));
        var ambiguous = await Service.GetByNumberAsync("1", CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, "samples.number_ambiguous"), (ambiguous.Error!.Type, ambiguous.Error.Code));
        Assert.True((await Service.GetByNumberAsync("CLS-2025-000001", CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task ByNumber_UnitAccount_FindsOnlyItsOwnForms_AndDoesNotLearnAboutOthers()
    {
        var mine = await CreateAsync();
        var theirs = await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        _ctx.Store.SampleRegistrations.Add(SampleRegistration.Create(
            "CLS-2025-000001",
            _otherUnit.Id,
            new SampleRegistrationDetails("Người bệnh năm trước (giả lập)", Gender.Female, new DateOnly(1990, 1, 1), "Kinh", "Không", null, null,
                null, null, "Địa chỉ (giả lập)", null, "0900000000"),
            _otherUnitUser.Id,
            "donvi2.demo Demo",
            _ctx.Clock.UtcNow,
            new DateOnly(2026, 11, 11)));
        AsUnit();

        // Số thứ tự 1 có ở cả hai đơn vị: tài khoản đơn vị chỉ thấy phiếu của mình, không bị báo trùng.
        Assert.Equal(mine.Id, (await Service.GetByNumberAsync("1", CancellationToken.None)).Value.Id);
        Assert.Equal(mine.Id, (await Service.GetByNumberAsync(mine.Number, CancellationToken.None)).Value.Id);
        Assert.Equal(ErrorType.NotFound, (await Service.GetByNumberAsync(theirs.Number, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Service.GetByNumberAsync("2", CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Service.GetByNumberAsync("CLS-2025-000001", CancellationToken.None)).Error!.Type);

        var withoutUnit = _ctx.AddUser("donvi.chua.gan2", SystemRoles.SampleUnit);
        AsUnit(withoutUnit);
        Assert.Equal("samples.no_unit", (await Service.GetByNumberAsync(mine.Number, CancellationToken.None)).Error!.Code);
        var doctor = _ctx.AddUser("bacsi.tra");
        SignIn(doctor, Permissions.ConsentsRead);
        Assert.Equal(ErrorType.Forbidden, (await Service.GetByNumberAsync(mine.Number, CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task StoppedUnit_ItsWaitingFormsCanStillBeReceived_TheDetailSaysTheUnitIsStopped()
    {
        var created = await CreateAsync();
        _unit.Update(_unit.Code, _unit.Name, null, isActive: false, _ctx.Clock.UtcNow);
        AsReceiver();

        var detail = await Service.GetByNumberAsync(created.Number, CancellationToken.None);
        var received = await Service.ReceiveAsync(created.Id, CancellationToken.None);

        Assert.False(detail.Value.SampleUnitIsActive);
        Assert.True(detail.Value.CanReceive);
        Assert.True(received.IsSuccess, received.Error?.Message);
    }

    [Fact]
    public async Task Settings_DefaultTo24Hours_HospitalReadsThem_OnlyTheManagerChangesThem_Audited()
    {
        var settings = _ctx.CreateSampleSettingsService();
        AsReader();
        var initial = await settings.GetAsync(CancellationToken.None);
        Assert.Equal(
            (24, 1, 720, 24),
            (initial.Value.ValidHours, initial.Value.MinValidHours, initial.Value.MaxValidHours, initial.Value.DefaultValidHours));
        Assert.Null(initial.Value.UpdatedAtUtc);
        Assert.Null(initial.Value.UpdatedBy);
        AsReceiver();
        Assert.True((await settings.GetAsync(CancellationToken.None)).IsSuccess);

        Assert.Equal(ErrorType.Forbidden, (await settings.UpdateAsync(new SaveSampleSettingsRequest(48), CancellationToken.None)).Error!.Type);
        AsReader();
        Assert.Equal(ErrorType.Forbidden, (await settings.UpdateAsync(new SaveSampleSettingsRequest(48), CancellationToken.None)).Error!.Type);
        AsUnit();
        Assert.Equal(ErrorType.Forbidden, (await settings.GetAsync(CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await settings.UpdateAsync(new SaveSampleSettingsRequest(48), CancellationToken.None)).Error!.Type);
        Assert.DoesNotContain(_ctx.Store.SystemSettings, s => s.Key.StartsWith(SettingKeys.SamplesPrefix, StringComparison.Ordinal));

        AsManager();
        foreach (var invalid in new int?[] { null, 0, -5, 721 })
        {
            var refused = await settings.UpdateAsync(new SaveSampleSettingsRequest(invalid), CancellationToken.None);
            Assert.Contains("validHours", refused.Error!.FieldErrors!.Keys);
        }

        // Lưu đúng giá trị mặc định khi chưa đặt: không có gì đổi, không ghi nhật ký.
        Assert.True((await settings.UpdateAsync(new SaveSampleSettingsRequest(24), CancellationToken.None)).IsSuccess);
        Assert.DoesNotContain(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleSettingsUpdated);

        _ctx.Clock.Advance(TimeSpan.FromMinutes(3));
        var saved = await settings.UpdateAsync(new SaveSampleSettingsRequest(48), CancellationToken.None);

        Assert.True(saved.IsSuccess, saved.Error?.Message);
        Assert.Equal(48, saved.Value.ValidHours);
        Assert.Equal(_ctx.Clock.UtcNow, saved.Value.UpdatedAtUtc);
        Assert.Equal("nhanmau.demo Demo (nhanmau.demo)", saved.Value.UpdatedBy);
        Assert.Equal("48", _ctx.Store.SystemSettings.Single(s => s.Key == "Samples.ValidHours").Value);
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleSettingsUpdated);
        Assert.Equal("{\"validHours\":[24,48]}", audit.Details);
        Assert.Equal(_receiver.Id, audit.UserId);

        Assert.True((await settings.UpdateAsync(new SaveSampleSettingsRequest(48), CancellationToken.None)).IsSuccess);
        Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleSettingsUpdated);
        Assert.Equal(48, (await settings.CurrentAsync(CancellationToken.None)).ValidHours);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("721")]
    [InlineData("-24")]
    [InlineData("+48")]
    [InlineData("4 8")]
    [InlineData("48.5")]
    public void Settings_AStoredValueThatIsNotAValidNumberOfHours_FallsBackToTheDefault(string stored)
    {
        var read = SampleSettings.Read([SystemSetting.Create(SampleSettings.ValidHoursKey, stored, _ctx.Clock.UtcNow)]);

        Assert.Equal(24, read.ValidHours);
    }

    [Fact]
    public void Settings_ReadTheStoredHours_OrTheDefaultWhenNotSet()
    {
        Assert.Equal(24, SampleSettings.Default.ValidHours);
        Assert.Equal(24, SampleSettings.Read([]).ValidHours);
        Assert.Equal(72, SampleSettings.Read([SystemSetting.Create(SampleSettings.ValidHoursKey, "72", _ctx.Clock.UtcNow)]).ValidHours);
        Assert.Equal(1, SampleSettings.Read([SystemSetting.Create(SampleSettings.ValidHoursKey, "1", _ctx.Clock.UtcNow)]).ValidHours);
        Assert.Equal(720, SampleSettings.Read([SystemSetting.Create(SampleSettings.ValidHoursKey, "720", _ctx.Clock.UtcNow)]).ValidHours);
        // Dòng người sửa cuối không bị đọc nhầm thành hạn nhận mẫu.
        Assert.Equal(24, SampleSettings.Read([SystemSetting.Create(SampleSettings.UpdatedByKey, "48", _ctx.Clock.UtcNow)]).ValidHours);
    }

    [Fact]
    public async Task Export_ShowsTheStatus_Deadline_AndWhoReceived()
    {
        var received = await CreateAsync(request: Request("Phiếu Đã Nhận (giả lập)", citizenId: null));
        await CreateAsync(request: Request("Phiếu Quá Hạn (giả lập)", citizenId: null));
        _ctx.Clock.Advance(TimeSpan.FromHours(1));
        await ReceiveAsync(received.Id);
        _ctx.Clock.Advance(TimeSpan.FromHours(24));
        await CreateAsync(request: Request("Phiếu Đang Chờ (giả lập)", citizenId: null));
        var withdrawn = await CreateAsync(request: Request("Phiếu Thu Hồi (giả lập)", citizenId: null));
        await Service.CancelAsync(withdrawn.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None);
        AsReceiver();

        var result = await Service.ExportAsync(new SampleRegistrationQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var writer = _ctx.XlsxWriter;
        Assert.Equal(["Trạng thái", "Hạn nhận mẫu", "Nhận mẫu lúc", "Người nhận mẫu"], writer.Headers.Skip(18));
        Assert.Equal(
            ["Đã nhận mẫu", "Quá hạn", "Chờ nhận mẫu", "Đã thu hồi: Lập nhầm"],
            Enumerable.Range(0, 4).Select(i => writer.Cell(i, "Trạng thái")));
        Assert.Equal(new DateTime(2026, 11, 12, 15, 0, 0), writer.Cell(0, "Hạn nhận mẫu"));
        Assert.Equal(new DateTime(2026, 11, 11, 16, 0, 0), writer.Cell(0, "Nhận mẫu lúc"));
        Assert.Equal("nhanmau.demo Demo", writer.Cell(0, "Người nhận mẫu"));
        Assert.Null(writer.Cell(1, "Nhận mẫu lúc"));
        Assert.Null(writer.Cell(1, "Người nhận mẫu"));
        Assert.Contains(writer.Properties, p => p.Key == "Hạn nhận mẫu" && p.Value == "24 giờ kể từ lúc lập phiếu");
        Assert.Contains(writer.Properties, p => p.Key == "Trạng thái" && p.Value == "Tất cả, kể cả phiếu đã thu hồi");
    }

    [Fact]
    public async Task ExportPdf_GroupsByUnit_CountsPerStatus_AndIsAudited()
    {
        var b1 = await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        var a1 = await CreateAsync(request: Request("Nguyễn Văn Một (giả lập)"));
        _ctx.Clock.Advance(TimeSpan.FromHours(1));
        var a2 = await CreateAsync(request: Request("Nguyễn Văn Hai (giả lập)", citizenId: null));
        await Service.CancelAsync(a2.Id, new CancelSampleRegistrationRequest("Lập nhầm"), CancellationToken.None);
        await ReceiveAsync(a1.Id);
        AsReceiver();

        var result = await Service.ExportPdfAsync(
            new SampleRegistrationQuery(From: new DateOnly(2026, 11, 11), To: new DateOnly(2026, 11, 11), Keyword: "giả lập"),
            CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("application/pdf", result.Value.ContentType);
        Assert.Equal("danh-sach-phieu-gui-mau-20261111-1600.pdf", result.Value.FileName);
        var document = _ctx.SampleListPdf.Last!;
        Assert.Equal("DANH SÁCH PHIẾU ĐĂNG KÝ THÔNG TIN NGƯỜI BỆNH GỬI MẪU CẬN LÂM SÀNG", document.Title);
        Assert.Equal(
            [
                "Đơn vị gửi mẫu: Mọi đơn vị",
                "Ngày lập: Từ 11/11/2026 đến 11/11/2026",
                "Trạng thái: Tất cả, kể cả phiếu đã thu hồi",
                "Từ khóa: giả lập",
                "Hạn nhận mẫu: 24 giờ kể từ lúc lập phiếu",
            ],
            document.FilterLines);
        Assert.Equal(["DV01 – Phòng khám Demo (giả lập)", "DV02 – Trung tâm Demo (giả lập)"], document.Groups.Select(g => g.UnitText));
        Assert.Equal("2 phiếu (đã nhận mẫu 1, đã thu hồi 1)", document.Groups[0].CountText);
        Assert.Equal("1 phiếu (chờ nhận mẫu 1)", document.Groups[1].CountText);
        Assert.Equal([1, 2], document.Groups[0].Rows.Select(r => r.Index));
        Assert.Equal([1], document.Groups[1].Rows.Select(r => r.Index));
        var first = document.Groups[0].Rows[0];
        Assert.Equal(
            (a1.Number, "Nguyễn Văn Một (giả lập)", "Nam", "12/03/1985", "001085000123", "DN4790000000123", "0900000123"),
            (first.Number, first.FullName, first.GenderText, first.DateOfBirthText, first.CitizenId, first.HealthInsuranceNumber, first.PhoneNumber));
        Assert.Equal("15:00 11/11/2026", first.CreatedText);
        Assert.Equal("Đã nhận mẫu 16:00 11/11/2026 (nhanmau.demo Demo)", first.StatusText);
        Assert.Equal("Đã thu hồi 16:00 11/11/2026 (donvi.demo Demo): Lập nhầm", document.Groups[0].Rows[1].StatusText);
        Assert.Equal(b1.Number, document.Groups[1].Rows[0].Number);
        Assert.Equal("Chờ nhận mẫu, hạn 15:00 12/11/2026", document.Groups[1].Rows[0].StatusText);
        Assert.Equal("Tổng cộng: 3 phiếu (đã nhận mẫu 1, chờ nhận mẫu 1, đã thu hồi 1) của 2 đơn vị gửi mẫu.", document.SummaryText);
        Assert.Equal("Xuất lúc 16:00 11/11/2026 · nhanmau.demo Demo", document.PrintedText);
        var audit = Assert.Single(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationsExported);
        Assert.Contains("\"rows\":3", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"format\":\"pdf\"", audit.Details, StringComparison.Ordinal);
        Assert.Contains("\"keyword\":\"***\"", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("giả lập", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportPdf_ExpiredFormsSayFromWhen_UnitAccountGetsOnlyItsUnit()
    {
        await CreateAsync(_otherUnitUser, Request("Trần Văn Khác (giả lập)", citizenId: null));
        await CreateAsync();
        _ctx.Clock.Advance(TimeSpan.FromHours(30));
        AsUnit();

        var result = await Service.ExportPdfAsync(new SampleRegistrationQuery(UnitId: _otherUnit.Id), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var group = Assert.Single(_ctx.SampleListPdf.Last!.Groups);
        Assert.Equal("DV01 – Phòng khám Demo (giả lập)", group.UnitText);
        Assert.Equal("1 phiếu (quá hạn 1)", group.CountText);
        Assert.Equal("Quá hạn từ 15:00 12/11/2026", Assert.Single(group.Rows).StatusText);
        Assert.Equal("Đơn vị gửi mẫu: DV01 – Phòng khám Demo (giả lập)", _ctx.SampleListPdf.Last.FilterLines[0]);
        Assert.DoesNotContain(_ctx.SampleListPdf.Last.FilterLines, line => line.StartsWith("Từ khóa", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExportPdf_NothingOrTooMany_IsRefused_AndAccountsWithoutTheModuleToo()
    {
        AsReader();
        var nothing = await Service.ExportPdfAsync(new SampleRegistrationQuery(), CancellationToken.None);
        Assert.Equal((ErrorType.BusinessRule, "samples.nothing_to_export"), (nothing.Error!.Type, nothing.Error.Code));

        for (var i = 0; i < SampleRegistrationService.MaxListPdfRows + 1; i++)
        {
            _ctx.Store.SampleRegistrations.Add(SampleRegistration.Create(
                $"CLS-2026-{i + 1:000000}",
                _unit.Id,
                new SampleRegistrationDetails("Người bệnh (giả lập)", Gender.Female, new DateOnly(1990, 1, 1), "Kinh", "Không", null, null, null,
                    null, "Địa chỉ (giả lập)", null, "0900000000"),
                _unitUser.Id,
                "donvi.demo Demo",
                _ctx.Clock.UtcNow,
                new DateOnly(2026, 11, 11)));
        }

        var tooMany = await Service.ExportPdfAsync(new SampleRegistrationQuery(), CancellationToken.None);
        Assert.Equal("samples.too_many", tooMany.Error!.Code);
        Assert.Contains("2000", tooMany.Error.Message, StringComparison.Ordinal);
        Assert.Null(_ctx.SampleListPdf.Last);
        Assert.DoesNotContain(_ctx.Store.AuditLogs, a => a.Action == AuditActions.SampleRegistrationsExported);

        var doctor = _ctx.AddUser("bacsi.xuat");
        SignIn(doctor, Permissions.ConsentsRead);
        Assert.Equal(ErrorType.Forbidden, (await Service.ExportPdfAsync(new SampleRegistrationQuery(), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Print_SaysReceivedOrExpired_OnTheForm()
    {
        var received = await CreateAsync();
        var late = await CreateAsync(request: Request("Phạm Văn Trễ (giả lập)", citizenId: null));
        _ctx.Clock.Advance(TimeSpan.FromHours(1));
        await ReceiveAsync(received.Id);
        _ctx.Clock.Advance(TimeSpan.FromHours(24));

        await Service.PrintAsync(received.Id, CancellationToken.None);
        var receivedPage = Assert.Single(_ctx.SamplePdf.Last!.Pages);
        await Service.PrintAsync(late.Id, CancellationToken.None);
        var latePage = Assert.Single(_ctx.SamplePdf.Last!.Pages);

        Assert.Equal("Bệnh viện đã nhận mẫu lúc 16:00 11/11/2026 (nhanmau.demo Demo)", receivedPage.StatusText);
        Assert.Null(receivedPage.AlertText);
        Assert.Null(latePage.StatusText);
        Assert.Equal("ĐÃ QUÁ HẠN NHẬN MẪU từ 15:00 12/11/2026: phiếu không còn giá trị nhận mẫu", latePage.AlertText);
    }

    [Fact]
    public async Task Units_AreListedForTheReceiver_WhoCannotChangeThem()
    {
        var units = _ctx.CreateSampleUnitService();
        AsReceiver();

        Assert.Equal(["DV01", "DV02"], (await units.ListAsync(CancellationToken.None)).Value.Select(u => u.Code));
        Assert.Equal(
            ErrorType.Forbidden,
            (await units.CreateAsync(new SaveSampleUnitRequest("DV03", "Đơn vị Demo 3 (giả lập)", null), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task ReceiverRole_ByDefault_ReceivesManagesAndReads()
    {
        var created = await CreateAsync();
        SignIn(_receiver, [.. _ctx.RoleByCode(SystemRoles.SampleReceiver).PermissionCodes]);

        var context = (await Service.GetContextAsync(CancellationToken.None)).Value;
        var received = await Service.ReceiveAsync(created.Id, CancellationToken.None);
        var undone = await Service.UndoReceiveAsync(created.Id, new UndoSampleReceiptRequest(Reason), CancellationToken.None);

        Assert.Equal((false, true, true, true), (context.CanRegister, context.CanReadAll, context.CanManage, context.CanReceive));
        Assert.True(received.IsSuccess, received.Error?.Message);
        Assert.True(received.Value.CanUndoReceive);
        Assert.True(undone.IsSuccess, undone.Error?.Message);
        AsFullReceiver();
        Assert.True((await Service.GetAsync(created.Id, CancellationToken.None)).Value.CanReceive);
    }

    /// <summary>Chi tiết nhật ký dạng dễ so: JSON thoát ký tự có dấu thành \uXXXX, đổi lại thành chữ.</summary>
    private static string AuditText(AuditLog audit) => System.Text.RegularExpressions.Regex.Unescape(audit.Details ?? string.Empty);
}
