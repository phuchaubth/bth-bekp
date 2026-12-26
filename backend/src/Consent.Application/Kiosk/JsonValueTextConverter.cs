using System.Text.Json;
using System.Text.Json.Serialization;

namespace Consent.Application.Kiosk;

/// <summary>
/// Đọc một giá trị JSON bất kỳ thành chuỗi: chuỗi JSON lấy nội dung, giá trị khác (số, true/false, mảng, đối tượng) lấy
/// nguyên văn JSON. Dùng cho trường máy chủ tự so từng chữ (tên ngón tay điểm chỉ, quyết định 130), để giá trị sai kiểu
/// cũng nhận lỗi của trường như giá trị sai chữ, không thành lỗi đọc dữ liệu gửi lên. Không tự kiểm tra giá trị.
/// </summary>
internal sealed class JsonValueTextConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        using var value = JsonDocument.ParseValue(ref reader);
        return value.RootElement.GetRawText();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value);
    }
}
