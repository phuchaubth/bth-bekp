using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Consent.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Lưu trữ đề nghị làm thêm giờ (quyết định 81d, migration <c>AddOvertimeRequests</c>) trên SQL Server thật: đề nghị lưu và đọc lại đủ
/// khoảng giờ (kể cả qua đêm), hình thức, trạng thái, người duyệt, người hủy; hai người cùng xử lý một đề nghị thì người lưu sau bị chặn;
/// tài khoản đã có đề nghị không xóa cứng được (giữ lịch sử). Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OvertimePersistenceTests(SqlServerFixture sql)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 3, 0, 0, TimeSpan.Zero);
    private static readonly AttendanceActor Keeper = new(Guid.NewGuid(), "Người chấm công (giả lập)");
    private static readonly AttendanceActor Head = new(Guid.NewGuid(), "Trưởng khoa (giả lập)");
    private static readonly AttendanceActor Director = new(Guid.NewGuid(), "Ban Giám đốc (giả lập)");

    [Fact]
    public async Task Requests_RoundTrip_LaterConcurrentDecisionRejected_UserWithRequestsNotDeleted()
    {
        var connectionString = sql.CreateConnectionString($"Overtime_{Guid.NewGuid():N}");
        var ward = Guid.NewGuid();
        var batch = Guid.NewGuid();
        User nurse;
        Guid eveningId;
        Guid overnightId;
        Guid cancelledId;
        await using (var db = NewContext(connectionString))
        {
            await db.Database.MigrateAsync();
            nurse = User.Create("dieuduong.ltg", "Điều dưỡng (giả lập)", Now);
            db.Users.Add(nurse);
            var evening = OvertimeRequest.Create(
                batch, ward, nurse.Id, new DateOnly(2026, 12, 1), new TimeOnly(17, 0), new TimeOnly(20, 0), "Mổ cấp cứu (giả lập)",
                OvertimeCompensation.Pay, isLate: true, Keeper, Now);
            evening.Approve(Head, "Thiếu người trực (giả lập)", overLimit: true, Now.AddHours(1));
            var overnight = OvertimeRequest.Create(
                Guid.NewGuid(), ward, nurse.Id, new DateOnly(2026, 11, 28), new TimeOnly(22, 0), new TimeOnly(6, 0), "Trực tăng cường (giả lập)",
                OvertimeCompensation.Rest, isLate: false, Keeper, Now);
            var cancelled = OvertimeRequest.Create(
                batch, ward, nurse.Id, new DateOnly(2026, 12, 2), new TimeOnly(18, 0), new TimeOnly(19, 30), "Mổ cấp cứu (giả lập)",
                OvertimeCompensation.Pay, isLate: false, Keeper, Now);
            cancelled.Cancel(Keeper, Now.AddHours(2));
            (eveningId, overnightId, cancelledId) = (evening.Id, overnight.Id, cancelled.Id);
            db.OvertimeRequests.AddRange(evening, overnight, cancelled);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var saved = await db.OvertimeRequests.AsNoTracking().Where(r => r.UserId == nurse.Id).OrderBy(r => r.Date).ToListAsync();
            Assert.Equal([overnightId, eveningId, cancelledId], saved.Select(r => r.Id));
            var overnight = saved[0];
            Assert.Equal(
                (new TimeOnly(22, 0), new TimeOnly(6, 0), 480, OvertimeCompensation.Rest, OvertimeStatus.Pending, false, "Người chấm công (giả lập)"),
                (overnight.StartTime, overnight.EndTime, overnight.PlannedMinutes, overnight.Compensation, overnight.Status, overnight.IsLate,
                 overnight.CreatedByName));
            var evening = saved[1];
            Assert.Equal(
                (batch, OvertimeStatus.Approved, true, Head.UserId, "Trưởng khoa (giả lập)", "Thiếu người trực (giả lập)", true, Now.AddHours(1)),
                (evening.BatchId, evening.Status, evening.IsLate, evening.DecidedByUserId, evening.DecidedByName, evening.DecisionNote,
                 evening.DecidedOverLimit, evening.DecidedAtUtc));
            var cancelled = saved[2];
            Assert.Equal(
                (OvertimeStatus.Cancelled, Keeper.UserId, "Người chấm công (giả lập)", Now.AddHours(2), (Guid?)null),
                (cancelled.Status, cancelled.CancelledByUserId, cancelled.CancelledByName, cancelled.CancelledAtUtc, cancelled.DecidedByUserId));

            // Trạng thái lưu dạng chữ: lọc theo trạng thái chạy trên SQL Server.
            OvertimeStatus[] active = [OvertimeStatus.Pending, OvertimeStatus.Approved];
            Assert.Equal(
                [overnightId, eveningId],
                await db.OvertimeRequests.Where(r => active.Contains(r.Status)).OrderBy(r => r.Date).Select(r => r.Id).ToListAsync());
        }

        // Trưởng khoa và Ban Giám đốc cùng mở đề nghị chờ duyệt: người lưu sau bị chặn.
        await using (var first = NewContext(connectionString))
        await using (var second = NewContext(connectionString))
        {
            var mine = await first.OvertimeRequests.SingleAsync(r => r.Id == overnightId);
            var theirs = await second.OvertimeRequests.SingleAsync(r => r.Id == overnightId);
            mine.Approve(Head, null, overLimit: false, Now.AddHours(3));
            await first.SaveChangesAsync();
            theirs.Reject(Director, "Không cần làm thêm (giả lập)", Now.AddHours(3));
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        }

        await using (var db = NewContext(connectionString))
        {
            var decided = await db.OvertimeRequests.AsNoTracking().SingleAsync(r => r.Id == overnightId);
            Assert.Equal((OvertimeStatus.Approved, "Trưởng khoa (giả lập)", (string?)null), (decided.Status, decided.DecidedByName, decided.DecisionNote));

            // Tài khoản đã có đề nghị làm thêm giờ không xóa cứng được.
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == nurse.Id));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    private static ConsentDbContext NewContext(string connectionString) =>
        new(new DbContextOptionsBuilder<ConsentDbContext>().UseSqlServer(connectionString).Options, new PlainText());

    /// <summary>Test không cần mã hóa cột nhạy cảm (tài khoản giả lập).</summary>
    private sealed class PlainText : IFieldEncryptor
    {
        public string Encrypt(string plaintext) => plaintext;

        public string Decrypt(string ciphertext) => ciphertext;
    }
}
