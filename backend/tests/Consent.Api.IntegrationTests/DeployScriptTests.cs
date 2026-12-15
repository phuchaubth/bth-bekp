using System.Text;
using System.Text.RegularExpressions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Script PowerShell trong gói triển khai (deploy/iis) chạy trên máy chủ bệnh viện bằng Windows PowerShell 5.1
/// (<c>powershell -NoProfile -ExecutionPolicy Bypass -File …</c>), không phải PowerShell 7 như khi thử trên máy build:
/// <list type="bullet">
/// <item>PowerShell 5.1 gọi bằng <c>-File</c> để trống <c>$PSScriptRoot</c> khi tính giá trị mặc định của tham số trong
/// <c>param()</c>: gói 131, <c>cap-nhat-csdl.ps1</c> báo <c>Join-Path : Cannot bind argument to parameter 'Path' because it is
/// an empty string</c>. Đường dẫn mặc định phải tính trong thân script.</item>
/// <item>PowerShell 5.1 đọc file không có BOM theo bảng mã ANSI: chữ tiếng Việt trong thông báo, so sánh chuỗi bị hỏng.</item>
/// </list>
/// </summary>
public sealed class DeployScriptTests
{
    private const string Prefix = "Deploy.Iis.";

    /// <summary>Script có trong gói (sao từ deploy/iis trong quy trình đóng gói).</summary>
    private static readonly string[] PackagedScripts =
        [
            "cap-nhat-csdl.ps1", "cap-nhat-moi-truong.ps1", "doi-sang-view.ps1", "dung-may-chu-prod.ps1", "xem-phien-ban.ps1",
            "xoa-du-lieu-chay-thu.ps1",
        ];

    public static TheoryData<string> Scripts()
    {
        var data = new TheoryData<string>();
        foreach (var name in ScriptNames())
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void EveryPackagedScript_IsChecked()
    {
        Assert.Equal(PackagedScripts.Order(StringComparer.Ordinal), ScriptNames());
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void ParamBlock_DoesNotUseScriptLocationVariables(string name)
    {
        var parameters = ParamBlockCode(Text(name));

        Assert.DoesNotMatch(new Regex(@"\$(PSScriptRoot|PSCommandPath|MyInvocation)\b", RegexOptions.IgnoreCase), parameters);
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void File_StartsWithUtf8Bom(string name)
    {
        var bytes = Bytes(name);

        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, $"{name} thiếu BOM UTF-8.");
    }

    [Theory]
    [InlineData("[CmdletBinding()]\nparam(\n    # $PSScriptRoot trong chú thích không tính\n    [string]$A = 'x'\n)\n$b = $PSScriptRoot\n", false)]
    [InlineData("[CmdletBinding()]\nparam(\n    [string]$Goi = $PSScriptRoot\n)\n", true)]
    [InlineData("param(\n    [string]$F = (Join-Path $PSScriptRoot 'a.sql')\n)\n", true)]
    [InlineData("param(\n    [ValidateSet('(', ')')][string]$A,\n    [string]$B = \"$($MyInvocation.MyCommand.Path)\"\n)\n", true)]
    [InlineData("# không có param\n$a = $PSCommandPath\n", false)]
    public void ParamBlockCode_FindsOnlyCodeInsideScriptParamBlock(string script, bool usesLocation)
    {
        var parameters = ParamBlockCode(script);

        Assert.Equal(usesLocation, Regex.IsMatch(parameters, @"\$(PSScriptRoot|PSCommandPath|MyInvocation)\b", RegexOptions.IgnoreCase));
    }

    private static string[] ScriptNames() =>
        [.. typeof(DeployScriptTests).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
            .Select(n => n[Prefix.Length..])
            .Order(StringComparer.Ordinal)];

    private static byte[] Bytes(string name)
    {
        using var stream = typeof(DeployScriptTests).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new InvalidOperationException($"Thiếu deploy/iis/{name} trong bản build test.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Text(string name) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(Bytes(name)).TrimStart('﻿');

    /// <summary>
    /// Mã (bỏ chú thích) trong khối <c>param(…)</c> của script: khối bắt đầu bằng dòng <c>param(</c> đầu tiên ở đầu dòng, kết thúc ở
    /// dấu đóng ngoặc cân bằng; bỏ qua ngoặc trong chuỗi và chú thích <c>#</c>. Script không có khối này thì trả chuỗi rỗng.
    /// </summary>
    internal static string ParamBlockCode(string script)
    {
        var start = Regex.Match(script, @"^param\s*\(", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!start.Success)
        {
            return string.Empty;
        }

        var code = new StringBuilder();
        var depth = 0;
        var quote = '\0';
        var comment = false;
        for (var i = start.Index; i < script.Length; i++)
        {
            var c = script[i];
            if (comment)
            {
                comment = c != '\n';
                continue;
            }

            code.Append(c);
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            switch (c)
            {
                case '#':
                    code.Length--;
                    comment = true;
                    break;
                case '\'' or '"':
                    quote = c;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    if (depth == 0)
                    {
                        return code.ToString();
                    }

                    break;
            }
        }

        throw new InvalidOperationException("Khối param() không có dấu đóng ngoặc.");
    }
}
