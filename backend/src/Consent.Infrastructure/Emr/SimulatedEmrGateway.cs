using System.Collections.Concurrent;
using Consent.Application.Abstractions;
using Consent.Domain.Emr;

namespace Consent.Infrastructure.Emr;

/// <summary>
/// HIS giả lập để xem thử màn hình trước khi có HIS thử nghiệm (quyết định 196): danh mục mẫu, tài khoản nào cũng nhận, không gửi gì ra
/// ngoài và quên hết khi khởi động lại. Gõ mật khẩu <see cref="WrongPassword"/> để xem câu báo sai mật khẩu; đổi <see cref="Simulation"/>
/// để xem phần mềm làm gì khi HIS trục trặc (quyết định 206).
/// </summary>
internal sealed class SimulatedEmrGateway : IEmrGateway, IEmrSimulator
{
    public const string WrongPassword = "sai";

    private const string Silent = "không kết nối được, giả lập";

    private static readonly EmrCatalog Catalog = new(
        true,
        [
            new("1", "GL-DK", "Phiếu đăng ký khám bệnh (giả lập)"),
            new("2", "GL-ND", "Phiếu nhận định ban đầu (giả lập)"),
            new("3", "GL-KH", "Giấy tờ khác (giả lập)"),
        ],
        [
            new("10", "Hồ sơ ngoại trú (giả lập)", "NGT"),
            new("15", "Khám bệnh (giả lập)", "KB", "10"),
            new("11", "Phiếu khám (giả lập)", "PK", "15"),
            new("13", "Phiếu điều dưỡng (giả lập)", "DD", "15"),
            new("14", "Phiếu bác sĩ (giả lập)", "BS", "15"),
            new("16", "Giấy tờ (giả lập)", "GT", "10"),
            new("12", "Giấy tờ khác (giả lập)", "KH", "16"),
            new("20", "Bệnh án nội trú (giả lập)", "NTR", null, Inpatient: true),
            new("21", "Giấy cam kết (giả lập)", "CK", "20", Inpatient: true),
        ]);

    /// <summary>Mã bản đính kèm đã ghi, kèm lượt tiếp nhận, loại tài liệu và vị trí.</summary>
    private readonly ConcurrentDictionary<string, (string EncounterNo, string DocumentTypeId, string FolderId)> _attached =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, byte> _admitted = new(StringComparer.OrdinalIgnoreCase);

    public EmrTarget? Target => EmrTarget.Simulated;

    public string? InpatientProblem => null;

    public EmrSimulation Simulation { get; set; }

    private bool IsSilent => Simulation == EmrSimulation.NotResponding;

    public Task<EmrCatalog> GetCatalogAsync(CancellationToken cancellationToken) =>
        Task.FromResult(IsSilent ? EmrCatalog.Unavailable with { Reason = Silent } : Catalog);

    public Task<HisLoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken) =>
        Task.FromResult(IsSilent ? HisLoginResult.Of(HisLoginStatus.Unavailable, Silent)
            : password == WrongPassword
            ? HisLoginResult.Of(HisLoginStatus.Rejected)
            : new HisLoginResult(HisLoginStatus.Success, "GIALAP", "Nhân viên HIS (giả lập)"));

    /// <summary>Lần đầu tra bệnh án nội trú của một lượt thì báo chưa có, từ lần sau là có: xem thử được cả hai tình huống.</summary>
    public Task<EmrRecordResult> FindRecordAsync(
        string encounterNo, string patientCode, string documentTypeId, string folderId, bool inpatient, CancellationToken cancellationToken)
    {
        if (IsSilent)
        {
            return Task.FromResult(EmrRecordResult.Of(EmrRecordStatus.Unavailable, Silent));
        }

        var admitted = inpatient && !_admitted.TryAdd(encounterNo, 0);
        return Task.FromResult(new EmrRecordResult(
            EmrRecordStatus.Found,
            "1",
            "1",
            _attached.Values.Count(a => a == (encounterNo, documentTypeId, folderId)),
            InpatientId: admitted ? "1" : null,
            InpatientNo: admitted ? "BA-" + encounterNo : null));
    }

    public Task<EmrCheckResult> IsAttachedAsync(string attachmentId, string encounterNo, CancellationToken cancellationToken) =>
        Task.FromResult(IsSilent ? new EmrCheckResult(EmrCheckStatus.Unavailable, Silent)
            : new EmrCheckResult(_attached.TryGetValue(attachmentId, out var place) && place.EncounterNo == encounterNo
                ? EmrCheckStatus.Attached
                : EmrCheckStatus.NotAttached));

    public Task<EmrUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(IsSilent
            ? EmrUploadResult.Of(EmrUploadStatus.Unavailable, Silent)
            : new EmrUploadResult(EmrUploadStatus.Uploaded, "gia-lap/" + fileName));

    public Task<EmrWriteResult> AttachAsync(EmrAttachment attachment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        switch (Simulation)
        {
            case EmrSimulation.NotResponding:
                return Task.FromResult(new EmrWriteResult(EmrWriteStatus.Unavailable, Silent));
            case EmrSimulation.NoPermission:
                return Task.FromResult(new EmrWriteResult(EmrWriteStatus.Failed, "tài khoản thiếu quyền ghi, giả lập", EmrFault.Configuration));
        }

        _attached[attachment.AttachmentId] = (attachment.EncounterNo, attachment.DocumentTypeId, attachment.FolderId);
        return Task.FromResult(Simulation == EmrSimulation.LostReply
            ? new EmrWriteResult(EmrWriteStatus.Unavailable, "mất kết nối trước khi HIS trả lời, giả lập")
            : new EmrWriteResult(EmrWriteStatus.Written));
    }
}
