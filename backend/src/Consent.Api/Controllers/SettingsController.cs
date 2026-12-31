using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.ConsentForms;
using Consent.Application.Kiosk;
using Consent.Application.Chat;
using Consent.Application.Emr;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Settings;
using Consent.Application.SigningTimes;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>Cấu hình hệ thống (màn hình 19). Không có bí mật nào được trả về hay nhận qua API này.</summary>
[ApiController]
[Route("api/v1/settings")]
[Produces("application/json")]
public sealed class SettingsController(
    SettingsService settings,
    KioskSettingsService kioskSettings,
    EncounterSettingsService encounterSettings,
    DictationSettingsService dictationSettings,
    AssessmentSettingsService assessmentSettings,
    ChatSettingsService chatSettings,
    FestiveThemeService festiveThemes,
    FormInheritanceService formInheritance,
    SigningTimeSettingsService signingTimeSettings,
    ExaminationAlertSettingsService examinationAlerts,
    NurseAssessmentAlertSettingsService nurseAlerts,
    EmrSettingsService emrSettings,
    NetworkAccessService networkAccess,
    RemoteAccessRequestService remoteAccess) : ControllerBase
{
    /// <summary>
    /// Truy cập theo mạng (quyết định 80): các dải địa chỉ mạng của bệnh viện, đang giới hạn hay không, địa chỉ máy đang mở trang (máy
    /// chủ thấy) và địa chỉ đó có thuộc các dải không.
    /// </summary>
    [HttpGet("network-access")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<NetworkAccessSettingsDto> GetNetworkAccess(CancellationToken cancellationToken) =>
        networkAccess.GetSettingsAsync(cancellationToken);

    /// <summary>
    /// Lưu các dải và bật/tắt giới hạn, có hiệu lực ngay. Bật (hoặc sửa dải khi đang bật) phải làm trên máy có địa chỉ thuộc các dải
    /// vừa nhập.
    /// </summary>
    [HttpPut("network-access")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateNetworkAccess(UpdateNetworkAccessRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await networkAccess.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Yêu cầu dùng từ ngoài mạng bệnh viện (quyết định 92): chờ duyệt, đang được dùng, đã xử lý gần đây.</summary>
    [HttpGet("remote-access-requests")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<RemoteAccessRequestListDto> ListRemoteAccessRequests(CancellationToken cancellationToken) =>
        remoteAccess.ListAsync(cancellationToken);

    /// <summary>Số yêu cầu dùng từ ngoài đang chờ duyệt (số trên menu Cấu hình hệ thống).</summary>
    [HttpGet("remote-access-requests/pending-count")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> CountRemoteAccessRequests(CancellationToken cancellationToken) =>
        Ok(new { count = await remoteAccess.CountPendingAsync(cancellationToken).ConfigureAwait(false) });

    /// <summary>Duyệt: tài khoản đó dùng được từ địa chỉ đã gửi trong số giờ đã chọn (1–720).</summary>
    [HttpPost("remote-access-requests/{id:guid}/approve")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> ApproveRemoteAccessRequest(Guid id, ApproveRemoteAccessRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await remoteAccess.ApproveAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Không duyệt yêu cầu đang chờ.</summary>
    [HttpPost("remote-access-requests/{id:guid}/reject")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> RejectRemoteAccessRequest(Guid id, DecideRemoteAccessRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await remoteAccess.RejectAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Thu hồi yêu cầu đã duyệt còn hạn, có hiệu lực ngay.</summary>
    [HttpPost("remote-access-requests/{id:guid}/revoke")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> RevokeRemoteAccessRequest(Guid id, DecideRemoteAccessRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await remoteAccess.RevokeAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Kế thừa phiếu lần trước (quyết định 27): số ngày được kế thừa (0 = tắt).</summary>
    [HttpGet("form-inheritance")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<FormInheritanceSettingsDto> GetFormInheritance(CancellationToken cancellationToken) =>
        formInheritance.GetAsync(cancellationToken);

    /// <summary>Đặt số ngày được kế thừa phiếu lần trước (0–365, 0 = tắt), có hiệu lực ngay cho phiếu lập sau đó.</summary>
    [HttpPut("form-inheritance")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateFormInheritance(UpdateFormInheritanceRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await formInheritance.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Hạn ký của nhân viên và thời gian lùi tối đa khi đề xuất giờ ký, tính bằng phút (quyết định 178; 0 = không giới hạn).</summary>
    [HttpGet("signing-times")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<SigningTimeSettingsDto> GetSigningTimes(CancellationToken cancellationToken) =>
        signingTimeSettings.GetAsync(cancellationToken);

    [HttpPut("signing-times")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateSigningTimes(
        UpdateSigningTimeSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await signingTimeSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181): tham số, lần hỏi HIS gần nhất, bác sĩ chưa khai mã HIS.</summary>
    [HttpGet("examination-alerts")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<Consent.Application.OutpatientAssessments.ExaminationAlertSettingsDto> GetExaminationAlerts(CancellationToken cancellationToken) =>
        examinationAlerts.GetAsync(cancellationToken);

    [HttpPut("examination-alerts")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateExaminationAlerts(
        Consent.Application.OutpatientAssessments.UpdateExaminationAlertSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await examinationAlerts.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Nhắc điều dưỡng về phiếu nhận định chưa ký, chưa lập (quyết định 184).</summary>
    [HttpGet("nurse-assessment-alerts")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<NurseAssessmentAlertSettingsDto> GetNurseAssessmentAlerts(CancellationToken cancellationToken) => nurseAlerts.GetAsync(cancellationToken);

    [HttpPut("nurse-assessment-alerts")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateNurseAssessmentAlerts(
        UpdateNurseAssessmentAlertSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await nurseAlerts.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Gắn phiếu với lượt tiếp nhận HIS khi ký hoàn tất (quyết định 25): đang bật hay tắt, bật được không.</summary>
    [HttpGet("encounters")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<EncounterSettingsDto> GetEncounters(CancellationToken cancellationToken) => encounterSettings.GetAsync(cancellationToken);

    /// <summary>Bật/tắt bắt buộc chọn lượt tiếp nhận, có hiệu lực ngay (HIS lỗi thì tắt để nhân viên hoàn tất tiếp).</summary>
    [HttpPut("encounters")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateEncounters(UpdateEncounterSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await encounterSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Nhập liệu bằng giọng nói tiếng Việt (quyết định 136): đang bật hay tắt. Mặc định tắt.</summary>
    [HttpGet("dictation")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<DictationSettingsDto> GetDictation(CancellationToken cancellationToken) => dictationSettings.GetAsync(cancellationToken);

    /// <summary>Bật/tắt nhập liệu bằng giọng nói; máy đang mở phần mềm thấy thay đổi sau khi tải lại trang.</summary>
    [HttpPut("dictation")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateDictation(UpdateDictationSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await dictationSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Đẩy PDF phiếu đã ký lên HIS (quyết định 196, 206): máy chủ đang nối tới HIS nào, công tắc, tham số tự gửi. Mặc định tắt.</summary>
    [HttpGet("emr")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<EmrSettingsDto> GetEmr(CancellationToken cancellationToken) => emrSettings.GetAsync(cancellationToken);

    /// <summary>Bật/tắt đẩy PDF lên HIS, có hiệu lực ngay; máy chủ chưa cấu hình HIS thì không bật được (<c>422</c>).</summary>
    [HttpPut("emr")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateEmr(UpdateEmrSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await emrSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chọn tình huống cho HIS giả lập diễn (không trả lời, thiếu quyền…) để chạy thử; nối HIS thật thì từ chối (<c>422</c>).</summary>
    [HttpPut("emr/simulation")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> SetEmrSimulation(SetEmrSimulationRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await emrSettings.SimulateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Phiếu nhận định ngoại trú (quyết định 141): số tháng tuổi phân nhóm bệnh nhi và người lớn.</summary>
    [HttpGet("outpatient-assessments")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<AssessmentSettingsDto> GetAssessmentSettings(CancellationToken cancellationToken) =>
        assessmentSettings.GetAsync(cancellationToken);

    /// <summary>Đặt số tháng tuổi phân nhóm (12–252) và số ngày kế thừa phiếu lần trước (0–3650, bỏ trống thì giữ nguyên), quy định lập trễ, lập bù (quyết định 183).</summary>
    [HttpPut("outpatient-assessments")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateAssessmentSettings(UpdateAssessmentSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await assessmentSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Chat nội bộ (quyết định 145): bật/tắt, số ngày lưu tin, tên miền email Teams. Mặc định tắt.</summary>
    [HttpGet("chat")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<ChatSettingsDto> GetChat(CancellationToken cancellationToken) => chatSettings.GetAsync(cancellationToken);

    [HttpPut("chat")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateChat(UpdateChatSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chatSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Giao diện theo dịp lễ, kỷ niệm (quyết định 159): bật/tắt, từng dịp và số ngày trước/sau, ngày thành lập bệnh viện.</summary>
    [HttpGet("festive")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<FestiveSettingsDto> GetFestive(CancellationToken cancellationToken) => festiveThemes.GetAsync(cancellationToken);

    [HttpPut("festive")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateFestive(UpdateFestiveSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await festiveThemes.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Các mẫu người bệnh tự làm trên kiosk (quyết định 24), theo thứ tự làm.</summary>
    [HttpGet("kiosk")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<KioskSettingsDto> GetKiosk(CancellationToken cancellationToken) => kioskSettings.GetAsync(cancellationToken);

    /// <summary>Chọn mẫu cho kiosk: chỉ mẫu đang dùng, đã phát hành, người bệnh tự trả lời được.</summary>
    [HttpPut("kiosk")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateKiosk(UpdateKioskSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await kioskSettings.UpdateAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpGet]
    [HasPermission(Permissions.SettingsManage)]
    public Task<SystemSettingsDto> Get(CancellationToken cancellationToken) => settings.GetAsync(cancellationToken);

    /// <summary>Tên đơn vị in trên PDF (áp dụng cho phiếu in sau khi lưu; PDF đã ký giữ nguyên).</summary>
    [HttpPut("hospital")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateHospital(UpdateHospitalSettingsRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.UpdateHospitalAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Ảnh logo đang dùng (để xem trước). Chưa có logo → 404.</summary>
    [HttpGet("logo")]
    [HasPermission(Permissions.SettingsManage)]
    [Produces("image/png", "image/jpeg")]
    public async Task<IActionResult> GetLogo(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return await settings.ResolveLogoAsync(cancellationToken).ConfigureAwait(false) is { } logo
            ? File(logo.Content, logo.ContentType)
            : NotFound();
    }

    /// <summary>Tải lên hoặc thay logo in ở đầu phiếu (PNG/JPG, tối đa 1 MB). PDF đã ký giữ nguyên.</summary>
    [HttpPut("logo")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UploadLogo(UploadLogoRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.UploadLogoAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Tải lên hoặc thay ảnh khung chữ ký (PNG/JPG, tối đa 1 MB): nền thiết kế của bệnh viện quanh khung ký trên màn hình.
    /// Xem ảnh đang dùng ở <c>GET /api/v1/branding/signature-frame</c>.
    /// </summary>
    [HttpPut("signature-frame")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UploadSignatureFrame(UploadSignatureFrameRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await settings.UploadSignatureFrameAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Bỏ ảnh khung chữ ký: khung ký trở lại dạng mặc định.</summary>
    [HttpDelete("signature-frame")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<SystemSettingsDto> DeleteSignatureFrame(CancellationToken cancellationToken) =>
        settings.DeleteSignatureFrameAsync(cancellationToken);

    /// <summary>Bỏ logo: phiếu in sau đó không có logo.</summary>
    [HttpDelete("logo")]
    [HasPermission(Permissions.SettingsManage)]
    public Task<SystemSettingsDto> DeleteLogo(CancellationToken cancellationToken) => settings.DeleteLogoAsync(cancellationToken);
}
