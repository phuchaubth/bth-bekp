using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Consent.TestSupport;

/// <summary>
/// Dịch vụ ký số EasySign giả lập theo tài liệu tích hợp của nhà cung cấp (quyết định 96): <c>POST api/authenticate</c> trả
/// <c>id_token</c>; <c>POST api/sign/pdf</c> kiểm tra token, serial, mã PIN và trả PDF "đã ký" (bản gốc nối thêm một dòng chú thích ghi
/// serial và ô ký để test kiểm tra). Tài khoản, serial, PIN đều là giá trị giả, chỉ dùng trong kiểm thử.
/// </summary>
public sealed class FakeEasySign : HttpMessageHandler
{
    public const string Username = "tai-khoan-ket-noi-gia-lap";
    public const string Password = "mat-khau-ket-noi-gia-lap";
    public const string Pin = "246810";
    public const string SecretarySerial = "54010000AAAA0000000000000000000A";
    public const string ChairSerial = "54010000BBBB0000000000000000000B";
    public const string ExpiredSerial = "54010000EEEE0000000000000000000E";

    private const string Token = "id-token-gia-lap";
    private readonly List<JsonObject> _signRequests = [];
    private readonly Lock _gate = new();

    /// <summary>Không kết nối được (lỗi mạng).</summary>
    public bool Unreachable { get; set; }

    /// <summary>Trạng thái ép trả về khi ký (ví dụ 10: lỗi ký), bỏ qua kiểm tra.</summary>
    public int? ForcedStatus { get; set; }

    public string? LastUrl { get; private set; }

    public int AuthenticateCount { get; private set; }

    /// <summary>Thân các yêu cầu ký đã nhận (đã bỏ nội dung PDF).</summary>
    public IReadOnlyList<JsonObject> SignRequests
    {
        get
        {
            lock (_gate)
            {
                return [.. _signRequests];
            }
        }
    }

    /// <summary>Dòng chú thích nhận diện chữ ký giả trong PDF đã ký.</summary>
    public static string Marker(string serial, int page, int x, int y) => $"%FakeEasySign serial={serial} page={page} x={x} y={y}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Unreachable)
        {
            throw new HttpRequestException("Không kết nối được (giả lập).");
        }

        LastUrl = request.RequestUri!.ToString();
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))?.AsObject();
        return request.RequestUri.AbsolutePath switch
        {
            var path when path.EndsWith("/api/authenticate", StringComparison.Ordinal) => Authenticate(body),
            var path when path.EndsWith("/api/sign/pdf", StringComparison.Ordinal) => Sign(request, body),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private HttpResponseMessage Authenticate(JsonObject? body)
    {
        AuthenticateCount++;
        if (body?["username"]?.GetValue<string>() != Username || body["password"]?.GetValue<string>() != Password)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        return Json(new JsonObject { ["id_token"] = Token });
    }

    private HttpResponseMessage Sign(HttpRequestMessage request, JsonObject? body)
    {
        if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: Token } || body is null)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        var content = body["signingRequestContents"]![0]!.AsObject();
        var pdf = Convert.FromBase64String(content["data"]!.GetValue<string>());
        var copy = body.DeepClone().AsObject();
        copy["signingRequestContents"]![0]!["data"] = $"<{pdf.Length} byte>";
        lock (_gate)
        {
            _signRequests.Add(copy);
        }

        var serial = body["tokenInfo"]!["serial"]!.GetValue<string>();
        var pin = body["tokenInfo"]!["pin"]!.GetValue<string>();
        var status = ForcedStatus ?? (serial switch
        {
            SecretarySerial or ChairSerial when pin == Pin => 0,
            SecretarySerial or ChairSerial => 13,
            ExpiredSerial => -1,
            _ => 9,
        });
        if (status != 0)
        {
            return Json(new JsonObject { ["status"] = status, ["msg"] = "Lỗi ký (giả lập)", ["data"] = null });
        }

        var location = content["location"]!;
        var marker = Marker(
            serial,
            content["extraInfo"]!["pageNum"]!.GetValue<int>(),
            location["visibleX"]!.GetValue<int>(),
            location["visibleY"]!.GetValue<int>());
        var signed = pdf.Concat(Encoding.ASCII.GetBytes("\n" + marker + "\n")).ToArray();
        return Json(new JsonObject { ["status"] = 0, ["msg"] = "Ký tệp pdf thành công", ["data"] = Convert.ToBase64String(signed) });
    }

    private static HttpResponseMessage Json(JsonObject body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
    };
}
