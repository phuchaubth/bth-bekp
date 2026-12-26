using Consent.Domain.Common;
using Consent.Domain.Meetings;
using Consent.Domain.Personnel;

namespace Consent.Domain.Documents;

/// <summary>
/// File của hồ sơ trình ký (quyết định 93): bản thảo, bản đã ký ở một bước, bản ban hành. Nội dung lưu mã hóa trong kho tài liệu
/// (<see cref="StorageKey"/>), không lưu trong CSDL. Loại file, kích thước theo <see cref="MeetingFileTypes"/>.
/// </summary>
public sealed class DocFile : Entity, IAuditableEntity
{
    /// <summary>Số file tối đa của một hồ sơ (mọi loại, mọi lần trình).</summary>
    public const int MaxPerRequest = 60;

    public const int StorageKeyMaxLength = 400;

    private DocFile(Guid id)
        : base(id)
    {
    }

    public Guid RequestId { get; private set; }

    public DocFileKind Kind { get; private set; }

    /// <summary>Lần trình của file: bản thảo là lần trình sắp tới lúc tải lên; bản đã ký, bản ban hành là lần trình hiện tại.</summary>
    public int Round { get; private set; }

    /// <summary>Bước ký của bản đã ký.</summary>
    public Guid? StepId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; } = string.Empty;

    public Guid UploadedByUserId { get; private set; }

    public string UploadedByName { get; private set; } = string.Empty;

    public DateTimeOffset UploadedAtUtc { get; private set; }

    public static DocFile Create(DocRequest request, DocUpload upload, string storageKey, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(by);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        return new DocFile(Guid.CreateVersion7())
        {
            RequestId = request.Id,
            Kind = upload.Kind,
            Round = upload.Kind == DocFileKind.Draft ? request.Round + 1 : request.Round,
            StepId = upload.StepId,
            FileName = upload.FileName,
            ContentType = MeetingFileTypes.ContentTypeOf(upload.FileName),
            SizeBytes = upload.SizeBytes,
            StorageKey = storageKey,
            UploadedByUserId = by.UserId,
            UploadedByName = PersonnelText.Clip(by.Name, DocRequest.NameMaxLength),
            UploadedAtUtc = nowUtc,
        };
    }
}

/// <summary>
/// Lượt tải file lên theo từng phần (mỗi phần tối đa <see cref="ChunkBytes"/>), để mỗi yêu cầu nhỏ hơn giới hạn 2 MB của máy chủ web.
/// Chỉ người bắt đầu tải được gửi tiếp; tải xong thì ghép, kiểm tra loại file rồi lưu mã hóa; lượt tải bỏ dở quá một ngày bị xóa.
/// </summary>
public sealed class DocUpload : Entity
{
    /// <summary>Mỗi phần 768 KB: sau khi mã hóa Base64 trong JSON vẫn dưới 1,1 MB.</summary>
    public const int ChunkBytes = 768 * 1024;

    /// <summary>Số lượt tải dở tối đa của một người; bắt đầu lượt mới thì lượt cũ nhất vượt số này bị bỏ.</summary>
    public const int MaxOpenPerUser = 5;

    /// <summary>Lượt tải bỏ dở quá thời gian này thì bị xóa.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private DocUpload(Guid id)
        : base(id)
    {
    }

    public Guid RequestId { get; private set; }

    public DocFileKind Kind { get; private set; }

    public Guid? StepId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public int ChunkCount { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Bắt đầu tải: tên có đuôi được nhận, kích thước từ 1 byte đến <see cref="MeetingFileTypes.MaxBytes"/>.</summary>
    public static DocUpload Start(
        Guid requestId, DocFileKind kind, Guid? stepId, string? fileName, long sizeBytes, Guid userId, DateTimeOffset nowUtc)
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

        return new DocUpload(Guid.CreateVersion7())
        {
            RequestId = requestId,
            Kind = kind,
            StepId = stepId,
            FileName = name,
            SizeBytes = sizeBytes,
            ChunkCount = (int)((sizeBytes + ChunkBytes - 1) / ChunkBytes),
            UserId = userId,
            CreatedAtUtc = nowUtc,
        };
    }

    public bool IsExpired(DateTimeOffset nowUtc) => nowUtc - CreatedAtUtc > Lifetime;

    /// <summary>Kiểm tra một phần trước khi lưu: đúng thứ tự, đúng số byte (phần cuối có thể ngắn hơn).</summary>
    public void CheckChunk(int index, int length)
    {
        if (index < 0 || index >= ChunkCount)
        {
            throw new DomainException("Phần file không hợp lệ.");
        }

        var expected = index < ChunkCount - 1 ? ChunkBytes : (int)(SizeBytes - ((long)ChunkBytes * (ChunkCount - 1)));
        if (length != expected)
        {
            throw new DomainException("Phần file không đúng kích thước: tải lại file.");
        }
    }
}

/// <summary>Một phần của lượt tải file.</summary>
public sealed class DocUploadChunk : Entity
{
    private DocUploadChunk(Guid id)
        : base(id)
    {
    }

    public Guid UploadId { get; private set; }

    public int Index { get; private set; }

    public byte[] Content { get; private set; } = [];

    public static DocUploadChunk Create(DocUpload upload, int index, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(content);
        upload.CheckChunk(index, content.Length);
        return new DocUploadChunk(Guid.CreateVersion7()) { UploadId = upload.Id, Index = index, Content = content };
    }
}
