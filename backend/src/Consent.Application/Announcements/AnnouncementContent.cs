using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Consent.Application.Announcements;

public enum AnnouncementBlockType
{
    Paragraph,
    Heading,
    Bullet,
    Image,
}

public enum AnnouncementAlign
{
    Left,
    Center,
}

/// <summary>Màu chữ cho chọn (khóa, giao diện quy ra mã màu đủ tương phản).</summary>
public enum AnnouncementColor
{
    Red,
    Orange,
    Green,
    Blue,
    Purple,
    Pink,
    Gray,
}

public enum AnnouncementTextSize
{
    Small,
    Large,
    Huge,
}

public enum AnnouncementImageWidth
{
    Small,
    Medium,
    Full,
}

/// <summary>Một đoạn chữ cùng kiểu trong một dòng.</summary>
public sealed record AnnouncementRun(
    string Text, bool Bold = false, bool Italic = false, bool Underline = false, AnnouncementColor? Color = null, AnnouncementTextSize? Size = null);

/// <summary>Một dòng chữ (đoạn, tiêu đề nhỏ, gạch đầu dòng) hoặc một hình.</summary>
public sealed record AnnouncementBlock(
    AnnouncementBlockType Type,
    AnnouncementAlign Align = AnnouncementAlign.Left,
    IReadOnlyList<AnnouncementRun>? Runs = null,
    Guid? ImageId = null,
    AnnouncementImageWidth? Width = null);

/// <summary>
/// Kiểm tra và chuẩn hóa nội dung thông báo. Chỉ có chữ và các kiểu trong danh sách cố định nên không có đường nào đưa mã HTML, script
/// hay liên kết vào trình duyệt của người khác.
/// </summary>
public static class AnnouncementContent
{
    public const int MaxBlocks = 200;
    public const int MaxRunsPerBlock = 200;
    public const int MaxTextLength = 10_000;
    public const int MaxImages = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
    };

    public static string? Validate(IReadOnlyList<AnnouncementBlock>? blocks)
    {
        if (blocks is null || blocks.Count == 0)
        {
            return "Nhập nội dung thông báo.";
        }

        if (blocks.Count > MaxBlocks)
        {
            return $"Nội dung tối đa {MaxBlocks} dòng.";
        }

        var length = 0;
        var images = 0;
        foreach (var block in blocks)
        {
            if (block is null || !Enum.IsDefined(block.Type) || !Enum.IsDefined(block.Align) || block.Width is { } w && !Enum.IsDefined(w))
            {
                return "Nội dung thông báo không hợp lệ.";
            }

            if (block.Type == AnnouncementBlockType.Image)
            {
                if (block.ImageId is not { } id || id == Guid.Empty)
                {
                    return "Hình trong thông báo chưa tải lên xong.";
                }

                images++;
                continue;
            }

            if (block.Runs is { Count: > MaxRunsPerBlock })
            {
                return "Một dòng có quá nhiều đoạn chữ khác kiểu.";
            }

            foreach (var run in block.Runs ?? [])
            {
                if (run?.Text is null
                    || run.Color is { } c && !Enum.IsDefined(c)
                    || run.Size is { } s && !Enum.IsDefined(s))
                {
                    return "Nội dung thông báo không hợp lệ.";
                }

                length += run.Text.Length;
            }
        }

        return length > MaxTextLength ? $"Nội dung tối đa {MaxTextLength:N0} ký tự.".Replace(',', '.')
            : images > MaxImages ? $"Mỗi thông báo tối đa {MaxImages} hình."
            : images == 0 && blocks.All(b => (b.Runs ?? []).All(r => string.IsNullOrWhiteSpace(r.Text))) ? "Nhập nội dung thông báo."
            : null;
    }

    /// <summary>JSON lưu CSDL: hình không kèm chữ, dòng chữ không kèm hình, bỏ ký tự điều khiển và đoạn rỗng.</summary>
    public static string Serialize(IReadOnlyList<AnnouncementBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        return JsonSerializer.Serialize(
            blocks.Select(b => b.Type == AnnouncementBlockType.Image
                ? new AnnouncementBlock(b.Type, b.Align, ImageId: b.ImageId, Width: b.Width ?? AnnouncementImageWidth.Full)
                : new AnnouncementBlock(b.Type, b.Align, [.. (b.Runs ?? [])
                    .Select(r => r with { Text = new string([.. r.Text.Select(ch => ch is '\n' or '\r' or '\t' ? ' ' : ch).Where(ch => !char.IsControl(ch))]) })
                    .Where(r => r.Text.Length > 0)])),
            Json);
    }

    public static IReadOnlyList<AnnouncementBlock> Deserialize(string json) =>
        JsonSerializer.Deserialize<IReadOnlyList<AnnouncementBlock>>(json, Json) ?? [];

    public static IReadOnlyList<Guid> ImageIds(IEnumerable<AnnouncementBlock> blocks) =>
        [.. blocks.Where(b => b.Type == AnnouncementBlockType.Image && b.ImageId is not null).Select(b => b.ImageId!.Value).Distinct()];
}
