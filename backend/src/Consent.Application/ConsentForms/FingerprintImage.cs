using Consent.Shared;

namespace Consent.Application.ConsentForms;

/// <summary>
/// Kiểm tra ảnh điểm chỉ gửi từ kiosk (quyết định 130) hoặc từ màn hình ký trên máy của nhân viên (quyết định 132): PNG xám 8 bit (kiểu màu 0), không xen kẽ, đúng mã kiểm tra, mỗi
/// cạnh <see cref="MinSide"/>–<see cref="MaxSide"/> điểm ảnh, tối đa <see cref="MaxBytes"/> byte. Khác ảnh chữ ký: không cắt,
/// không tô màu, không đổi điểm ảnh nào; chỉ mã hóa lại để file lưu chỉ còn IHDR, IDAT, IEND (bỏ mọi dữ liệu kèm theo).
/// Ảnh gần như trắng hoặc gần như đen (máy đọc chưa lấy được dấu) bị từ chối để người bệnh lấy dấu lại.
/// Mọi lỗi định dạng trả một thông báo chung về ảnh điểm chỉ, không lộ thông báo của ảnh chữ ký.
/// </summary>
public static class FingerprintImage
{
    /// <summary>Tên trường trong lỗi 400 của API nộp phiếu kiosk và API ký trong phiên ký.</summary>
    public const string Field = "fingerprint.image";

    public const int MinSide = 100;

    public const int MaxSide = 1000;

    /// <summary>Dung lượng tối đa của file PNG (như ảnh chữ ký).</summary>
    public const int MaxBytes = SignatureImage.MaxBytes;

    /// <summary>Điểm ảnh tối hơn ngưỡng này (0 = đen, 255 = trắng) được tính là vân tay.</summary>
    public const int DarkThreshold = 128;

    /// <summary>Ít hơn tỉ lệ này (%) điểm ảnh là vân tay thì coi như chưa có dấu. Chỉnh lại khi chạy thử với máy đọc thật.</summary>
    public const int MinDarkPercent = 1;

    /// <summary>Nhiều hơn tỉ lệ này (%) điểm ảnh là vân tay thì coi như ảnh đen (ấn quá mạnh, ngón quá ướt hay máy đọc lỗi).</summary>
    public const int MaxDarkPercent = 95;

    public const string BlankCode = "consent_forms.fingerprint_blank";

    public const string MissingMessage = "Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại.";

    public const string InvalidMessage = "Ảnh điểm chỉ không hợp lệ.";

    public const string BlankMessage = "Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.";

    /// <summary>Ảnh Base64, có hoặc không có tiền tố <c>data:image/png;base64,</c>.</summary>
    public static Result<byte[]> Normalize(string? image)
    {
        if (string.IsNullOrWhiteSpace(image))
        {
            return Missing;
        }

        if (image.Length > PatientSignatureRequestValidator.MaxImageLength)
        {
            return Invalid;
        }

        return ConsentSigningService.DecodeImage(image) is { } png ? Normalize(png) : Invalid;
    }

    /// <summary>Kiểm tra file PNG; trả về PNG xám cùng điểm ảnh, chỉ gồm IHDR, IDAT, IEND.</summary>
    public static Result<byte[]> Normalize(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length == 0)
        {
            return Missing;
        }

        if (png.Length > MaxBytes)
        {
            return Invalid;
        }

        SignatureImage.PngData? data;
        try
        {
            data = SignatureImage.ReadPng(png, MaxSide, MaxSide, allowPalette: false, out _);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            return Invalid;
        }

        // Chỉ nhận ảnh xám 8 bit (một kênh, không bảng màu): RGB, có độ trong hay bảng màu đều bị từ chối.
        if (data is not { Channels: 1, Palette: null } || data.Width < MinSide || data.Height < MinSide)
        {
            return Invalid;
        }

        long dark = 0;
        foreach (var pixel in data.Pixels)
        {
            if (pixel < DarkThreshold)
            {
                dark++;
            }
        }

        long total = data.Pixels.Length;
        if (dark * 100 < total * MinDarkPercent || dark * 100 > total * MaxDarkPercent)
        {
            return Error.BusinessRule(BlankCode, BlankMessage);
        }

        return SignatureImage.EncodePng(data.Pixels, data.Width, 0, 0, data.Width, data.Height, colorType: 0, bytesPerPixel: 1);
    }

    private static Error Missing => Error.ValidationField(Field, MissingMessage);

    private static Error Invalid => Error.ValidationField(Field, InvalidMessage);
}
