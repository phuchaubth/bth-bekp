namespace Consent.Application.Abstractions;

public interface IUnitOfWork
{
    /// <summary>
    /// Lưu mọi thay đổi trong một giao dịch. Ném <see cref="Common.ConflictException"/> khi trùng dữ liệu
    /// duy nhất hoặc xung đột cập nhật đồng thời.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Bỏ các thay đổi chưa lưu, sau khi <see cref="SaveChangesAsync"/> ném <see cref="Common.ConflictException"/> mà yêu cầu
    /// vẫn làm tiếp: bản ghi thêm mới (kể cả nhật ký) thì bỏ, bản ghi sửa thì trở lại giá trị đã đọc, để lần lưu sau không ghi lại.
    /// </summary>
    void RejectChanges();
}
