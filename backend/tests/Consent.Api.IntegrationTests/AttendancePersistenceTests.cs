using System.Globalization;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Domain.Attendance;
using Consent.Domain.Identity;
using Consent.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Lưu trữ chấm công (quyết định 81, migration <c>AddAttendance</c>) trên SQL Server thật: danh mục ký hiệu mặc định ghi đúng như danh
/// mục trong mã, mã không trùng (không phân biệt hoa thường, phân biệt dấu), bảng chấm công lưu và đọc lại đủ dòng nhân viên, ô đã ghi,
/// mỗi khoa mỗi tháng một bảng, mỗi người mỗi ngày xác nhận một lần. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AttendancePersistenceTests(SqlServerFixture sql)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Migration_SeedsDefaultSymbols_CodeUniqueIgnoringCaseButNotAccents()
    {
        var connectionString = sql.CreateConnectionString($"Attendance_{Guid.NewGuid():N}");
        await using (var db = NewContext(connectionString))
        {
            await db.Database.MigrateAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var stored = await db.AttendanceSymbols.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
            Assert.Equal(
                AttendanceSymbol.Defaults.Select((d, i) => $"{d.Id}|{d.Code}|{d.Name}|{d.Category}|{d.Hazard}|{d.Family}|{d.DayKind}|{(i + 1) * 10}|True|{Rate(d.FullPeriodBonusRate)}"),
                stored.Select(s => $"{s.Id}|{s.Code}|{s.Name}|{s.Category}|{s.Hazard}|{s.Family}|{s.DayKind}|{s.SortOrder}|{s.IsActive}|{Rate(s.FullPeriodBonusRate)}"));
            Assert.Equal(["H1", "TS", "DS"], stored.Where(s => s.FullPeriodBonusRate == 0.5m).Select(s => s.Code));

            // Đ, ĐH đã có: D, DH là mã khác (phân biệt dấu).
            db.AttendanceSymbols.Add(Symbol("D"));
            db.AttendanceSymbols.Add(Symbol("DH"));
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            // P đã có: p trùng (không phân biệt hoa thường, như COUNTIF của Excel).
            db.AttendanceSymbols.Add(Symbol("p"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Sheet_RoundTrip_MembersAndMarks_OneSheetPerDepartmentMonth_OneConfirmationPerDay()
    {
        var connectionString = sql.CreateConnectionString($"Attendance_{Guid.NewGuid():N}");
        var department = Guid.NewGuid();
        var keeper = new AttendanceActor(Guid.NewGuid(), "Người chấm công (giả lập)");
        User nurse;
        User doctor;
        Guid sheetId;
        await using (var db = NewContext(connectionString))
        {
            await db.Database.MigrateAsync();
            nurse = User.Create("dieuduong.gl", "Điều dưỡng (giả lập)", Now);
            doctor = User.Create("bacsi.gl", "Bác sĩ (giả lập)", Now);
            db.Users.AddRange(nurse, doctor);
            var sheet = AttendanceSheet.Create(department, 2026, 10, 21, [nurse.Id, doctor.Id], Now);
            sheet.SetMark(nurse.Id, new DateOnly(2026, 10, 3), AttendanceHalf.Morning, "T1", keeper, Now);
            sheet.SetMark(doctor.Id, new DateOnly(2026, 10, 4), AttendanceHalf.Afternoon, null, keeper, Now);
            sheetId = sheet.Id;
            db.AttendanceSheets.Add(sheet);
            db.AttendanceHolidays.Add(AttendanceHoliday.Create(new DateOnly(2026, 9, 2), "Quốc khánh", Now));
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var sheet = await db.AttendanceSheets.Include(s => s.Members).Include(s => s.Marks).SingleAsync(s => s.Id == sheetId);
            Assert.Equal((new DateOnly(2026, 9, 21), new DateOnly(2026, 10, 20)), (sheet.FromDate, sheet.ToDate));
            Assert.Equal([nurse.Id, doctor.Id], sheet.MemberIds);
            Assert.Equal(
                [$"{nurse.Id}|2026-10-03|Morning|T1", $"{doctor.Id}|2026-10-04|Afternoon|"],
                sheet.Marks.OrderBy(m => m.Date).Select(m => $"{m.UserId}|{m.Date:yyyy-MM-dd}|{m.Half}|{m.Code}"));

            // Bỏ người ra (ô giữ lại), bỏ một ô, gửi Phòng TCCB.
            sheet.RemoveMember(doctor.Id, Now);
            Assert.True(sheet.ClearMark(nurse.Id, new DateOnly(2026, 10, 3), AttendanceHalf.Morning, Now));
            sheet.Submit(keeper, Now);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var sheet = await db.AttendanceSheets.Include(s => s.Members).Include(s => s.Marks).AsNoTracking().SingleAsync(s => s.Id == sheetId);
            Assert.Equal(AttendanceSheetStatus.Submitted, sheet.Status);
            Assert.Equal(keeper.Name, sheet.SubmittedByName);
            Assert.Equal([nurse.Id], sheet.MemberIds);
            Assert.True(sheet.Members.Single(m => m.UserId == doctor.Id).Excluded);
            Assert.Equal([doctor.Id], sheet.Marks.Select(m => m.UserId));
        }

        // Mỗi khoa mỗi tháng một bảng.
        await using (var db = NewContext(connectionString))
        {
            db.AttendanceSheets.Add(AttendanceSheet.Create(department, 2026, 10, 21, [nurse.Id], Now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Mỗi ngày lễ một dòng.
        await using (var db = NewContext(connectionString))
        {
            db.AttendanceHolidays.Add(AttendanceHoliday.Create(new DateOnly(2026, 9, 2), "Trùng (giả lập)", Now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Mỗi người mỗi ngày xác nhận công một lần; đề nghị sửa công lưu và đọc lại.
        var calendar = new AttendanceCalendar([]);
        Guid correctionId;
        await using (var db = NewContext(connectionString))
        {
            db.AttendanceConfirmations.Add(AttendanceConfirmation.Create(nurse.Id, new DateOnly(2026, 10, 5), "X", "X", calendar, new DateOnly(2026, 10, 6), Now));
            var correction = AttendanceCorrection.Create(
                new AttendanceActor(nurse.Id, nurse.FullName), department, new DateOnly(2026, 10, 5), AttendanceCorrectionPart.WholeDay, "X", "X", "T",
                "Trực thay (giả lập)", new DateOnly(2026, 10, 6), Now);
            correction.Approve(keeper, null, Now);
            correctionId = correction.Id;
            db.AttendanceCorrections.Add(correction);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(connectionString))
        {
            var correction = await db.AttendanceCorrections.AsNoTracking().SingleAsync(c => c.Id == correctionId);
            Assert.Equal(AttendanceCorrectionStatus.Approved, correction.Status);
            Assert.Equal(AttendanceCorrectionPart.WholeDay, correction.Part);
            Assert.Equal("X/X", correction.CurrentCodes);
            Assert.Equal([AttendanceHalf.Morning, AttendanceHalf.Afternoon], correction.Halves);

            db.AttendanceConfirmations.Add(AttendanceConfirmation.Create(nurse.Id, new DateOnly(2026, 10, 5), "X", "X", calendar, new DateOnly(2026, 10, 7), Now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    /// <summary>Mức hưởng khi nghỉ cả kỳ (quyết định 81e) dạng chữ, bỏ số 0 thừa (cột decimal(3,2) đọc ra 0,50).</summary>
    private static string? Rate(decimal? rate) => rate?.ToString("0.##", CultureInfo.InvariantCulture);

    private static AttendanceSymbol Symbol(string code) =>
        AttendanceSymbol.Create(code, $"Ký hiệu {code} (giả lập)", AttendanceCategory.TimeWork, false, null, AttendanceDayKind.Any, 999, Now);

    private static ConsentDbContext NewContext(string connectionString) =>
        new(new DbContextOptionsBuilder<ConsentDbContext>().UseSqlServer(connectionString).Options, new PlainText());

    /// <summary>Test không cần mã hóa cột nhạy cảm (tài khoản giả lập).</summary>
    private sealed class PlainText : IFieldEncryptor
    {
        public string Encrypt(string plaintext) => plaintext;

        public string Decrypt(string ciphertext) => ciphertext;
    }
}
