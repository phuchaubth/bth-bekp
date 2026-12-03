using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Lịch kiểm định thiết bị (quyết định 74): tình trạng để nhắc (còn hạn, sắp đến hạn, quá hạn, không đạt, tạm ngưng), ghi kết quả
/// (đạt: hạn mới là ngày hiệu lực; không đạt: hạn là ngày kiểm định), kiểm tra ngày và độ dài chữ. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentInspectionDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly RepairActor Recorder = new(Guid.NewGuid(), "Phòng VT-TBYT (giả lập)");

    private static InspectionSchedule Schedule(DateOnly due, int interval = 12) =>
        InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.Verification, interval, due, null, Now);

    private static InspectionRecordDetails Pass(DateOnly performedOn, DateOnly? validUntil, string? organization = "Trung tâm kiểm định (giả lập)") =>
        new(performedOn, InspectionResult.Pass, validUntil, organization, "GCN-01/2026", null);

    [Fact]
    public void Create_ChecksAssetKindIntervalDate_TrimsNote()
    {
        var schedule = InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.Calibration, 6, Today.AddMonths(2), "  Hiệu chuẩn tại chỗ  ", Now);
        Assert.Equal((InspectionKind.Calibration, 6, true, "Hiệu chuẩn tại chỗ"), (schedule.Kind, schedule.IntervalMonths, schedule.IsActive, schedule.Note));
        Assert.Null(schedule.LastResult);

        Assert.Equal("Chọn thiết bị.", Assert.Throws<DomainException>(() => InspectionSchedule.Create(Guid.Empty, InspectionKind.Verification, 12, Today, null, Now)).Message);
        Assert.Equal("Chọn loại kiểm định.", Assert.Throws<DomainException>(() => InspectionSchedule.Create(Guid.NewGuid(), (InspectionKind)9, 12, Today, null, Now)).Message);
        Assert.Equal("Chu kỳ từ 1 đến 120 tháng.", Assert.Throws<DomainException>(() => Schedule(Today, 0)).Message);
        Assert.Throws<DomainException>(() => Schedule(Today, 121));
        Assert.Equal("Hạn kiểm định không hợp lệ.", Assert.Throws<DomainException>(() => Schedule(new DateOnly(1999, 12, 31))).Message);
        Assert.Throws<DomainException>(() => InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.Verification, 12, Today, new string('x', 501), Now));
    }

    [Theory]
    [InlineData(-30, InspectionState.Overdue)]
    [InlineData(-1, InspectionState.Overdue)]
    [InlineData(0, InspectionState.Due)]
    [InlineData(7, InspectionState.Due)]
    [InlineData(8, InspectionState.DueSoon)]
    [InlineData(30, InspectionState.DueSoon)]
    [InlineData(31, InspectionState.Valid)]
    public void State_ByDaysLeft_WarnDays30_DueDays7(int daysLeft, InspectionState expected)
    {
        // Quyết định 82: ba mức nhắc theo hạn: hết hạn (đã qua ngày hết hạn), đến hạn (trong 7 ngày, kể cả hôm nay), gần hạn (trong 30 ngày).
        var schedule = Schedule(Today.AddDays(daysLeft));
        Assert.Equal(expected, schedule.State(Today, 30, 7));
        Assert.Equal(daysLeft, schedule.DaysLeft(Today));
    }

    [Fact]
    public void State_ZeroDays_DueOnlyOnDueDate_NegativeTreatedAsZero()
    {
        Assert.Equal(InspectionState.Due, Schedule(Today).State(Today, 0, 0));
        Assert.Equal(InspectionState.Valid, Schedule(Today.AddDays(1)).State(Today, 0, 0));
        Assert.Equal(InspectionState.DueSoon, Schedule(Today.AddDays(1)).State(Today, 1, 0));
        Assert.Equal(InspectionState.Due, Schedule(Today).State(Today, -3, -3));
        Assert.Equal(InspectionState.Valid, Schedule(Today.AddDays(1)).State(Today, -3, -3));
    }

    [Fact]
    public void State_PausedWins_FailedBeforeDates_ZeroWarnOnlyOverdue()
    {
        var schedule = Schedule(Today.AddDays(10));
        Assert.Equal(InspectionState.Valid, schedule.State(Today, 0, 0));
        Assert.Equal(InspectionState.DueSoon, schedule.State(Today, 10, 9));
        Assert.Equal(InspectionState.Due, schedule.State(Today, 10, 10));

        schedule.Record(new(Today, InspectionResult.Fail, null, "Trung tâm (giả lập)", null, "Sai số vượt mức"), Recorder, Today, Now);
        Assert.Equal(InspectionState.Failed, schedule.State(Today, 30, 7));
        Assert.Equal(InspectionState.Failed, schedule.State(Today.AddDays(400), 30, 7));

        schedule.Update(12, Today.AddYears(1), isActive: false, null, Now);
        Assert.Equal(InspectionState.Paused, schedule.State(Today, 30, 7));
    }

    [Fact]
    public void Record_Pass_SetsNextDueToValidity_Fail_SetsDueToInspectionDay()
    {
        var schedule = Schedule(Today.AddDays(-5));
        var record = schedule.Record(Pass(Today.AddDays(-2), Today.AddDays(-2).AddMonths(12)), Recorder, Today, Now);
        Assert.Equal(
            (InspectionResult.Pass, Today.AddDays(-2).AddMonths(12), "Trung tâm kiểm định (giả lập)", "GCN-01/2026", "Phòng VT-TBYT (giả lập)"),
            (record.Result, record.ValidUntil, record.Organization, record.CertificateNumber, record.RecordedByName));
        Assert.Equal((schedule.Id, schedule.AssetId, InspectionKind.Verification), (record.ScheduleId, record.AssetId, record.Kind));
        Assert.Equal((Today.AddDays(-2).AddMonths(12), Today.AddDays(-2), InspectionResult.Pass, "GCN-01/2026"),
            (schedule.DueDate, schedule.LastPerformedOn, schedule.LastResult, schedule.LastCertificateNumber));
        Assert.Equal(InspectionState.Valid, schedule.State(Today, 30, 7));

        // Không đạt: bỏ qua ngày hiệu lực gửi kèm; hạn là ngày kiểm định.
        var failed = schedule.Record(new(Today, InspectionResult.Fail, Today.AddYears(1), "Trung tâm (giả lập)", null, null), Recorder, Today, Now);
        Assert.Null(failed.ValidUntil);
        Assert.Equal((Today, InspectionResult.Fail, (string?)null), (schedule.DueDate, schedule.LastResult, schedule.LastCertificateNumber));

        // Đạt lại sau khi sửa: hết nhắc.
        schedule.Record(Pass(Today, Today.AddMonths(12)), Recorder, Today, Now);
        Assert.Equal(InspectionState.Valid, schedule.State(Today, 30, 7));
    }

    [Fact]
    public void Record_ChecksDatesValidityOrganizationAndPause()
    {
        var schedule = Schedule(Today);
        string Error(InspectionRecordDetails details) => Assert.Throws<DomainException>(() => schedule.Record(details, Recorder, Today, Now)).Message;

        Assert.Equal("Ngày kiểm định không được sau hôm nay.", Error(Pass(Today.AddDays(1), Today.AddYears(1))));
        Assert.Equal("Nhập ngày hiệu lực đến (theo giấy chứng nhận).", Error(Pass(Today, null)));
        Assert.Equal("Hiệu lực đến phải sau ngày kiểm định, tối đa 10 năm.", Error(Pass(Today, Today)));
        Assert.Equal("Hiệu lực đến phải sau ngày kiểm định, tối đa 10 năm.", Error(Pass(Today, Today.AddYears(10).AddDays(1))));
        Assert.Equal("Nhập đơn vị thực hiện.", Error(Pass(Today, Today.AddYears(1), "  ")));
        Assert.Equal("Chọn kết quả Đạt hoặc Không đạt.", Error(new(Today, (InspectionResult)5, null, "Trung tâm (giả lập)", null, null)));
        Assert.Throws<DomainException>(() => schedule.Record(Pass(Today, Today.AddYears(1)) with { CertificateNumber = new string('9', 101) }, Recorder, Today, Now));
        Assert.Null(schedule.LastResult);

        schedule.Record(Pass(Today.AddDays(-1), Today.AddYears(1)), Recorder, Today, Now);
        Assert.Equal("Ngày kiểm định không được trước lần đã ghi gần nhất (30/11/2026).", Error(Pass(Today.AddDays(-2), Today.AddYears(1))));

        schedule.Update(12, schedule.DueDate, isActive: false, null, Now);
        Assert.Equal("Lịch kiểm định đang tạm ngưng: bật theo dõi lại trước khi ghi kết quả.", Error(Pass(Today, Today.AddYears(1))));
    }

    [Fact]
    public void Labels()
    {
        Assert.Equal(
            ["Kiểm định", "Hiệu chuẩn", "Kiểm xạ", "Bảo hiểm bắt buộc", "Bảo hiểm tự nguyện"],
            Enum.GetValues<InspectionKind>().Select(InspectionSchedule.KindLabel));
        Assert.Equal(("Đạt", "Không đạt"), (InspectionSchedule.ResultLabel(InspectionResult.Pass), InspectionSchedule.ResultLabel(InspectionResult.Fail)));
        Assert.Equal(
            [false, false, false, true, true],
            Enum.GetValues<InspectionKind>().Select(InspectionSchedule.IsInsurance));
    }

    [Fact]
    public void Insurance_RecordsRenewal_ValidityIsNextDue_NoFail_TermsOfIssueDateAndInsurer()
    {
        // Quyết định 77: bảo hiểm xe (bắt buộc, tự nguyện) dùng chung lịch; mỗi lần ghi là một lần cấp mới, gia hạn theo giấy chứng nhận.
        var schedule = InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.CompulsoryInsurance, 12, Today.AddDays(14), null, Now);
        Assert.Equal(InspectionState.DueSoon, schedule.State(Today, 30, 7));
        string Error(InspectionRecordDetails details) => Assert.Throws<DomainException>(() => schedule.Record(details, Recorder, Today, Now)).Message;
        InspectionRecordDetails Renewal(DateOnly issuedOn, DateOnly? until, string? insurer = "Công ty bảo hiểm (giả lập)") =>
            new(issuedOn, InspectionResult.Pass, until, insurer, "BH-0001/2026", null);

        Assert.Equal(
            "Bảo hiểm chỉ ghi lần cấp mới, gia hạn (không có kết quả Không đạt).",
            Error(new(Today, InspectionResult.Fail, null, "Công ty bảo hiểm (giả lập)", null, null)));
        Assert.Equal("Ngày cấp không được sau hôm nay.", Error(Renewal(Today.AddDays(1), Today.AddYears(1))));
        Assert.Equal("Hiệu lực đến phải sau ngày cấp, tối đa 10 năm.", Error(Renewal(Today, Today)));
        Assert.Equal("Nhập công ty bảo hiểm.", Error(Renewal(Today, Today.AddYears(1), " ")));
        Assert.Null(schedule.LastResult);

        // Mua gia hạn sớm: hiệu lực mới nối tiếp hạn cũ (15/12/2026 → 15/12/2027) và là hạn tiếp theo.
        var record = schedule.Record(Renewal(Today, Today.AddDays(14).AddYears(1)), Recorder, Today, Now);
        Assert.Equal(
            (InspectionKind.CompulsoryInsurance, InspectionResult.Pass, (DateOnly?)new DateOnly(2027, 12, 15), "Công ty bảo hiểm (giả lập)", "BH-0001/2026"),
            (record.Kind, record.Result, record.ValidUntil, record.Organization, record.CertificateNumber));
        Assert.Equal((new DateOnly(2027, 12, 15), InspectionState.Valid), (schedule.DueDate, schedule.State(Today, 30, 7)));
        Assert.Equal("Ngày cấp không được trước lần đã ghi gần nhất (01/12/2026).", Error(Renewal(Today.AddDays(-1), Today.AddYears(2))));

        // Bảo hiểm tự nguyện cũng không ghi Không đạt.
        var voluntary = InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.VoluntaryInsurance, 12, Today.AddDays(-3), null, Now);
        Assert.Equal(InspectionState.Overdue, voluntary.State(Today, 30, 7));
        Assert.Throws<DomainException>(() => voluntary.Record(new(Today, InspectionResult.Fail, null, "Công ty (giả lập)", null, null), Recorder, Today, Now));
        Assert.Equal(InspectionState.Overdue, voluntary.State(Today, 30, 7));
    }
}
