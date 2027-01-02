using Consent.Application.Abstractions;
using Consent.Application.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence;

internal sealed class UnitOfWork(ConsentDbContext context) : IUnitOfWork
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ReferenceViolation = 547;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictException("Dữ liệu vừa được người khác cập nhật. Vui lòng tải lại và thử lại.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            throw new ConflictException("Dữ liệu bị trùng với bản ghi đã có.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: ReferenceViolation }
            && ex.Entries.Any(e => e.State == EntityState.Deleted))
        {
            // Vừa có dữ liệu khác dùng bản ghi đang xóa (ví dụ phiếu lập cùng lúc xóa hồ sơ người bệnh).
            throw new ConflictException("Không xóa được vì đã có dữ liệu khác đang dùng. Vui lòng tải lại.", ex);
        }
    }

    public void RejectChanges()
    {
        // Lưu thất bại thì EF giữ nguyên trạng thái các bản ghi (cả nhật ký do bộ chặn audit vừa thêm): trả về như lúc đọc.
        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State == EntityState.Added)
            {
                entry.State = EntityState.Detached;
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                entry.CurrentValues.SetValues(entry.OriginalValues);
                entry.State = EntityState.Unchanged;
            }
        }
    }
}
