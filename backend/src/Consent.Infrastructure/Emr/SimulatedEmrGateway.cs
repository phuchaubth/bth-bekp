using System.Collections.Concurrent;
using Consent.Application.Abstractions;
using Consent.Domain.Emr;

namespace Consent.Infrastructure.Emr;

/// <summary>
/// HIS giả lập để xem thử màn hình trước khi có HIS thử nghiệm (quyết định 196): danh mục mẫu, tài khoản nào cũng nhận, không gửi gì ra
/// ngoài và quên hết khi khởi động lại. Gõ mật khẩu <see cref="WrongPassword"/> để xem câu báo sai mật khẩu.
/// </summary>
internal sealed class SimulatedEmrGateway : IEmrGateway
{
    public const string WrongPassword = "sai";

    private static readonly EmrCatalog Catalog = new(
        true,
        [
            new("1", "GL-DK", "Phiếu đăng ký khám bệnh (giả lập)"),
            new("2", "GL-ND", "Phiếu nhận định ban đầu (giả lập)"),
            new("3", "GL-KH", "Giấy tờ khác (giả lập)"),
        ],
        [
            new("10", "Hồ sơ ngoại trú (giả lập)", "NGT"),
            new("11", "Phiếu khám (giả lập)", "PK", "10"),
            new("12", "Giấy tờ khác (giả lập)", "KH", "10"),
            new("20", "Bệnh án nội trú (giả lập)", "NTR", null, Inpatient: true),
            new("21", "Giấy cam kết (giả lập)", "CK", "20", Inpatient: true),
        ]);

    private readonly ConcurrentDictionary<string, byte> _attached = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, byte> _admitted = new(StringComparer.OrdinalIgnoreCase);

    public EmrTarget? Target => EmrTarget.Simulated;

    public string? InpatientProblem => null;

    public Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken) => Task.FromResult(Catalog);

    public Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken) =>
        Task.FromResult(password == WrongPassword
            ? HisLoginResult.Of(HisLoginStatus.Rejected)
            : new HisLoginResult(HisLoginStatus.Success, "GIALAP", "Nhân viên HIS (giả lập)"));

    /// <summary>Lần đầu tra bệnh án nội trú của một lượt thì báo chưa có, từ lần sau là có: xem thử được cả hai tình huống.</summary>
    public Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, bool inpatient, CancellationToken cancellationToken)
    {
        var admitted = inpatient && !_admitted.TryAdd(encounterNo, 0);
        return Task.FromResult(new EmrRecordResult(
            EmrRecordStatus.Found, "1", "1", InpatientId: admitted ? "1" : null, InpatientNo: admitted ? "BA-" + encounterNo : null));
    }

    public Task<EmrCheckResult> IsAttachedAsync(string attachmentId, CancellationToken cancellationToken) =>
        Task.FromResult(new EmrCheckResult(_attached.ContainsKey(attachmentId) ? EmrCheckStatus.Attached : EmrCheckStatus.NotAttached));

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(new EmrUploadResult(EmrUploadStatus.Uploaded, "gia-lap/" + fileName));

    public Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        _attached[attachment.AttachmentId] = 0;
        return Task.FromResult(new EmrWriteResult(EmrWriteStatus.Written));
    }
}
