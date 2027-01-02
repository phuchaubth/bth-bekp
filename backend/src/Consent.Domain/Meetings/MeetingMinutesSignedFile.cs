using Consent.Domain.Common;

namespace Consent.Domain.Meetings;

/// <summary>
/// Bản PDF biên bản đã ký số (quyết định 96): thư ký ký khi gửi duyệt, chủ trì ký tiếp trên chính bản đó khi duyệt. Giữ vị trí ô ký của chủ
/// trì (tính lúc dựng PDF) để ký đúng chỗ. Mỗi biên bản một bản; bỏ khi chủ trì trả lại hoặc mở lại biên bản.
/// </summary>
public sealed class MeetingMinutesSignedFile : Entity
{
    /// <summary>Bản PDF ký số tối đa 20 MB (biên bản dài vài chục trang vẫn dưới 1 MB).</summary>
    public const int MaxBytes = 20 * 1024 * 1024;

    private MeetingMinutesSignedFile(Guid id)
        : base(id)
    {
    }

    public Guid MinutesId { get; private set; }

    public byte[] Content { get; private set; } = [];

    /// <summary>Ô ký của chủ trì: trang (từ 1), tọa độ góc dưới trái, rộng, cao (điểm PDF, gốc ở góc dưới trái trang).</summary>
    public int ChairPage { get; private set; }

    public int ChairX { get; private set; }

    public int ChairY { get; private set; }

    public int ChairWidth { get; private set; }

    public int ChairHeight { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public SignatureBox ChairBox => new(ChairPage, ChairX, ChairY, ChairWidth, ChairHeight);

    public static MeetingMinutesSignedFile Create(Guid minutesId, byte[] content, SignatureBox chairBox, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(chairBox);
        var file = new MeetingMinutesSignedFile(Guid.CreateVersion7())
        {
            MinutesId = minutesId,
            ChairPage = chairBox.Page,
            ChairX = chairBox.X,
            ChairY = chairBox.Y,
            ChairWidth = chairBox.Width,
            ChairHeight = chairBox.Height,
        };
        file.Replace(content, nowUtc);
        return file;
    }

    /// <summary>Ký lại từ đầu (thư ký gửi duyệt lại): bản mới và ô ký của chủ trì theo bản in mới.</summary>
    public void Restart(byte[] content, SignatureBox chairBox, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(chairBox);
        Replace(content, nowUtc);
        (ChairPage, ChairX, ChairY, ChairWidth, ChairHeight) = (chairBox.Page, chairBox.X, chairBox.Y, chairBox.Width, chairBox.Height);
    }

    /// <summary>Thay bằng bản đã ký thêm chữ ký mới.</summary>
    public void Replace(byte[] content, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length is 0 or > MaxBytes || !content.AsSpan().StartsWith("%PDF"u8))
        {
            throw new DomainException("Bản ký số nhận về không phải file PDF hợp lệ.");
        }

        Content = content;
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>Ô đặt chữ ký số trên PDF: trang (từ 1), góc dưới trái (x, y), rộng, cao, đơn vị điểm PDF (1/72 inch), gốc ở góc dưới trái trang.</summary>
public sealed record SignatureBox(int Page, int X, int Y, int Width, int Height);
