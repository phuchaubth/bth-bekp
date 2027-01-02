using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Infrastructure.Emr;

namespace Consent.Infrastructure.Tests;

/// <summary>HIS giả lập diễn lại từng kiểu trục trặc (quyết định 206), để xem thử việc tự gửi mà không đụng tới HIS nào. Dữ liệu giả lập.</summary>
public sealed class SimulatedEmrGatewayTests
{
    private readonly SimulatedEmrGateway _his = new();

    private Task<EmrWriteResult> AttachAsync(
        string id, string encounterNo = "TN-0001", string documentTypeId = "1", string folderId = "11") => _his.AttachAsync(
        new(
            id, documentTypeId, "GL-DK", "Phiếu (giả lập)", folderId, null, "1", "1", encounterNo, "BN000125", "a.pdf", "a", ".pdf", "gia-lap/a.pdf", "GIALAP", "x", "P1",
            "Mẫu", InpatientId: null),
        CancellationToken.None);

    private Task<EmrRecordResult> FindAsync(
        string encounterNo = "TN-0001", string documentTypeId = "1", string folderId = "11", bool inpatient = false) =>
        _his.FindRecordAsync(encounterNo, "BN000125", documentTypeId, folderId, inpatient, CancellationToken.None);

    private async Task<EmrCheckStatus> CheckAsync(string id, string encounterNo = "TN-0001") =>
        (await _his.IsAttachedAsync(id, encounterNo, CancellationToken.None)).Status;

    /// <summary>
    /// HIS không trả lời thì yêu cầu nào cũng báo mất kết nối, là lỗi tự hết chứ không phải sai cấu hình. HIS chạy lại thì bản đã ghi còn nguyên, bản gửi
    /// lúc đó không có.
    /// </summary>
    [Fact]
    public async Task NotResponding_FailsEveryRequest_UntilHisIsBack()
    {
        const string reason = "không kết nối được, giả lập";
        await AttachAsync("ma-1");

        _his.Simulation = EmrSimulation.NotResponding;
        var catalog = await _his.GetCatalogAsync(CancellationToken.None);
        Assert.Equal((false, 0, 0, reason), (catalog.Available, catalog.DocumentTypes.Count, catalog.Folders.Count, catalog.Reason));
        // Chưa hỏi được HIS thì không nói là sai mật khẩu.
        Assert.Equal(
            HisLoginResult.Of(HisLoginStatus.Unavailable, reason), await _his.LoginAsync("nv_demo", SimulatedEmrGateway.WrongPassword, CancellationToken.None));
        Assert.Equal(EmrRecordResult.Of(EmrRecordStatus.Unavailable, reason, EmrFault.Temporary), await FindAsync(inpatient: true));
        Assert.Equal(new EmrCheckResult(EmrCheckStatus.Unavailable, reason, EmrFault.Temporary), await _his.IsAttachedAsync("ma-1", "TN-0001", CancellationToken.None));
        Assert.Equal(EmrUploadResult.Of(EmrUploadStatus.Unavailable, reason, EmrFault.Temporary), await _his.UploadAsync("a.pdf", [1], CancellationToken.None));
        Assert.Equal(new EmrWriteResult(EmrWriteStatus.Unavailable, reason, EmrFault.Temporary), await AttachAsync("ma-2"));

        _his.Simulation = EmrSimulation.Normal;
        Assert.Equal((EmrCheckStatus.Attached, EmrCheckStatus.NotAttached), (await CheckAsync("ma-1"), await CheckAsync("ma-2")));
        // Lần tra lúc HIS im lặng không tính là lần tra đầu: vẫn xem được tình huống chưa có bệnh án nội trú.
        var first = await FindAsync(inpatient: true);
        Assert.Equal((EmrRecordStatus.Found, null), (first.Status, first.InpatientId));
        Assert.Equal(new EmrWriteResult(EmrWriteStatus.Written), await AttachAsync("ma-2"));
    }

