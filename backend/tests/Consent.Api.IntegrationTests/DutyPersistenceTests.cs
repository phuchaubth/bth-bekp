using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Consent.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Lưu trữ lịch trực (quyết định 81c, migration <c>AddDutyRosters</c>) trên SQL Server thật: lịch lưu và đọc lại đủ người, ô; mỗi khoa mỗi
/// tháng một lịch, mỗi tên lịch toàn viện mỗi tháng một lịch (không phân biệt hoa thường, phân biệt dấu); hai người cùng sửa một lịch thì
/// người lưu sau bị chặn; đề nghị đổi trực lưu đủ các ngày; lịch đã có đề nghị đổi trực không xóa được (giữ lịch sử). Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DutyPersistenceTests(SqlServerFixture sql)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly AttendanceActor Planner = new(Guid.NewGuid(), "Người lập lịch (giả lập)");
    private static readonly AttendanceActor Khth = new(Guid.NewGuid(), "Phòng KHTH (giả lập)");

    private static DateOnly March(int day) => new(2027, 3, day);

    /// <summary>Các ô của lịch: "người|ngày|ký hiệu", sắp xếp để so sánh không phụ thuộc thứ tự đọc.</summary>
    private static string[] Cells(DutyRoster roster) => Sorted([.. roster.Entries.Select(e => $"{e.UserId}|{e.Date:yyyy-MM-dd}|{e.Code}")]);

    private static string[] Sorted(params string[] values) => [.. values.Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Roster_RoundTrip_OnePerDepartmentMonth_HospitalTitleIgnoringCaseNotAccents_LaterConcurrentEditRejected()
    {
        var connectionString = sql.CreateConnectionString($"Duty_{Guid.NewGuid():N}");
        var department = Guid.NewGuid();
        User nurse;
        User doctor;
        Guid rosterId;
        await using (var db = NewContext(connectionString))
        {
            await db.Database.MigrateAsync();
            nurse = User.Create("dieuduong.lt", "Điều dưỡng (giả lập)", Now);
            doctor = User.Create("bacsi.lt", "Bác sĩ (giả lập)", Now);
            db.Users.AddRange(nurse, doctor);
            var roster = DutyRoster.CreateForDepartment(department, 2027, 3, [doctor.Id, nurse.Id], Now);
            roster.SetEntry(nurse.Id, March(2), "N", Planner, Now);
            roster.SetEntry(doctor.Id, March(6), "T1", Planner, Now);
            roster.SetEntry(nurse.Id, March(3), "B1", Planner, Now);
            rosterId = roster.Id;
            db.DutyRosters.Add(roster);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var roster = await db.DutyRosters.Include(r => r.Members).Include(r => r.Entries).AsNoTracking().SingleAsync(r => r.Id == rosterId);
            Assert.Equal(
                (DutyRosterKind.Department, department.ToString("D"), March(1), March(31), DutyRosterStatus.Draft),
                (roster.Kind, roster.ScopeKey, roster.FromDate, roster.ToDate, roster.Status));
            Assert.Equal([doctor.Id, nurse.Id], roster.MemberIds);
            Assert.Equal(Sorted($"{nurse.Id}|2027-03-02|N", $"{nurse.Id}|2027-03-03|B1", $"{doctor.Id}|2027-03-06|T1"), Cells(roster));
        }

        // Mỗi khoa mỗi tháng một lịch.
        await using (var db = NewContext(connectionString))
        {
            db.DutyRosters.Add(DutyRoster.CreateForDepartment(department, 2027, 3, [nurse.Id], Now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Lịch toàn viện: cùng tên khác hoa thường là trùng; khác dấu, khác tháng là lịch khác.
        await using (var db = NewContext(connectionString))
        {
            db.DutyRosters.Add(DutyRoster.CreateHospitalWide("Trực lãnh đạo (giả lập)", 2027, 3, Now));
            db.DutyRosters.Add(DutyRoster.CreateHospitalWide("Truc lanh dao (gia lap)", 2027, 3, Now));
            db.DutyRosters.Add(DutyRoster.CreateHospitalWide("Trực lãnh đạo (giả lập)", 2027, 4, Now));
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            db.DutyRosters.Add(DutyRoster.CreateHospitalWide("TRỰC LÃNH ĐẠO (GIẢ LẬP)", 2027, 3, Now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Hai người cùng mở một lịch: người lưu trước được, người lưu sau bị chặn (không ghi đè), lịch giữ thay đổi của người trước.
        await using (var first = NewContext(connectionString))
        await using (var second = NewContext(connectionString))
        {
            var mine = await first.DutyRosters.Include(r => r.Members).Include(r => r.Entries).SingleAsync(r => r.Id == rosterId);
            var theirs = await second.DutyRosters.Include(r => r.Members).Include(r => r.Entries).SingleAsync(r => r.Id == rosterId);
            mine.SetEntry(nurse.Id, March(9), "Đ", Planner, Now.AddMinutes(1));
            await first.SaveChangesAsync();
            theirs.SetEntry(doctor.Id, March(9), "N", Planner, Now.AddMinutes(2));
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        }

        await using (var db = NewContext(connectionString))
        {
            var roster = await db.DutyRosters.Include(r => r.Members).Include(r => r.Entries).AsNoTracking().SingleAsync(r => r.Id == rosterId);
            Assert.Equal(("Đ", null), (roster.CodeOf(nurse.Id, March(9)), roster.CodeOf(doctor.Id, March(9))));
        }
    }

    [Fact]
    public async Task Swap_RoundTripItems_ApprovedSwapMovesCells_RosterWithSwapsCannotBeDeleted()
    {
        var connectionString = sql.CreateConnectionString($"Duty_{Guid.NewGuid():N}");
        User nurse;
        User doctor;
        Guid rosterId;
        Guid swapId;
        await using (var db = NewContext(connectionString))
        {
            await db.Database.MigrateAsync();
            nurse = User.Create("dieuduong.dt", "Điều dưỡng đổi trực (giả lập)", Now);
            doctor = User.Create("bacsi.dt", "Bác sĩ đổi trực (giả lập)", Now);
            db.Users.AddRange(nurse, doctor);
            var roster = DutyRoster.CreateForDepartment(Guid.NewGuid(), 2027, 3, [nurse.Id, doctor.Id], Now);
            roster.SetEntry(nurse.Id, March(2), "N", Planner, Now);
            roster.SetEntry(doctor.Id, March(5), "Đ", Planner, Now);
            roster.SetEntry(nurse.Id, March(8), "Đ", Planner, Now);
            roster.SetEntry(doctor.Id, March(8), "N", Planner, Now);
            roster.Submit(Planner, Now);
            roster.Approve(Khth, Now);
            rosterId = roster.Id;
            db.DutyRosters.Add(roster);
            var swap = DutySwapRequest.Create(
                roster.Id,
                new AttendanceActor(nurse.Id, nurse.FullName),
                new AttendanceActor(doctor.Id, doctor.FullName),
                [new DutySwapDay(March(8), "Đ", "N"), new DutySwapDay(March(2), "N", null), new DutySwapDay(March(5), null, "Đ")],
                "Việc gia đình (giả lập)",
                Now);
            swapId = swap.Id;
            db.DutySwapRequests.Add(swap);
            await db.SaveChangesAsync();
        }

        // Đề nghị đọc lại đủ các ngày, ô của hai người lúc đề nghị; đồng ý, duyệt: lịch đổi ô theo (thêm, bớt, sửa dòng ô trong cùng một lần lưu).
        await using (var db = NewContext(connectionString))
        {
            var swap = await db.DutySwapRequests.Include(s => s.Items).SingleAsync(s => s.Id == swapId);
            Assert.Equal(
                (DutySwapStatus.PendingCounterpart, "Việc gia đình (giả lập)", "Điều dưỡng đổi trực (giả lập)", "Bác sĩ đổi trực (giả lập)"),
                (swap.Status, swap.Reason, swap.RequesterName, swap.CounterpartName));
            Assert.Equal(
                ["2027-03-02|N|", "2027-03-05||Đ", "2027-03-08|Đ|N"],
                swap.Items.OrderBy(i => i.Date).Select(i => $"{i.Date:yyyy-MM-dd}|{i.RequesterCode}|{i.CounterpartCode}"));
            var roster = await db.DutyRosters.Include(r => r.Members).Include(r => r.Entries).SingleAsync(r => r.Id == rosterId);
            swap.Accept(doctor.Id, Now.AddMinutes(1));
            swap.Approve(Khth, "Đồng ý (giả lập)", Now.AddMinutes(2));
            roster.Swap(swap.RequesterUserId, swap.CounterpartUserId, swap.Dates, Khth.UserId, Now.AddMinutes(2));
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var swap = await db.DutySwapRequests.AsNoTracking().SingleAsync(s => s.Id == swapId);
            Assert.Equal((DutySwapStatus.Approved, "Phòng KHTH (giả lập)", "Đồng ý (giả lập)"), (swap.Status, swap.DecidedByName, swap.DecisionNote));
            var roster = await db.DutyRosters.Include(r => r.Members).Include(r => r.Entries).AsNoTracking().SingleAsync(r => r.Id == rosterId);
            Assert.Equal(
                Sorted($"{doctor.Id}|2027-03-02|N", $"{nurse.Id}|2027-03-05|Đ", $"{doctor.Id}|2027-03-08|Đ", $"{nurse.Id}|2027-03-08|N"),
                Cells(roster));
        }

        // Lịch đã có đề nghị đổi trực: cơ sở dữ liệu không cho xóa lịch (giữ lịch sử đổi trực).
        await using (var db = NewContext(connectionString))
        {
            var roster = await db.DutyRosters.SingleAsync(r => r.Id == rosterId);
            db.DutyRosters.Remove(roster);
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
