using Consent.Api.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Settings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Consent.Api.Controllers;

/// <summary>Tính năng tích hợp đang bật, để giao diện ẩn/hiện phần tương ứng. Chỉ cần đăng nhập.</summary>
[ApiController]
[Route("api/v1/features")]
[Produces("application/json")]
public sealed class FeaturesController(
    IHisGateway his,
    IPatientSource patientSource,
    IDepartmentSource departmentSource,
    IEmrGateway emr,
    IOptions<SigningModeFingerprintOptions> signingFingerprint) : ControllerBase
{
    // Ký số SmartCA tạm hoãn (chưa tích hợp); khi tích hợp, cờ này sẽ lấy từ cấu hình như HIS.
    [HttpGet]
    [AllowSampleUnit]
    public async Task<FeaturesResponse> Get([FromServices] ConsentFormService consentForms, CancellationToken cancellationToken) =>
        new(
            his.IsEnabled,
            SmartCa: false,
            PatientSource: patientSource.IsEnabled,
            DepartmentsFromHis: departmentSource.IsEnabled,
            SigningFingerprint: signingFingerprint.Value.Enabled,
            EmrFiling: emr.Target is not null,
            InpatientForms: await consentForms.UsesInpatientFormsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Quản trị đã bật nhập liệu bằng giọng nói tiếng Việt chưa (quyết định 136; mặc định tắt). Tách khỏi <see cref="Get"/> vì quản
    /// trị đổi được lúc nhân viên đang làm việc, giao diện hỏi lại riêng.
    /// Tài khoản đơn vị gửi mẫu (bên ngoài bệnh viện) không gọi được: nhập bằng giọng nói chỉ dành cho nhân viên.
    /// </summary>
    [HttpGet("dictation")]
    public async Task<DictationFeatureResponse> GetDictation(
        [FromServices] DictationSettingsService dictation, CancellationToken cancellationToken) =>
        new(await dictation.IsEnabledAsync(cancellationToken).ConfigureAwait(false));
}

public sealed record DictationFeatureResponse(bool Enabled);

/// <param name="His">Đã kết nối HIS: tra cứu khi quét CCCD và đối chiếu khi lưu hồ sơ.</param>
/// <param name="SmartCa">Đã tích hợp ký số VNPT SmartCA.</param>
/// <param name="PatientSource">Đã cấu hình nguồn thông tin người bệnh (API thông tin người bệnh): lấy thông tin theo mã người bệnh hoặc CCCD.</param>
/// <param name="DepartmentsFromHis">Danh mục khoa/phòng lấy từ HIS (quyết định 42): không thêm, sửa, xóa trong phần mềm.</param>
/// <param name="SigningFingerprint">
/// Máy chủ đã bật điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132): hộp "Chuyển sang chế độ ký" hiện dòng kiểm tra
/// máy đọc vân tay. Không cho biết gì về công tắc điểm chỉ của kiosk.
/// </param>
/// <param name="EmrFiling">Máy chủ đã cấu hình HIS để đẩy PDF phiếu đã ký (quyết định 196): hiện trang Đẩy lên HIS, Nơi lưu trên HIS.</param>
/// <param name="InpatientForms">
/// Người dùng xem được phiếu, và mẫu giấy cam kết nhập viện nội trú đã phát hành cho khoa của mình hoặc đang có giấy này để xem (quyết
/// định 202): hiện menu Nội trú.
/// </param>
public sealed record FeaturesResponse(
    bool His,
    bool SmartCa,
    bool PatientSource = false,
    bool DepartmentsFromHis = false,
    bool SigningFingerprint = false,
    bool EmrFiling = false,
    bool InpatientForms = false);
