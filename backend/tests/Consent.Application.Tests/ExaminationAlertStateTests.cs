using Consent.Application.OutpatientAssessments;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.Tests;

/// <summary>Khoảng cách giữa các lần hỏi HIS (quyết định 181). Luồng đầy đủ ở test tích hợp.</summary>
public sealed class ExaminationAlertStateTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 2, 2)]
    [InlineData(1, 2, 5)] // HIS lỗi một lần: chờ 5 phút.
    [InlineData(2, 2, 15)] // Lỗi tiếp: chờ 15 phút.
    [InlineData(5, 2, 15)]
    [InlineData(1, 30, 30)] // Không bao giờ hỏi dày hơn số phút đã đặt.
    public void AsksAgain_AfterThePollMinutes_OrLaterWhenHisFails(int failures, int pollMinutes, int expectedMinutes)
    {
        var state = new ExaminationAlertState();
        Assert.True(state.IsDue(Start, pollMinutes));
        state.Record(new ExaminationAlertRun(Start, 3, 20, true));
        for (var i = 0; i < failures; i++)
        {
            state.Record(new ExaminationAlertRun(Start, 3, 5000, false));
        }

        Assert.False(state.IsDue(Start.AddMinutes(expectedMinutes).AddSeconds(-1), pollMinutes));
        Assert.True(state.IsDue(Start.AddMinutes(expectedMinutes), pollMinutes));

        // HIS có lại thì về như cũ.
        state.Record(new ExaminationAlertRun(Start, 3, 20, true));
        Assert.True(state.IsDue(Start.AddMinutes(pollMinutes), pollMinutes));
    }

    [Fact]
    public void Alert_HasAFixedIdPerEncounter_AndCutsLongNames()
    {
        var alert = ExaminationAlert.Create("TN-1", Guid.NewGuid(), Start, "BS-1", new string('x', 300), null, ExaminationAlertOutcome.NoDoctor, Start);
        Assert.Equal(ExaminationAlert.IdOf("TN-1"), alert.Id);
        Assert.NotEqual(ExaminationAlert.IdOf("TN-2"), alert.Id);
        Assert.Equal(ExaminationAlert.NameMaxLength, alert.DoctorName!.Length);
    }
}
