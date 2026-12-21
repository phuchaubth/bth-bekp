using System.Text;
using System.Text.RegularExpressions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Script PowerShell trong gói triển khai chạy bằng Windows PowerShell 5.1 (<c>powershell -NoProfile -ExecutionPolicy Bypass
/// -File …</c>), không phải PowerShell 7 như khi thử trên máy build: script trong deploy/iis chạy trên máy chủ bệnh viện, script
/// trong deploy/kiosk chạy trên kiosk Windows có máy đọc vân tay (quyết định 130).
/// <list type="bullet">
/// <item>PowerShell 5.1 gọi bằng <c>-File</c> để trống <c>$PSScriptRoot</c> khi tính giá trị mặc định của tham số trong
/// <c>param()</c>: gói 131, <c>cap-nhat-csdl.ps1</c> báo <c>Join-Path : Cannot bind argument to parameter 'Path' because it is
/// an empty string</c>. Đường dẫn mặc định phải tính trong thân script.</item>
/// <item>PowerShell 5.1 đọc file không có BOM theo bảng mã ANSI: chữ tiếng Việt trong thông báo, so sánh chuỗi bị hỏng.</item>
/// </list>
/// Script cài trên kiosk (<c>cai-dat-diem-chi.ps1</c>) còn được kiểm theo quyết định 130 (D6, ISS-06): chỉ ghi chính sách
/// <c>LoopbackNetworkAllowedForUrls</c> của Chrome và Edge, không có mã ghép nối, chạy chương trình điểm chỉ bằng LOCAL SERVICE,
/// dừng chương trình trước khi chép file và bật lại tác vụ cũ khi dừng ở bước kiểm tra cổng, chỉ tin tài khoản quản trị với thư viện
/// SecuGen, thư mục gói, thư mục cài (rà soát 1, F1, F4), ghi rõ <c>-ErrorAction</c> cho lệnh của module (F2). Hành vi của script
/// (chạy bằng pwsh) kiểm trong KioskInstallScriptTests.
/// </summary>
public sealed class DeployScriptTests
{
    /// <summary>Tiền tố tên tài nguyên nhúng của deploy/iis và deploy/kiosk (Consent.Api.IntegrationTests.csproj).</summary>
    private static readonly string[] Prefixes = ["Deploy.Iis.", "Deploy.Kiosk."];

    private const string KioskScript = "cai-dat-diem-chi.ps1";

    /// <summary>Script có trong gói (sao từ deploy/iis và deploy/kiosk trong quy trình đóng gói).</summary>
    private static readonly string[] PackagedScripts =
        [
            "cai-dat-diem-chi.ps1", "cap-nhat-csdl.ps1", "cap-nhat-moi-truong.ps1", "doi-sang-view.ps1", "dung-may-chu-prod.ps1",
            "xem-phien-ban.ps1", "xoa-du-lieu-chay-thu.ps1",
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

    [Fact]
    public void Kiosk_ScriptIsPackagedFromDeployKiosk()
    {
        Assert.Contains("Deploy.Kiosk." + KioskScript, typeof(DeployScriptTests).Assembly.GetManifestResourceNames());
    }

    [Fact]
    public void Kiosk_HasExactlyTheParametersOfTheInstallGuide()
    {
        var parameters = Regex.Matches(ParamBlockCode(Text(KioskScript)), @"\[(?<type>\w+)\]\s*\$(?<name>\w+)")
            .Select(m => $"{m.Groups["type"].Value} {m.Groups["name"].Value}");

        // -MayNhanVien (quyết định 132): cài trên máy tính của nhân viên; -DiaChiTrang chỉ là tên khác của -DiaChiKiosk.
        Assert.Equal(
            ["string DiaChiKiosk", "string ThuMucSecuGen", "string ThuMucGoi", "switch GoCaiDat", "switch MayNhanVien"], parameters);
        Assert.Contains("[Alias('DiaChiTrang')]", ParamBlockCode(Text(KioskScript)), StringComparison.Ordinal);
    }

    [Fact]
    public void Kiosk_WritesOnlyTheLoopbackPolicyOfChromeAndEdgeForTheMachine()
    {
        var text = Text(KioskScript);
        var keys = Regex.Matches(text, @"SOFTWARE\\Policies\\[^'""\s]*", RegexOptions.IgnoreCase)
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            [@"SOFTWARE\Policies\Google\Chrome\LoopbackNetworkAllowedForUrls", @"SOFTWARE\Policies\Microsoft\Edge\LoopbackNetworkAllowedForUrls"],
            keys);
        Assert.Contains("[Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"CurrentUser|HKCU", RegexOptions.IgnoreCase), text);
    }

    [Theory]
    [InlineData("LocalNetworkAccessAllowedForUrls")]
    [InlineData("LocalNetworkAllowedForUrls")]
    [InlineData("LocalNetworkBlockedForUrls")]
    [InlineData("InsecurePrivateNetworkRequestsAllowed")]
    [InlineData("disable-web-security")]
    [InlineData("unsafely-treat-insecure-origin-as-secure")]
    [InlineData("allow-insecure-localhost")]
    public void Kiosk_DoesNotWeakenBrowserSecurity(string setting)
    {
        Assert.DoesNotContain(setting, Text(KioskScript), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("MaGhepNoi")]
    [InlineData("TokenSha256")]
    [InlineData("X-Helper-Token")]
    [InlineData("HelperToken")]
    [InlineData("ghép nối")]
    public void Kiosk_HasNoPairingToken(string word)
    {
        Assert.DoesNotContain(word, Text(KioskScript), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Kiosk_NeverAllowsAWildcardOrigin()
    {
        Assert.DoesNotMatch(new Regex(@"https?://\*|\[\*\.\]|'\*'|""\*"""), Text(KioskScript));
    }

    [Theory]
    [InlineData(@"\$SidLocalService = 'S-1-5-19'")]
    [InlineData(@"\(New-Object System\.Security\.Principal\.SecurityIdentifier \$SidLocalService\)\.Translate\(")]
    [InlineData(@"New-ScheduledTaskPrincipal -UserId \$taiKhoan -LogonType ServiceAccount -RunLevel Limited")]
    [InlineData(@"New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit \(New-TimeSpan -Seconds 0\) `\s*-AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable")]
    [InlineData(@"New-ScheduledTaskTrigger -AtStartup")]
    [InlineData(@"New-ScheduledTaskTrigger -Once -At \(Get-Date\) -RepetitionInterval \(New-TimeSpan -Minutes 1\)")]
    [InlineData(@"\$ThuMucTacVu = '\\BTH-DOP\\'")]
    [InlineData(@"\$TenTacVu = 'DiemChi'")]
    [InlineData(@"Join-Path \$env:ProgramFiles 'BTH-DOP\\DiemChi'")]
    [InlineData(@"Join-Path \$env:ProgramFiles 'dotnet\\dotnet\.exe'")]
    [InlineData(@"\$TenDll = 'KioskFingerprint\.Helper\.dll'")]
    [InlineData(@"New-ScheduledTaskAction -Execute \$dotnet -Argument \('""' \+ \$dll \+ '""'\) -WorkingDirectory \$thuMucCai")]
    [InlineData(@"\$CongDiemChi = 18130")]
    [InlineData(@"\$DiaChiDiemChi = 'http://127\.0\.0\.1:18130'")]
    public void Kiosk_RegistersTheHelperTaskOfTheInstallGuide(string pattern)
    {
        Assert.Matches(new Regex(pattern), Text(KioskScript));
    }

    [Theory]
    [InlineData("-RepetitionDuration")]
    [InlineData("-RunLevel Highest")]
    [InlineData("-MultipleInstances Parallel")]
    [InlineData("-MultipleInstances Queue")]
    [InlineData("-MultipleInstances StopExisting")]
    [InlineData("Stop-Process -Name")]
    [InlineData("taskkill")]
    [InlineData("Invoke-RestMethod")]
    [InlineData("-AsHashtable")]
    [InlineData("-AsByteStream")]
    [InlineData("-SkipCertificateCheck")]
    [InlineData("-SkipHttpErrorCheck")]
    [InlineData("-NoProxy")]
    public void Kiosk_CodeDoesNotUse(string text)
    {
        Assert.DoesNotContain(CodeLines(Text(KioskScript)), l => l.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Kiosk_EveryWebRequestUsesBasicParsing()
    {
        var requests = CodeLines(Text(KioskScript)).Where(l => l.Contains("Invoke-WebRequest", StringComparison.OrdinalIgnoreCase)).ToArray();

        Assert.Equal(2, requests.Length);
        Assert.All(requests, l => Assert.Contains("-UseBasicParsing", l, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Kiosk_InstallStopsTheHelperBeforeCopyingAndRestoresTheTaskWhenThePortCheckFails()
    {
        var body = FunctionBodyCode(Text(KioskScript), "Invoke-CaiDat");

        AssertCalledOnceInOrder(
            body,
            "ConvertTo-DiaChiKiosk", "Get-LoiHeDieuHanh", "Test-QuanTri", "Assert-DotnetRuntime", "Get-ThuVienSecuGen", "Assert-QuyenThuVien",
            "Get-ThuMucChuongTrinhTrongGoi", "Assert-QuyenThuMucGoi", "Assert-TrinhDuyet", "Test-TacVuDangBat", "Stop-TacVuDiemChi",
            "Stop-TienTrinhDiemChi", "Assert-CongTrong", "Restore-TacVuDiemChi", "Copy-ChuongTrinh", "Assert-QuyenThuMucCai",
            "Set-CauHinhDiemChi", "Register-TacVuDiemChi", "Add-ChinhSachTrinhDuyet", "Start-ScheduledTask", "Show-TrangThaiDiemChi",
            "Show-CspTrangKiosk");
        Assert.Matches(new Regex(@"catch \{\s*if \(\$tacVuDangBat\) \{ Restore-TacVuDiemChi \}\s*throw\s*\}"), body);
    }

    [Fact]
    public void Kiosk_UninstallStopsTheHelperBeforeRemovingIt()
    {
        var body = FunctionBodyCode(Text(KioskScript), "Invoke-GoCaiDat");

        AssertCalledOnceInOrder(
            body, "Stop-TacVuDiemChi", "Unregister-ScheduledTask", "Stop-TienTrinhDiemChi", "Remove-ChinhSachTrinhDuyet", "Remove-Item");
    }

    [Fact]
    public void Kiosk_StopsOnlyItsOwnHelperProcess()
    {
        var text = Text(KioskScript);
        var select = FunctionBodyCode(text, "Select-TienTrinhDiemChi");

        Assert.Contains("[string]$_.Name -eq 'dotnet.exe'", select, StringComparison.Ordinal);
        Assert.Contains("([string]$_.CommandLine).IndexOf($TenDll, [System.StringComparison]::OrdinalIgnoreCase) -ge 0", select, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(text, @"\bStop-Process\b"));
        Assert.Contains("Stop-Process -Id $tienTrinh.ProcessId", FunctionBodyCode(text, "Stop-TienTrinhDiemChi"), StringComparison.Ordinal);
    }

    [Fact]
    public void Kiosk_WritesSettingsWithoutBomAndLocksTheFile()
    {
        var body = FunctionBodyCode(Text(KioskScript), "Set-CauHinhDiemChi");

        Assert.Contains("New-Object System.Text.UTF8Encoding($false)", body, StringComparison.Ordinal);
        Assert.Contains("SetAccessRuleProtection($true, $false)", body, StringComparison.Ordinal);
        Assert.Contains("New-QuyTacTruyCap 'S-1-5-32-544' 'FullControl'", body, StringComparison.Ordinal);
        Assert.Contains("New-QuyTacTruyCap 'S-1-5-18' 'FullControl'", body, StringComparison.Ordinal);
        Assert.Contains("New-QuyTacTruyCap $SidLocalService 'Read'", body, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Matches(body, "AddAccessRule").Count);
    }

    /// <summary>
    /// Thư viện SecuGen, thư mục gói và thư mục cài chỉ quản trị sửa được (rà soát 1, F1, F4): chỉ SYSTEM, Administrators,
    /// TrustedInstaller được làm chủ sở hữu, có quyền sửa; mọi tài khoản khác (không chỉ một danh sách nhóm) có quyền sửa là bị từ chối.
    /// Hành vi kiểm trong KioskInstallScriptTests; ở đây giữ đúng danh sách và hai mặt nạ quyền.
    /// </summary>
    [Fact]
    public void Kiosk_TrustsOnlyAdministratorAccountsWithTheFileAndParentFolderRights()
    {
        var text = Text(KioskScript);
        var lines = CodeLines(text).Select(l => l.TrimEnd('\r')).ToArray();
        var trusted = Regex.Match(text, @"^\$SidQuanTri = \[ordered\]@\{(?<body>[^}]*)\}", RegexOptions.Multiline);

        Assert.True(trusted.Success, "Thiếu $SidQuanTri.");
        Assert.Equal(
            ["S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"],
            Regex.Matches(trusted.Groups["body"].Value, @"'(?<sid>S-[0-9-]+)'\s*=").Select(m => m.Groups["sid"].Value));
        Assert.Contains("$SidBoQua = @('S-1-3-0', 'S-1-3-4')", lines);
        Assert.Contains(
            "$QuyenSuaFile = [int64](0x2 -bor 0x4 -bor 0x40 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000 -bor 0x40000000)", lines);
        Assert.Contains("$QuyenSuaThuMucCha = [int64](0x40 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000)", lines);
        Assert.DoesNotContain("NhomNguoiDungThuong", text, StringComparison.Ordinal);
        Assert.DoesNotContain("bỏ các quyền", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Lệnh của các module ScheduledTasks, NetTCPIP, PnpDevice (hàm CDXML) và Microsoft.PowerShell.Archive (module script) đọc
    /// <c>$ErrorActionPreference</c> của phạm vi toàn cục, không phải của script: chạy script bằng <c>.\cai-dat-diem-chi.ps1</c> hay
    /// <c>&amp;</c> thì lỗi của chúng không làm script dừng (rà soát 1, F2). Mỗi lần gọi phải ghi rõ <c>-ErrorAction</c>: lệnh đổi
    /// trạng thái hay tạo đối tượng ghi <c>Stop</c>; lệnh <c>Get-</c> ghi <c>Stop</c> hoặc <c>SilentlyContinue</c> (kết quả rỗng được
    /// xử lý). KioskInstallScriptTests kiểm cùng quy tắc bằng cây cú pháp của PowerShell và kiểm hành vi khi lệnh lỗi.
    /// </summary>
    [Fact]
    public void Kiosk_EveryModuleCommandStatesItsErrorAction()
    {
        var calls = ModuleCalls(Text(KioskScript));

        Assert.Superset(
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Get-ScheduledTask", "Disable-ScheduledTask", "Stop-ScheduledTask", "Enable-ScheduledTask", "Start-ScheduledTask",
                "New-ScheduledTaskAction", "New-ScheduledTaskTrigger", "New-ScheduledTaskPrincipal", "New-ScheduledTaskSettingsSet",
                "New-ScheduledTask", "Register-ScheduledTask", "Unregister-ScheduledTask", "Get-ScheduledTaskInfo", "Get-NetTCPConnection",
                "Get-PnpDevice",
            },
            calls.Select(c => c.Command).ToHashSet(StringComparer.Ordinal));
        Assert.All(calls, c => Assert.True(IsAllowedErrorAction(c.Command, c.ErrorAction), $"{c.Command} cần -ErrorAction rõ ràng: {c.Code}"));
    }

    [Theory]
    [InlineData("Stop-ScheduledTask -TaskPath $a -TaskName $b -ErrorAction Stop\n", "Stop-ScheduledTask=Stop")]
    [InlineData("# Stop-ScheduledTask -TaskName $b\n<# Get-PnpDevice\n#>\n$s = 'Start-ScheduledTask'\nWrite-Host \"Get-NetTCPConnection -LocalPort 1\"\n", "")]
    [InlineData("$s = @'\nStart-ScheduledTask -TaskName $b\n'@\n$t = @\"\nGet-PnpDevice\n\"@\n", "")]
    [InlineData("$t = New-ScheduledTask -Action $a `\n    -Description 'x' -ErrorAction Stop\n", "New-ScheduledTask=Stop")]
    [InlineData("$t = New-ScheduledTask -Action $a `\r\n    -Description 'x' -ErrorAction Stop\r\n", "New-ScheduledTask=Stop")]
    [InlineData("$t = New-ScheduledTask -Action $a\n    -ErrorAction Stop\n", "New-ScheduledTask=")]
    [InlineData("Disable-ScheduledTask -TaskName $b | Out-Null -ErrorAction Stop\n", "Disable-ScheduledTask=")]
    [InlineData("Start-ScheduledTask -TaskPath (Get-Item $a -ErrorAction Stop) -TaskName $b; Get-PnpDevice -ErrorAction:Stop\n", "Start-ScheduledTask= Get-PnpDevice=Stop")]
    [InlineData("Write-Host \"Tác vụ: $(Get-ScheduledTask -TaskName $b) xong\"\n", "Get-ScheduledTask=")]
    [InlineData("Write-Host \"$(\"$(Get-ScheduledTaskInfo -TaskName \"b\" -ErrorAction SilentlyContinue)\")\"\n", "Get-ScheduledTaskInfo=SilentlyContinue")]
    [InlineData("$n = @(Get-NetTCPConnection -State Listen -LocalPort @(1,\n  2) -ErrorAction SilentlyContinue)\n", "Get-NetTCPConnection=SilentlyContinue")]
    [InlineData("if ($a) { Enable-ScheduledTask -TaskName 'Get-PnpDevice' -ErrorAction Stop | Out-Null }\n", "Enable-ScheduledTask=Stop")]
    [InlineData("Expand-Archive -LiteralPath $z -DestinationPath $d\n", "Expand-Archive=")]
    public void ModuleCalls_FindsCallsOutsideCommentsAndStrings_WithTheirOwnErrorAction(string script, string expected)
    {
        Assert.Equal(expected, string.Join(" ", ModuleCalls(script).Select(c => $"{c.Command}={c.ErrorAction}")));
    }

    [Theory]
    [InlineData("Get-ScheduledTask", "SilentlyContinue", true)]
    [InlineData("Get-NetTCPConnection", "Stop", true)]
    [InlineData("Get-ScheduledTask", null, false)]
    [InlineData("Get-ScheduledTaskInfo", "Continue", false)]
    [InlineData("Start-ScheduledTask", "SilentlyContinue", false)]
    [InlineData("Unregister-ScheduledTask", "Ignore", false)]
    [InlineData("New-ScheduledTaskTrigger", null, false)]
    [InlineData("Register-ScheduledTask", "Stop", true)]
    [InlineData("Register-ScheduledTask", "stop", true)]
    public void IsAllowedErrorAction_AllowsSilentlyContinueOnlyForGetCommands(string command, string? errorAction, bool allowed)
    {
        Assert.Equal(allowed, IsAllowedErrorAction(command, errorAction));
    }

    [Fact]
    public void FunctionBodyCode_ReturnsOnlyThatFunctionWithoutComments()
    {
        const string script = "function Invoke-A {\n    $s = '}{'\n    # } Invoke-Z trong chú thích\n    $t = \"a`\"}\"\n" +
            "    if ($x) { Invoke-B }\n}\nfunction Invoke-C { Invoke-D }\n";

        var a = FunctionBodyCode(script, "Invoke-A");

        Assert.Contains("Invoke-B", a, StringComparison.Ordinal);
        Assert.DoesNotContain("Invoke-Z", a, StringComparison.Ordinal);
        Assert.DoesNotContain("Invoke-D", a, StringComparison.Ordinal);
        Assert.Equal("{ Invoke-D }", FunctionBodyCode(script, "Invoke-C"));
        Assert.Throws<InvalidOperationException>(() => FunctionBodyCode(script, "Invoke"));
    }

    private static string[] ScriptNames() =>
        [.. typeof(DeployScriptTests).Assembly.GetManifestResourceNames()
            .SelectMany(n => Prefixes.Where(p => n.StartsWith(p, StringComparison.Ordinal)).Select(p => n[p.Length..]))
            .Where(n => n.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)];

    private static byte[] Bytes(string name)
    {
        var assembly = typeof(DeployScriptTests).Assembly;
        var resource = Prefixes.Select(p => p + name).FirstOrDefault(r => assembly.GetManifestResourceInfo(r) is not null)
            ?? throw new InvalidOperationException($"Thiếu deploy/iis/{name} hoặc deploy/kiosk/{name} trong bản build test.");
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Text(string name) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(Bytes(name)).TrimStart('﻿');

    /// <summary>Các dòng mã của script: bỏ khối chú thích <c>&lt;# … #&gt;</c> và dòng chú thích <c>#</c>.</summary>
    private static IEnumerable<string> CodeLines(string script) =>
        Regex.Replace(script, "<#.*?#>", string.Empty, RegexOptions.Singleline)
            .Split('\n')
            .Where(l => !l.TrimStart().StartsWith('#'));

    /// <summary>Mỗi lệnh có đúng một lần trong <paramref name="code"/> và đứng theo đúng thứ tự.</summary>
    private static void AssertCalledOnceInOrder(string code, params string[] commands)
    {
        var last = -1;
        foreach (var command in commands)
        {
            var found = Regex.Matches(code, $@"(?<![\w-]){Regex.Escape(command)}(?![\w-])");
            Assert.True(found.Count == 1, $"{command}: có {found.Count} lần, cần đúng một lần.");
            Assert.True(found[0].Index > last, $"{command} phải đứng sau các lệnh trước nó.");
            last = found[0].Index;
        }
    }

    /// <summary>
    /// Một lần gọi lệnh của module trong script: tên lệnh, giá trị <c>-ErrorAction</c> ghi trong chính lệnh đó (không ghi thì
    /// <see langword="null"/>), đoạn mã của lần gọi.
    /// </summary>
    internal sealed record ModuleCall(string Command, string? ErrorAction, string Code);

    /// <summary>Tên lệnh của các module ScheduledTasks, NetTCPIP, PnpDevice và Microsoft.PowerShell.Archive.</summary>
    private static readonly Regex ModuleCommand =
        new(@"(?<![\w-])(?:[A-Za-z]+-ScheduledTask\w*|[A-Za-z]+-Net[A-Z]\w*|[A-Za-z]+-Pnp\w*|Expand-Archive|Compress-Archive)(?![\w-])");

    /// <summary>Lệnh <c>Get-</c> được ghi <c>Stop</c> hoặc <c>SilentlyContinue</c>; lệnh khác phải ghi <c>Stop</c>.</summary>
    internal static bool IsAllowedErrorAction(string command, string? errorAction) =>
        string.Equals(errorAction, "Stop", StringComparison.OrdinalIgnoreCase) ||
        (command.StartsWith("Get-", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(errorAction, "SilentlyContinue", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Các lần gọi lệnh của module trong mã script (<see cref="CodeWithoutCommentsAndStrings"/>). Một lần gọi kéo tới hết câu lệnh:
    /// dấu <c>|</c>, <c>;</c>, xuống dòng hoặc dấu đóng ngoặc không cân, không tính các dấu đó trong ngoặc con; <c>-ErrorAction</c> chỉ
    /// tính khi đứng ngay trong lệnh, không tính trong ngoặc con (của lệnh khác).
    /// </summary>
    internal static IReadOnlyList<ModuleCall> ModuleCalls(string script)
    {
        var code = CodeWithoutCommentsAndStrings(script);
        var calls = new List<ModuleCall>();
        foreach (Match command in ModuleCommand.Matches(code))
        {
            var own = new StringBuilder();
            var depth = 0;
            var end = command.Index + command.Length;
            for (; end < code.Length; end++)
            {
                var c = code[end];
                if (depth == 0 && c is '|' or ';' or '\n')
                {
                    break;
                }

                if (c is '(' or '{' or '[')
                {
                    depth++;
                }
                else if (c is ')' or '}' or ']')
                {
                    if (depth == 0)
                    {
                        break;
                    }

                    depth--;
                    continue;
                }

                if (depth == 0)
                {
                    own.Append(c);
                }
            }

            var errorAction = Regex.Match(own.ToString(), @"(?<![\w-])-ErrorAction(?::\s*|\s+)(?<value>\w+)", RegexOptions.IgnoreCase);
            calls.Add(new ModuleCall(
                command.Value, errorAction.Success ? errorAction.Groups["value"].Value : null, code[command.Index..end].Trim()));
        }

        return calls;
    }

    /// <summary>
    /// Mã của script không có chú thích (<c>#</c>, <c>&lt;# … #&gt;</c>) và nội dung chuỗi (nháy đơn, nháy kép, here-string; chỉ để
    /// lại dấu nháy), giữ mã trong <c>$( … )</c> của chuỗi nháy kép (không giữ trong here-string); dòng nối bằng <c>`</c> ở cuối dòng
    /// ghép thành một dòng.
    /// </summary>
    internal static string CodeWithoutCommentsAndStrings(string script)
    {
        var code = new StringBuilder(script.Length);
        var i = 0;
        ReadCode(script, ref i, code, subexpression: false);
        return code.ToString();
    }

    /// <summary>Đọc mã tới hết <paramref name="s"/>, hoặc (<paramref name="subexpression"/>) tới dấu <c>)</c> đóng <c>$(</c>.</summary>
    private static void ReadCode(string s, ref int i, StringBuilder code, bool subexpression)
    {
        var depth = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '<' && i + 1 < s.Length && s[i + 1] == '#')
            {
                var close = s.IndexOf("#>", i + 2, StringComparison.Ordinal);
                i = close < 0 ? s.Length : close + 2;
                code.Append(' ');
            }
            else if (c == '#')
            {
                while (i < s.Length && s[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '`' && i + 1 < s.Length)
            {
                var next = s[i + 1];
                var lineBreak = next == '\n' ? 1 : next == '\r' && i + 2 < s.Length && s[i + 2] == '\n' ? 2 : 0;
                code.Append(lineBreak > 0 ? " " : s.Substring(i, 2));
                i += 1 + Math.Max(lineBreak, 1);
            }
            else if (c == '@' && i + 1 < s.Length && s[i + 1] is '\'' or '"' && IsLineBreakAfter(s, i + 2))
            {
                // Here-string: bỏ hết tới dòng bắt đầu bằng '@ hoặc "@ (script không dùng here-string; KioskInstallScriptTests kiểm
                // bằng cây cú pháp của PowerShell).
                var quote = s[i + 1];
                var close = Regex.Match(s[(i + 2)..], $@"\n{quote}@");
                i = close.Success ? i + 2 + close.Index + close.Length : s.Length;
                code.Append('@').Append(quote).Append(quote).Append('@');
            }
            else if (c == '\'')
            {
                i++;
                while (i < s.Length && !(s[i] == '\'' && (i + 1 >= s.Length || s[i + 1] != '\'')))
                {
                    i += s[i] == '\'' ? 2 : 1;
                }

                i++;
                code.Append("''");
            }
            else if (c == '"')
            {
                i++;
                code.Append('"');
                ReadDoubleQuoted(s, ref i, code);
                code.Append('"');
            }
            else
            {
                if (subexpression && c == '(')
                {
                    depth++;
                }
                else if (subexpression && c == ')' && depth-- == 0)
                {
                    code.Append(c);
                    i++;
                    return;
                }

                code.Append(c);
                i++;
            }
        }
    }

    /// <summary>Đọc chuỗi nháy kép (đã qua dấu mở) tới dấu đóng: chỉ giữ mã trong <c>$( … )</c>.</summary>
    private static void ReadDoubleQuoted(string s, ref int i, StringBuilder code)
    {
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '`')
            {
                i += 2;
            }
            else if (c == '"' && i + 1 < s.Length && s[i + 1] == '"')
            {
                i += 2;
            }
            else if (c == '"')
            {
                i++;
                return;
            }
            else if (c == '$' && i + 1 < s.Length && s[i + 1] == '(')
            {
                code.Append("$(");
                i += 2;
                ReadCode(s, ref i, code, subexpression: true);
            }
            else
            {
                i++;
            }
        }
    }

    /// <summary>Sau vị trí <paramref name="i"/> chỉ còn dấu cách rồi xuống dòng (dấu mở here-string <c>@'</c>, <c>@"</c>).</summary>
    private static bool IsLineBreakAfter(string s, int i)
    {
        while (i < s.Length && s[i] is ' ' or '\t')
        {
            i++;
        }

        return i >= s.Length || s[i] is '\r' or '\n';
    }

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

    /// <summary>
    /// Mã (bỏ chú thích) của thân hàm <c>function <paramref name="name"/> { … }</c> ở đầu dòng, từ dấu <c>{</c> tới dấu <c>}</c> cân
    /// bằng; bỏ qua ngoặc trong chuỗi (kể cả dấu nháy thoát bằng <c>`</c> trong chuỗi nháy kép) và chú thích <c>#</c>.
    /// </summary>
    internal static string FunctionBodyCode(string script, string name)
    {
        var start = Regex.Match(script, $@"^function {Regex.Escape(name)}(?=[\s({{])[^{{\n]*\{{", RegexOptions.Multiline);
        if (!start.Success)
        {
            throw new InvalidOperationException($"Không có hàm {name}.");
        }

        var code = new StringBuilder();
        var depth = 0;
        var quote = '\0';
        var comment = false;
        for (var i = start.Index + start.Length - 1; i < script.Length; i++)
        {
            var c = script[i];
            if (comment)
            {
                comment = c != '\n';
                continue;
            }

            code.Append(c);
            if (c == '`' && quote != '\'' && i + 1 < script.Length)
            {
                code.Append(script[++i]);
                continue;
            }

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
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    if (depth == 0)
                    {
                        return code.ToString();
                    }

                    break;
            }
        }

        throw new InvalidOperationException($"Hàm {name} không có dấu đóng ngoặc.");
    }
}