    /// <summary>Thiếu quyền ghi: tra cứu và tải tệp vẫn chạy, chỉ câu ghi bị từ chối và phải có người cấp quyền.</summary>
    [Fact]
    public async Task NoPermission_RefusesOnlyTheWrite_AndStoresNothing()
    {
        _his.Simulation = EmrSimulation.NoPermission;

        Assert.Equal(HisLoginStatus.Success, (await _his.LoginAsync("nv_demo", "mat-khau-gia-lap", CancellationToken.None)).Status);
        Assert.Equal(new EmrUploadResult(EmrUploadStatus.Uploaded, "gia-lap/a.pdf"), await _his.UploadAsync("a.pdf", [1], CancellationToken.None));
        Assert.Equal(new EmrWriteResult(EmrWriteStatus.Failed, "tài khoản thiếu quyền ghi, giả lập", EmrFault.Configuration), await AttachAsync("ma-1"));
        Assert.Equal((EmrCheckStatus.NotAttached, 0), (await CheckAsync("ma-1"), (await FindAsync()).ExistingDocuments));

        _his.Simulation = EmrSimulation.Normal;
        Assert.Equal(new EmrWriteResult(EmrWriteStatus.Written), await AttachAsync("ma-1"));
        Assert.Equal((EmrCheckStatus.Attached, 1), (await CheckAsync("ma-1"), (await FindAsync()).ExistingDocuments));
    }

    /// <summary>HIS đã ghi mà phần mềm không nhận được trả lời: báo mất kết nối, nhưng hỏi lại thì thấy bản đó, cả lúc này lẫn khi HIS chạy lại bình thường.</summary>
    [Fact]
    public async Task LostReply_KeepsTheAttachment_WhileSayingTheConnectionWasLost()
    {
        _his.Simulation = EmrSimulation.LostReply;

        Assert.Equal(
            new EmrWriteResult(EmrWriteStatus.Unavailable, "mất kết nối trước khi HIS trả lời, giả lập", EmrFault.Temporary), await AttachAsync("ma-1"));
        Assert.Equal((EmrCheckStatus.Attached, 1), (await CheckAsync("ma-1"), (await FindAsync()).ExistingDocuments));

        _his.Simulation = EmrSimulation.Normal;
        Assert.Equal((EmrCheckStatus.Attached, 1), (await CheckAsync("ma-1"), (await FindAsync()).ExistingDocuments));
    }

    /// <summary>
    /// Chỉ đếm file cùng lượt tiếp nhận, cùng loại tài liệu và cùng vị trí; chưa có file nào thì trả 0, không phải chưa biết (chưa biết thì không
    /// tự gửi).
    /// </summary>
    [Fact]
    public async Task ExistingDocuments_CountsItsOwnFiles_PerVisitDocumentTypeAndFolder()
    {
        await AttachAsync("ma-1", "TN-0001", "1");
        await AttachAsync("ma-2", "TN-0001", "1");
        await AttachAsync("ma-3", "TN-0001", "2");
        await AttachAsync("ma-4", "TN-0002", "1");
        await AttachAsync("ma-5", "TN-0001", "1", "12");

        async Task<int?> CountAsync(string encounterNo, string documentTypeId, string folderId = "11") =>
            (await FindAsync(encounterNo, documentTypeId, folderId)).ExistingDocuments;
        Assert.Equal((2, 1, 1), (await CountAsync("TN-0001", "1"), await CountAsync("TN-0001", "2"), await CountAsync("TN-0002", "1")));
        Assert.Equal((1, 0), (await CountAsync("TN-0001", "1", "12"), await CountAsync("TN-0001", "2", "12")));
        Assert.Equal((0, 0), (await CountAsync("TN-0002", "2"), await CountAsync("TN-0003", "1")));
        Assert.Equal((EmrCheckStatus.Attached, EmrCheckStatus.NotAttached), (await CheckAsync("ma-4", "TN-0002"), await CheckAsync("ma-4")));
    }

    /// <summary>Hàng tự gửi chạy cùng lúc với nhiều người gửi tay: không mất bản nào.</summary>
    [Fact]
    public async Task SendersAtTheSameTime_LoseNothing()
    {
        const int count = 50_000;
        Parallel.For(0, count, i => _ = AttachAsync(i.ToString(CultureInfo.InvariantCulture)));

        Assert.Equal(count, (await FindAsync()).ExistingDocuments);
    }
}
