using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Consent.Domain.Notifications;

namespace Consent.Infrastructure.Push;

/// <summary>
/// Mã hóa nội dung thông báo đẩy theo RFC 8291 (Message Encryption for Web Push, kiểu nội dung <c>aes128gcm</c> của RFC 8188) và ký mã
/// VAPID theo RFC 8292. Chỉ dùng thư viện mã hóa có sẵn của .NET (ECDH, ECDSA P-256, HKDF-SHA256, AES-128-GCM), không thêm gói ngoài.
/// </summary>
public static class WebPushCrypto
{
    /// <summary>Kích thước bản ghi khai báo trong phần đầu (RFC 8188): cả thông báo nằm trong một bản ghi.</summary>
    public const int RecordSize = 4096;

    /// <summary>Phần thêm vào khi mã hóa: đầu 86 byte (salt 16, rs 4, idlen 1, khóa 65), thẻ GCM 16 byte, byte phân cách 1.</summary>
    public const int Overhead = 86 + 16 + 1;

    /// <summary>Nội dung dài nhất (byte) mã hóa được trong một bản ghi.</summary>
    public const int MaxPlaintextLength = RecordSize - 16 - 1;

    private const int SaltLength = 16;
    private const int KeyLength = 65;

    /// <summary>Mã hóa cho trình duyệt có khóa <paramref name="userAgentPublicKey"/> và bí mật <paramref name="authSecret"/>.</summary>
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> userAgentPublicKey, ReadOnlySpan<byte> authSecret)
    {
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Encrypt(plaintext, userAgentPublicKey, authSecret, ephemeral, RandomNumberGenerator.GetBytes(SaltLength));
    }

    /// <summary>Như trên với khóa tạm và salt cho trước (để kiểm thử với bộ dữ liệu mẫu). Không dùng lại khóa tạm, salt khi chạy thật.</summary>
    public static byte[] Encrypt(
        ReadOnlySpan<byte> plaintext,
        ReadOnlySpan<byte> userAgentPublicKey,
        ReadOnlySpan<byte> authSecret,
        ECDiffieHellman applicationServerKey,
        ReadOnlySpan<byte> salt)
    {
        ArgumentNullException.ThrowIfNull(applicationServerKey);
        if (userAgentPublicKey.Length != KeyLength || userAgentPublicKey[0] != 0x04)
        {
            throw new CryptographicException("Khóa công khai của trình duyệt phải là điểm P-256 không nén 65 byte.");
        }

        if (authSecret.Length != 16 || salt.Length != SaltLength)
        {
            throw new CryptographicException("Bí mật xác thực và salt phải dài 16 byte.");
        }

        if (plaintext.Length > MaxPlaintextLength)
        {
            throw new CryptographicException($"Nội dung thông báo dài quá {MaxPlaintextLength} byte.");
        }

        using var userAgentKey = ImportPublicKey(userAgentPublicKey);
        var ecdhSecret = applicationServerKey.DeriveRawSecretAgreement(userAgentKey.PublicKey);
        var serverPublic = ExportPublicKey(applicationServerKey);

        // RFC 8291 mục 3.4: IKM = HKDF(salt = auth_secret, IKM = ecdh_secret, info = "WebPush: info\0" || ua_public || as_public, L = 32).
        var keyInfo = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), userAgentPublicKey, serverPublic);
        var prkKey = HKDF.Extract(HashAlgorithmName.SHA256, ecdhSecret, authSecret.ToArray());
        var ikm = HKDF.Expand(HashAlgorithmName.SHA256, prkKey, 32, keyInfo);

        // RFC 8188 mục 2.2, 2.3: khóa nội dung 16 byte và nonce 12 byte từ salt.
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt.ToArray());
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        // Một bản ghi duy nhất, cũng là bản ghi cuối: nội dung + byte phân cách 0x02, không đệm.
        var padded = new byte[plaintext.Length + 1];
        plaintext.CopyTo(padded);
        padded[^1] = 0x02;

        var output = new byte[86 + padded.Length + 16];
        salt.CopyTo(output);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(16, 4), RecordSize);
        output[20] = KeyLength;
        serverPublic.CopyTo(output.AsSpan(21));
        using (var aes = new AesGcm(cek, 16))
        {
            aes.Encrypt(nonce, padded, output.AsSpan(86, padded.Length), output.AsSpan(86 + padded.Length, 16));
        }

        CryptographicOperations.ZeroMemory(ecdhSecret);
        CryptographicOperations.ZeroMemory(cek);
        return output;
    }

    /// <summary>
    /// Mã VAPID (JWT ES256, RFC 8292 mục 2) cho dịch vụ thông báo <paramref name="audience"/> (gốc của địa chỉ nhận, ví dụ
    /// <c>https://fcm.googleapis.com</c>), hết hạn lúc <paramref name="expiresAt"/> (dịch vụ thông báo nhận tối đa 24 giờ).
    /// </summary>
    public static string VapidToken(string audience, string subject, DateTimeOffset expiresAt, ECDsa signingKey)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        var header = Base64Url.Encode("""{"typ":"JWT","alg":"ES256"}"""u8);
        var claims = Base64Url.Encode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["aud"] = audience,
            ["exp"] = expiresAt.ToUnixTimeSeconds(),
            ["sub"] = subject,
        }));
        var signingInput = Encoding.ASCII.GetBytes($"{header}.{claims}");
        var signature = signingKey.SignData(signingInput, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{header}.{claims}.{Base64Url.Encode(signature)}";
    }

    /// <summary>Nhập cặp khóa VAPID (Base64url) để ký; kiểm tra khóa công khai đúng là của khóa bí mật.</summary>
    public static ECDsa ImportVapidKey(string publicKey, string privateKey)
    {
        var pub = Base64Url.Decode(publicKey.Trim().TrimEnd('='));
        var priv = Base64Url.Decode(privateKey.Trim().TrimEnd('='));
        if (pub.Length != KeyLength || pub[0] != 0x04 || priv.Length != 32)
        {
            throw new CryptographicException("Khóa VAPID không hợp lệ.");
        }

        var key = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = priv,
            Q = new ECPoint { X = pub[1..33], Y = pub[33..65] },
        });
        // ECDsa.Create kiểm tra điểm Q nằm trên đường cong; kiểm tra thêm Q = D·G bằng cách xuất lại khóa công khai từ D.
        using var derived = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = priv });
        var derivedQ = derived.ExportParameters(false).Q;
        if (!derivedQ.X!.AsSpan().SequenceEqual(pub.AsSpan(1, 32)) || !derivedQ.Y!.AsSpan().SequenceEqual(pub.AsSpan(33, 32)))
        {
            key.Dispose();
            throw new CryptographicException("Khóa công khai VAPID không khớp khóa bí mật.");
        }

        return key;
    }

    /// <summary>Tạo cặp khóa VAPID mới (Base64url): khóa công khai 65 byte, khóa bí mật 32 byte.</summary>
    public static (string PublicKey, string PrivateKey) GenerateVapidKeys()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(true);
        var pub = Concat([0x04], parameters.Q.X, parameters.Q.Y);
        var result = (Base64Url.Encode(pub), Base64Url.Encode(parameters.D));
        CryptographicOperations.ZeroMemory(parameters.D);
        return result;
    }

    public static byte[] ExportPublicKey(ECDiffieHellman key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var q = key.ExportParameters(false).Q;
        return Concat([0x04], q.X, q.Y);
    }

    private static ECDiffieHellman ImportPublicKey(ReadOnlySpan<byte> uncompressed) =>
        ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = uncompressed[1..33].ToArray(), Y = uncompressed[33..65].ToArray() },
        });

    private static byte[] Concat(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, ReadOnlySpan<byte> c)
    {
        var result = new byte[a.Length + b.Length + c.Length];
        a.CopyTo(result);
        b.CopyTo(result.AsSpan(a.Length));
        c.CopyTo(result.AsSpan(a.Length + b.Length));
        return result;
    }
}
