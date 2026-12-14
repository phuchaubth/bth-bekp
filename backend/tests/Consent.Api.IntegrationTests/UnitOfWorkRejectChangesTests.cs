using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Auditing;
using Consent.Domain.Patients;
using Consent.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Lưu riêng mã người bệnh lấy từ HIS (quyết định 127) trên SQL Server thật: lần lưu báo xung đột (hồ sơ vừa được người khác cập
/// nhật) thì bỏ mọi thay đổi chưa lưu của yêu cầu, kể cả nhật ký do bộ ghi nhật ký vừa thêm, để lần lưu sau trong cùng yêu cầu (hồ sơ
/// người bệnh tiếp theo) chỉ ghi thay đổi của nó. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class UnitOfWorkRejectChangesTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private DatabaseApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new DatabaseApiFactory(sql);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static Patient NoCode(string fullName, string citizenId, DateTimeOffset now) =>
        Patient.Create(
            new PatientDetails(
                fullName, new DateOnly(1980, 3, 4), Gender.Male, citizenId, null, null, "Số 12 Đường Thử Nghiệm", null, null, "Kinh", null,
                "Việt Nam", null, null),
            now);

    private static AuditLog Filled(Patient patient, string code, DateTimeOffset now) =>
        AuditLog.Create(
            now, AuditActions.PatientCodeFilledFromHis, AuditActor.System, nameof(Patient), patient.Id.ToString(), $"{{\"patientCode\":\"{code}\"}}");

    [Fact]
    public async Task AfterASaveConflict_RejectChanges_DropsTheChangesAndAudits_AndTheNextSaveOnlyWritesItsOwn()
    {
        var now = DateTimeOffset.UtcNow;
        var first = NoCode("Ông Lưu Trước (giả lập)", "036080000901", now);
        var second = NoCode("Ông Lưu Sau (giả lập)", "036080000902", now);
        await using (var setup = _factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ConsentDbContext>();
            db.Patients.AddRange(first, second);
            await db.SaveChangesAsync(Ct);
        }

        await using var request = _factory.Services.CreateAsyncScope();
        var patients = request.ServiceProvider.GetRequiredService<IPatientRepository>();
        var audits = request.ServiceProvider.GetRequiredService<IAuditLogRepository>();
        var unitOfWork = request.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var stale = (await patients.GetByIdAsync(first.Id, Ct))!;

        // Yêu cầu khác cập nhật hồ sơ thứ nhất sau khi yêu cầu này đã đọc hồ sơ đó.
        await using (var other = _factory.Services.CreateAsyncScope())
        {
            (await other.ServiceProvider.GetRequiredService<IPatientRepository>().GetByIdAsync(first.Id, Ct))!.FillPatientCodeFromHis("BN-GL-901", now);
            await other.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        stale.FillPatientCodeFromHis("BN-GL-CU", now);
        audits.Add(Filled(stale, "BN-GL-CU", now));
        await Assert.ThrowsAsync<ConflictException>(() => unitOfWork.SaveChangesAsync(Ct));
        unitOfWork.RejectChanges();
        var next = (await patients.GetByIdAsync(second.Id, Ct))!;
        next.FillPatientCodeFromHis("BN-GL-902", now);
        audits.Add(Filled(next, "BN-GL-902", now));
        await unitOfWork.SaveChangesAsync(Ct);

        // Hồ sơ thứ nhất trở lại như lúc đọc; CSDL giữ mã của yêu cầu kia, có mã của hồ sơ thứ hai, không có gì của lần lưu xung đột.
        Assert.Null(stale.PatientCode);
        await using var check = _factory.Services.CreateAsyncScope();
        var saved = check.ServiceProvider.GetRequiredService<ConsentDbContext>();
        var codes = await saved.Patients.AsNoTracking()
            .Where(p => p.Id == first.Id || p.Id == second.Id)
            .ToDictionaryAsync(p => p.Id, p => p.PatientCode, Ct);
        Assert.Equal(("BN-GL-901", "BN-GL-902"), (codes[first.Id], codes[second.Id]));
        var details = await saved.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == first.Id.ToString() || a.EntityId == second.Id.ToString())
            .Select(a => a.Details ?? string.Empty)
            .ToListAsync(Ct);
        Assert.DoesNotContain(details, d => d.Contains("BN-GL-CU", StringComparison.Ordinal));
        Assert.Contains(details, d => d.Contains("{\"patientCode\":\"BN-GL-902\"}", StringComparison.Ordinal));
    }
}
