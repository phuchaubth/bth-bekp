using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Meetings;

/// <summary>
/// File đính kèm của cuộc họp (quyết định 85c): tài liệu kèm biên bản (<see cref="TaskId"/> trống) hoặc file của một việc giao sau họp
/// (báo cáo kết quả, tài liệu tham khảo). Nội dung lưu mã hóa trong kho tài liệu (<see cref="StorageKey"/>), không lưu trong CSDL.
/// </summary>
public sealed class MeetingFile : Entity, IAuditableEntity
{
    /// <summary>Số file tối đa kèm biên bản của một cuộc họp.</summary>
    public const int MaxMinutesFiles = 20;

    /// <summary>Số file tối đa của một việc.</summary>
    public const int MaxTaskFiles = 10;

    public const int StorageKeyMaxLength = 400;

    private MeetingFile(Guid id)
        : base(id)
    {
    }

    public Guid MeetingId { get; private set; }

    public Guid? TaskId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; } = string.Empty;

    public Guid UploadedByUserId { get; private set; }

    public string UploadedByName { get; private set; } = string.Empty;

    public DateTimeOffset UploadedAtUtc { get; private set; }

    public static MeetingFile Create(
        Guid meetingId, Guid? taskId, string fileName, long sizeBytes, string storageKey, MeetingActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        var name = MeetingFileTypes.CheckName(fileName);
        return new MeetingFile(Guid.CreateVersion7())
        {
            MeetingId = meetingId,
            TaskId = taskId,
            FileName = name,
            ContentType = MeetingFileTypes.ContentTypeOf(name),
            SizeBytes = sizeBytes,
            StorageKey = storageKey,
            UploadedByUserId = by.UserId,
            UploadedByName = PersonnelText.Clip(by.Name, Meeting.NameMaxLength),
            UploadedAtUtc = nowUtc,
        };
    }
}

/// <summary>
/// Lượt tải file lên theo từng phần (mỗi phần tối đa <see cref="ChunkBytes"/>), để mỗi yêu cầu nhỏ hơn giới hạn 2 MB của máy chủ web
/// mà file vẫn tới <see cref="MeetingFileTypes.MaxBytes"/>. Chỉ người bắt đầu tải được gửi tiếp; tải xong thì ghép, kiểm tra loại file
/// rồi lưu mã hóa; lượt tải bỏ dở quá một ngày bị xóa.
/// </summary>
public sealed class MeetingUpload : Entity
{
    /// <summary>Mỗi phần 768 KB: sau khi mã hóa Base64 trong JSON vẫn dưới 1,1 MB.</summary>
    public const int ChunkBytes = 768 * 1024;

    /// <summary>Lượt tải bỏ dở quá thời gian này thì bị xóa.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// Số lượt tải dở tối đa của một người (tối đa 50 MB chờ ghép trong CSDL); bắt đầu lượt mới thì lượt cũ nhất vượt số này bị bỏ.
    /// </summary>
    public const int MaxOpenPerUser = 5;

    private MeetingUpload(Guid id)
        : base(id)
    {
    }

    public Guid MeetingId { get; private set; }

