using Consent.Api.Infrastructure;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Consent.Api.Controllers;

/// <summary>Tính năng tích hợp đang bật, để giao diện ẩn/hiện phần tương ứng. Chỉ cần đăng nhập.</summary>
[ApiController]
[Route("api/v1/features")]
[Produces("application/json")]
[AllowSampleUnit]
public sealed class FeaturesController(
    IHisGateway his,
    IPatientSource patientSource,
    IDepartmentSource departmentSource,
    IOptions<SigningModeFingerprintOptions> signingFingerprint) : ControllerBase
{
    // Ký số SmartCA tạm hoãn (chưa tích hợp); khi tích hợp, cờ này sẽ lấy từ cấu hình như HIS.
    [HttpGet]
    public FeaturesResponse Get() =>
        new(
            his.IsEnabled,
            SmartCa: false,
            PatientSource: patientSource.IsEnabled,
            DepartmentsFromHis: departmentSource.IsEnabled,
            SigningFingerprint: signingFingerprint.Value.Enabled);
}

/// <param name="His">Đã kết nối HIS: tra cứu khi quét CCCD và đối chiếu khi lưu hồ sơ.</param>
/// <param name="SmartCa">Đã tích hợp ký số VNPT SmartCA.</param>
/// <param name="PatientSource">Đã cấu hình nguồn thông tin người bệnh (API thông tin người bệnh): lấy thông tin theo mã người bệnh hoặc CCCD.</param>
/// <param name="DepartmentsFromHis">Danh mục khoa/phòng lấy từ HIS (quyết định 42): không thêm, sửa, xóa trong phần mềm.</param>
/// <param name="SigningFingerprint">
/// Máy chủ đã bật điểm chỉ ở chế độ ký trên máy của nhân viên (quyết định 132): hộp "Chuyển sang chế độ ký" hiện dòng kiểm tra
/// máy đọc vân tay. Không cho biết gì về công tắc điểm chỉ của kiosk.
/// </param>
public sealed record FeaturesResponse(
    bool His, bool SmartCa, bool PatientSource = false, bool DepartmentsFromHis = false, bool SigningFingerprint = false);
