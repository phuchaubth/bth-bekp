using Microsoft.Extensions.Options;

namespace Consent.Infrastructure.Emr;

/// <summary>Kiểm tra cấu hình <c>EmrSend</c> lúc khởi động; câu báo không ghi giá trị vì chuỗi kết nối có mật khẩu.</summary>
/// <param name="environmentLabel">Nhãn môi trường của máy chủ (<c>App:EnvironmentLabel</c>); trống là máy chủ chạy thật.</param>
internal sealed class EmrSendOptionsValidator(string? environmentLabel) : IValidateOptions<EmrSendOptions>
{
    public ValidateOptionsResult Validate(string? name, EmrSendOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Target is null)
        {
            // Chức năng tắt: không xét các biến EmrSend__* còn sót của bản cũ (quyết định 113), máy chủ vẫn khởi động.
            return ValidateOptionsResult.Success;
        }

        var errors = new List<string>();
        void Require(bool valid, string message)
        {
            if (!valid)
            {
                errors.Add(message);
            }
        }

        Require(
            options.FitsEnvironment(environmentLabel),
            "EmrSend__Target không khớp môi trường: Simulated, Test chỉ dùng ở máy chủ kiểm thử (có App__EnvironmentLabel); Production chỉ dùng ở máy chủ chạy thật.");
        Require(options.HasValidTimeout, "EmrSend__TimeoutSeconds nhận từ 5 đến 120 giây.");
        if (options.IsReal)
        {
            var missing = options.Missing;
            if (missing.Count > 0)
            {
                errors.Add("Cấu hình đẩy PDF lên HIS còn thiếu: " + string.Join(", ", missing) + ".");
            }
            else
            {
                Require(options.HasValidConnectionString, "EmrSend__ConnectionString không đúng cú pháp chuỗi kết nối SQL Server.");
                Require(
                    options.HasValidCatalogQueries,
                    "EmrSend__DocumentTypeQuery, EmrSend__FolderQuery phải là một câu SELECT (hoặc WITH … SELECT), không có dấu ';' giữa câu.");
                Require(
                    options.HasValidRecordQuery,
                    "EmrSend__RecordQuery phải là một câu SELECT (hoặc WITH … SELECT) dùng @EncounterNo và @PatientCode, không có dấu ';' giữa câu.");
                Require(
                    options.HasValidAttachedQuery,
                    "EmrSend__AttachedQuery phải là một câu SELECT (hoặc WITH … SELECT) dùng @AttachmentId, không có dấu ';' giữa câu.");
                Require(
                    options.HasValidInsertCommand,
                    "EmrSend__InsertCommand phải là một câu INSERT dùng ít nhất @AttachmentId, @EncounterId và @FilePath, không có dấu ';' giữa câu.");
                Require(
                    options.HasValidUrls,
                    "EmrSend__LoginUrl, EmrSend__UploadUrl phải là địa chỉ HTTPS, không chứa tài khoản (HTTP chỉ khi cùng máy, hoặc bật EmrSend__AllowInsecureHttp khi dịch vụ HIS trong mạng nội bộ chưa có HTTPS).");
            }
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