    public Guid? TaskId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public int ChunkCount { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Bắt đầu tải: tên có đuôi được nhận, kích thước từ 1 byte đến <see cref="MeetingFileTypes.MaxBytes"/>.</summary>
    public static MeetingUpload Start(Guid meetingId, Guid? taskId, string? fileName, long sizeBytes, Guid userId, DateTimeOffset nowUtc)
    {
        var name = MeetingFileTypes.CheckName(fileName);
        if (sizeBytes <= 0)
        {
            throw new DomainException("File rỗng.");
        }

        if (sizeBytes > MeetingFileTypes.MaxBytes)
        {
            throw new DomainException($"File tối đa {MeetingFileTypes.MaxBytes / (1024 * 1024)} MB.");
        }

        return new MeetingUpload(Guid.CreateVersion7())
        {
            MeetingId = meetingId,
            TaskId = taskId,
            FileName = name,
            SizeBytes = sizeBytes,
            ChunkCount = (int)((sizeBytes + ChunkBytes - 1) / ChunkBytes),
            UserId = userId,
            CreatedAtUtc = nowUtc,
        };
    }

    public bool IsExpired(DateTimeOffset nowUtc) => nowUtc - CreatedAtUtc > Lifetime;

    /// <summary>Số byte đúng của phần thứ <paramref name="index"/> (phần cuối có thể ngắn hơn).</summary>
    public int ExpectedChunkBytes(int index)
    {
        if (index < 0 || index >= ChunkCount)
        {
            throw new DomainException("Phần file không hợp lệ.");
        }

        return index < ChunkCount - 1 ? ChunkBytes : (int)(SizeBytes - ((long)ChunkBytes * (ChunkCount - 1)));
    }

    /// <summary>Kiểm tra một phần trước khi lưu.</summary>
    public void CheckChunk(int index, int length)
    {
        if (length != ExpectedChunkBytes(index))
        {
            throw new DomainException("Phần file không đúng kích thước: tải lại file.");
        }
    }
}

/// <summary>Một phần của lượt tải file.</summary>
public sealed class MeetingUploadChunk : Entity
{
    private MeetingUploadChunk(Guid id)
        : base(id)
    {
    }

    public Guid UploadId { get; private set; }

    public int Index { get; private set; }

    public byte[] Content { get; private set; } = [];

    public static MeetingUploadChunk Create(MeetingUpload upload, int index, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(content);
        upload.CheckChunk(index, content.Length);
        return new MeetingUploadChunk(Guid.CreateVersion7()) { UploadId = upload.Id, Index = index, Content = content };
    }
}

/// <summary>
/// Loại file nhận đính kèm: PDF, Word, Excel, PowerPoint (cả bản cũ .doc, .xls, .ppt), ảnh JPG, PNG; tối đa 10 MB. Kiểm tra cả đuôi tên
/// file và chữ ký đầu file (file đổi đuôi, file chạy được bị từ chối).
/// </summary>
public static class MeetingFileTypes
{
    public const long MaxBytes = 10L * 1024 * 1024;

    public const int NameMaxLength = 200;

    public const string AcceptedText = "PDF, Word, Excel, PowerPoint, ảnh JPG, PNG";

    private static readonly byte[] Pdf = "%PDF"u8.ToArray();
    private static readonly byte[] Zip = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] Ole = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly Dictionary<string, (string ContentType, byte[] Signature)> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = ("application/pdf", Pdf),
        [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", Zip),
        [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Zip),
        [".pptx"] = ("application/vnd.openxmlformats-officedocument.presentationml.presentation", Zip),
        [".doc"] = ("application/msword", Ole),
        [".xls"] = ("application/vnd.ms-excel", Ole),
        [".ppt"] = ("application/vnd.ms-powerpoint", Ole),
        [".jpg"] = ("image/jpeg", Jpeg),
        [".jpeg"] = ("image/jpeg", Jpeg),
        [".png"] = ("image/png", Png),
    };

    /// <summary>Tên file hợp lệ (bỏ khoảng trắng hai đầu): không đường dẫn, không ký tự điều khiển, đuôi được nhận.</summary>
    public static string CheckName(string? fileName)
    {
        var name = PersonnelText.Optional(fileName, NameMaxLength, "Tên file") ?? throw new DomainException("Chọn file.");
        if (name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
        {
            throw new DomainException("Tên file có ký tự không hợp lệ.");
        }

        if (!Types.ContainsKey(Extension(name)))
        {
            throw new DomainException($"Chỉ nhận file {AcceptedText}.");
        }

        return name;
    }

    public static string ContentTypeOf(string fileName) =>
        Types.TryGetValue(Extension(fileName), out var type) ? type.ContentType : "application/octet-stream";

    /// <summary>Nội dung có chữ ký đầu file đúng với đuôi tên file.</summary>
    public static bool Matches(string fileName, ReadOnlySpan<byte> content) =>
        Types.TryGetValue(Extension(fileName), out var type) && content.StartsWith(type.Signature);

    private static string Extension(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot <= 0 || dot == fileName.Length - 1 ? string.Empty : fileName[dot..];
    }
}
