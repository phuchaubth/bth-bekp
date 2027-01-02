using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Hành vi của script cài chương trình điểm chỉ trên kiosk và máy nhân viên (deploy/kiosk/cai-dat-diem-chi.ps1, quyết định 130, 132)
/// chạy bằng PowerShell 7 trên máy build: test nạp các hàm của script (dot-source, phần cài không chạy), gọi hàm với dữ liệu giả lập,
/// ghi kết quả ra JSON và so ở đây.
/// <list type="bullet">
/// <item>Kiểm tra quyền (thư viện SecuGen, thư mục gói, thư mục cài): phần đọc quyền NTFS chỉ chạy trên Windows nên được thay bằng hệ
/// thống file giả (chủ sở hữu, quy tắc truy cập theo SID như Get-Acl trả về); phần quyết định và phần duyệt file là mã thật.</item>
/// <item>Lệnh ScheduledTasks: module giả. Như hàm CDXML thật, lỗi của chúng chỉ làm script dừng khi gọi kèm -ErrorAction Stop
/// ($ErrorActionPreference toàn cục là Continue, như khi chạy script bằng ".\cai-dat-diem-chi.ps1" trong cửa sổ PowerShell).</item>
/// </list>
/// Không cần SQL Server nên không thuộc SqlServerCollection. Dữ liệu đều giả lập (SID, đường dẫn, địa chỉ ví dụ).
/// </summary>
public sealed class KioskInstallScriptTests
{
    private const string SidSystem = "S-1-5-18";
    private const string SidAdministrators = "S-1-5-32-544";
    private const string SidTrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    private const string SidUsers = "S-1-5-32-545";
    private const string SidAuthenticatedUsers = "S-1-5-11";
    private const string SidEveryone = "S-1-1-0";
    private const string SidCreatorOwner = "S-1-3-0";
    private const string SidOwnerRights = "S-1-3-4";
    private const string SidLocalService = "S-1-5-19";
    private const string SidAllAppPackages = "S-1-15-2-1";
    private const string SidAllRestrictedAppPackages = "S-1-15-2-2";

    /// <summary>Người dùng của kiosk, nhóm người dùng miền và tài khoản Administrator có sẵn của kiosk (SID giả lập).</summary>
    private const string SidKioskUser = "S-1-5-21-1000000001-1000000002-1000000003-1001";
    private const string SidDomainUsers = "S-1-5-21-1000000001-1000000002-1000000003-513";
    private const string SidBuiltInAdministrator = "S-1-5-21-1000000001-1000000002-1000000003-500";

    private const long FullControl = 0x1F01FF;
    private const long Modify = 0x1301BF;
    private const long ReadAndExecute = 0x1200A9;
    private const long ReadOnly = 0x120089;
    private const long GenericAll = 0x10000000;
    private const long GenericReadExecute = 0xA0000000;
    private const long AppendData = 0x4;

    private const string ModifyOnFile = "có quyền ghi, thêm file, nối, thêm thư mục con, xóa (0x1301BF)";
    private const string Windows10Warning =
        "Máy này chạy Windows 10 (bản dựng 19045). Windows 10 đã hết bản vá bảo mật thường kỳ và không nằm trong danh sách hệ điều hành Microsoft hỗ trợ cho .NET 10: chương trình điểm chỉ vẫn được cài theo quyết định 133, bệnh viện đã chấp nhận rủi ro này. Nên nâng máy lên Windows 11.";

    private const string KioskAddress = "https://phieudongthuan.benhvien.example";
    private const string Sdk = @"C:\Program Files\SecuGen\SDK";
    private const string SdkDll = @"C:\Program Files\SecuGen\SDK\sgfplib.dll";
    private const string GoodPackage = @"C:\Program Files\BTH-DOP\Goi\1a2b3c4\KioskFingerprintHelper";
    private const string SetupPackage = @"C:\Setup\goi-1a2b3c4\KioskFingerprintHelper";
    private const string InstallFolder = @"C:\Program Files\BTH-DOP\DiemChi";

    private const string SdkMessagePrefix =
        "Thư viện SecuGen chưa an toàn (chương trình điểm chỉ chạy bằng LOCAL SERVICE nạp sgfplib.dll và các DLL cùng thư mục: chỉ quản " +
        "trị được sửa các file đó và mọi thư mục chứa chúng): ";

    private const string SdkMessageSuffix =
        ". Chép (không di chuyển: file di chuyển giữ chủ sở hữu, quyền cũ) các file của SDK vào một thư mục thuộc C:\\Program Files mà chỉ " +
        "quản trị sửa được (ví dụ C:\\Program Files\\SecuGen\\SDK) bằng Windows PowerShell mở bằng \"Run as administrator\", rồi chạy lại " +
        "với -ThuMucSecuGen là thư mục đó.";

    private const string PackageMessagePrefix =
        "Thư mục gói chưa an toàn (chương trình điểm chỉ chép từ thư mục KioskFingerprintHelper\\ của gói sẽ chạy bằng LOCAL SERVICE: chỉ " +
        "quản trị được sửa các file đó và mọi thư mục chứa chúng): ";

    private const string PackageMessageSuffix =
        ". Giải nén gói vào một thư mục chỉ quản trị sửa được, ví dụ C:\\Program Files\\BTH-DOP\\Goi\\<mã gói>, bằng Expand-Archive trong " +
        "Windows PowerShell mở bằng \"Run as administrator\", rồi chạy script trong thư mục đó.";

    private const string InstallMessagePrefix =
        "Thư mục cài chưa an toàn (chương trình điểm chỉ chạy bằng LOCAL SERVICE từ thư mục này: chỉ quản trị được sửa các file trong đó và " +
        "mọi thư mục chứa nó): ";

    private const string InstallMessageSuffix =
        ". Chương trình điểm chỉ chưa chạy (tác vụ chưa đăng ký hoặc đang tắt). Chạy script với -GoCaiDat (xóa thư mục cài) rồi cài lại; " +
        "vẫn báo ở C:\\Program Files\\BTH-DOP thì xem docs/trien-khai.md, mục 11.";

    /// <summary>Dòng 2 của câu cuối khi cài xong (D10), đúng như docs/trien-khai.md mục 9b trích.</summary>
    private const string FinalStepTwo =
        "  2. Mở trang kiosk → giữ biểu tượng bệnh viện 3 giây → \"Dành cho nhân viên\" → \"Máy đọc vân tay\" → \"Kiểm tra\": phải báo " +
        "\"Sẵn sàng (…)\". Không có mục \"Máy đọc vân tay\" là máy chủ chưa bật điểm chỉ (Kiosk__Fingerprint__Enabled=true, " +
        "docs/trien-khai.md mục 5.56) hoặc kiosk chưa tải lại trang.";

    /// <summary>Quyền sửa một file hoặc thư mục chứa file, và tên quyền trong câu báo.</summary>
    private static readonly (long Bit, string Name)[] FileBits =
    [
        (0x2, "ghi, thêm file"), (0x4, "nối, thêm thư mục con"), (0x40, "xóa file, thư mục con"), (0x10000, "xóa"), (0x40000, "đổi quyền"),
        (0x80000, "chiếm quyền sở hữu"), (0x10000000, "toàn quyền (GENERIC_ALL)"), (0x40000000, "ghi (GENERIC_WRITE)"),
    ];

    /// <summary>Quyền sửa một thư mục cha: thêm file, thư mục mới (0x2, 0x4, GENERIC_WRITE) thì được.</summary>
    private static readonly long[] ParentBits = [0x40, 0x10000, 0x40000, 0x80000, 0x10000000];

    /// <summary>Quyền đọc, chạy, đọc ghi thuộc tính: không thay được nội dung, không đổi được quyền.</summary>
    private static readonly long[] HarmlessBits =
        [0x1, 0x8, 0x10, 0x20, 0x80, 0x100, 0x20000, 0x100000, 0x80000000, 0x20000000, ReadAndExecute, ReadOnly];

    /// <summary>Các tài khoản không phải quản trị: tài khoản nào có quyền sửa cũng làm script dừng.</summary>
    private static readonly string[] UntrustedSids =
    [
        SidKioskUser, "S-1-2-0", "S-1-2-1", "S-1-5-32-546", SidEveryone, "S-1-5-4", SidAuthenticatedUsers, SidUsers, SidDomainUsers,
        SidLocalService, "S-1-5-20", SidAllAppPackages, "S-1-5-32-547", "S-1-5-32-551", "S-1-5-80-0",
        "S-1-5-80-1000000001-1000000002-1000000003-1000000004-1000000005",
    ];

    private static readonly string[] TrustedSids = [SidSystem, SidAdministrators, SidTrustedInstaller];

    private static readonly string[] Kinds = ["file", "thu-muc", "thu-muc-cha"];

    /// <summary>
    /// Hàm giả cho phần kiểm tra quyền: hệ thống file giả <c>$heThong</c> (đường dẫn → mục), Get-MucCon, Get-ThongTinQuyen và tên
    /// tài khoản thay cho phần chỉ chạy trên Windows; vài hàm tạo đối tượng quyền cho Get-ViPhamQuyen.
    /// </summary>
    private const string AclFakes = """
        $heThong = [ordered]@{}
        function Read-HeThongGiaLap($json) {
            $ht = [ordered]@{}
            if ($null -ne $json) { foreach ($p in @($json.PSObject.Properties)) { $ht[$p.Name] = $p.Value } }
            return $ht
        }
        function Get-ChaGiaLap([string]$duongDan) {
            $i = $duongDan.TrimEnd('\').LastIndexOf('\')
            if ($i -lt 0) { return '' }
            $cha = $duongDan.Substring(0, $i)
            if ($cha -match '^[A-Za-z]:\z') { $cha += '\' }
            return $cha
        }
        function Get-MucCon([string]$thuMuc) {
            $muc = $heThong[$thuMuc]
            if ($null -eq $muc -or -not $muc.IsFolder) { throw "không có thư mục $thuMuc (giả lập)" }
            if ($muc.ListError) { throw 'Access to the path is denied. (giả lập)' }
            return @(foreach ($ten in @($heThong.Keys)) {
                    if ($ten -ne $thuMuc -and (Get-ChaGiaLap $ten) -eq $thuMuc) {
                        [pscustomobject]@{ DuongDan = $ten; LaThuMuc = [bool]$heThong[$ten].IsFolder; LienKet = [bool]$heThong[$ten].IsLink }
                    }
                })
        }
        function Get-ThongTinQuyen([string]$duongDan, [string]$loai) {
            $muc = $heThong[$duongDan]
            if ($null -eq $muc) { return [pscustomobject]@{ DuongDan = $duongDan; Loai = $loai; Loi = 'không có (giả lập)' } }
            $quyTac = @(@($muc.Rules) | Where-Object { $null -ne $_ } | ForEach-Object {
                    [pscustomobject]@{ Sid = [string]$_.Sid; Quyen = $_.Rights; Kieu = [string]$_.Type; ChiKeThua = [bool]$_.InheritOnly }
                })
            return [pscustomobject]@{
                DuongDan = $duongDan; Loai = $loai; LoaiODia = [string]$muc.DriveType; LienKet = [bool]$muc.IsLink
                ChuSoHuu = $muc.Owner; QuyTac = $quyTac; Loi = $muc.ReadError
            }
        }
        $tenGiaLap = @{
            'S-1-5-11' = 'NT AUTHORITY\Authenticated Users'; 'S-1-5-32-545' = 'BUILTIN\Users'; 'S-1-1-0' = 'Everyone'
            'S-1-5-19' = 'NT AUTHORITY\LOCAL SERVICE'
        }
        function Get-TenTaiKhoan([string]$sid) { return $tenGiaLap[$sid] }
        function New-DoiTuongGiaLap([string]$loai, $chu, $quyTac, [string]$duongDan = 'C:\Program Files\SecuGen\SDK\sgfplib.dll') {
            return [pscustomobject]@{ DuongDan = $duongDan; Loai = $loai; LoaiODia = 'Fixed'; LienKet = $false; ChuSoHuu = $chu; QuyTac = @($quyTac); Loi = $null }
        }
        function New-QuyTacGiaLap([string]$sid, $quyen, [string]$kieu = 'Allow', [bool]$chiKeThua = $false) {
            return [pscustomobject]@{ Sid = $sid; Quyen = $quyen; Kieu = $kieu; ChiKeThua = $chiKeThua }
        }
        function Get-DoiTuongText($doiTuong) { return @(@($doiTuong) | ForEach-Object { '{0}|{1}|{2}' -f $_.Loai, $_.DuongDan, [bool]$_.Loi }) }
        function Get-LoiNem([scriptblock]$khoi) {
            try {
                & $khoi | Out-Null
                return $null
            }
            catch {
                return $_.Exception.Message
            }
        }

        """;

    /// <summary>
    /// Hàm giả cho phần cài, gỡ: module giả ScheduledTasks (ghi lại mỗi lần gọi và -ErrorAction đã truyền; lệnh có trong
    /// <c>$global:LoiTai</c> báo lỗi bằng Write-Error như hàm CDXML), hàm giả cho các bước khác (ghi lại tên; có trong
    /// <c>$global:LoiTai</c> thì throw). Hàm có tên trong <c>$giuThat</c> giữ mã thật. Invoke-KichBan chạy một lần cài hoặc gỡ.
    /// Các lệnh New-ScheduledTask* chỉ nhận đúng tham số script dùng và trả đối tượng ghi lại giá trị đã truyền (Loai cho biết lệnh
    /// nào tạo); New-ScheduledTask trả tác vụ giữ hành động, lịch, tài khoản, thiết lập đã truyền; Register-ScheduledTask ghi tác vụ
    /// được đăng ký vào <c>$global:DaDangKy</c>.
    /// </summary>
    private const string FlowFakes = """
        $global:ErrorActionPreference = 'Continue'
        $global:GhiNhan = New-Object System.Collections.Generic.List[string]
        $global:LoiTai = @()
        $global:TacVu = $null
        $global:TacVuSauDangKy = $null
        $global:DaDangKy = $null
        $null = New-Module -Name GiaLapScheduledTasks -ScriptBlock {
            function ConvertTo-ThoiLuong($thamSo, [string]$ten) {
                if (-not $thamSo.ContainsKey($ten)) { return '' }
                return [System.Xml.XmlConvert]::ToString([timespan]$thamSo[$ten])
            }
            function Invoke-GiaLap([string]$ten, $thamSo) {
                $global:GhiNhan.Add($ten + ' EA=' + [string]$thamSo['ErrorAction'])
                if ($global:LoiTai -contains $ten) {
                    Write-Error "giả lập lỗi $ten"
                    return
                }
                switch ($ten) {
                    'Get-ScheduledTask' {
                        if ($null -eq $global:TacVu) {
                            Write-Error 'No MSFT_ScheduledTask objects found (giả lập).'
                            return
                        }
                        return $global:TacVu
                    }
                    'Register-ScheduledTask' {
                        $global:DaDangKy = [pscustomobject]@{
                            TaskPath = $thamSo['TaskPath']; TaskName = $thamSo['TaskName']; Force = [bool]$thamSo['Force']; InputObject = $thamSo['InputObject']
                        }
                        $global:TacVu = $global:TacVuSauDangKy
                        return $global:TacVu
                    }
                    'Unregister-ScheduledTask' { $global:TacVu = $null; return }
                    'Disable-ScheduledTask' { $global:TacVu.State = 'Disabled'; return $global:TacVu }
                    'Enable-ScheduledTask' { $global:TacVu.State = 'Ready'; return $global:TacVu }
                    'Start-ScheduledTask' { $global:TacVu.State = 'Running'; return }
                    'Stop-ScheduledTask' { return }
                    'New-ScheduledTaskAction' {
                        return [pscustomobject]@{ Loai = 'Action'; Execute = $thamSo['Execute']; Argument = $thamSo['Argument']; WorkingDirectory = $thamSo['WorkingDirectory'] }
                    }
                    'New-ScheduledTaskTrigger' {
                        # Mỗi lịch một Repetition riêng: lịch -Once có khoảng lặp, lịch -AtStartup không (như Windows).
                        $kieu = @(foreach ($k in @('AtStartup', 'Once')) { if ($thamSo[$k]) { $k } }) -join ','
                        $lap = [pscustomobject]@{ Interval = (ConvertTo-ThoiLuong $thamSo 'RepetitionInterval'); Duration = (ConvertTo-ThoiLuong $thamSo 'RepetitionDuration') }
                        return [pscustomobject]@{ Loai = 'Trigger'; Kieu = $kieu; CoGioBatDau = $thamSo.ContainsKey('At'); Repetition = $lap }
                    }
                    'New-ScheduledTaskPrincipal' {
                        return [pscustomobject]@{ Loai = 'Principal'; UserId = $thamSo['UserId']; LogonType = $thamSo['LogonType']; RunLevel = $thamSo['RunLevel'] }
                    }
                    'New-ScheduledTaskSettingsSet' {
                        return [pscustomobject]@{
                            Loai = 'Settings'; MultipleInstances = $thamSo['MultipleInstances']; ExecutionTimeLimit = (ConvertTo-ThoiLuong $thamSo 'ExecutionTimeLimit')
                            AllowStartIfOnBatteries = [bool]$thamSo['AllowStartIfOnBatteries']; DontStopIfGoingOnBatteries = [bool]$thamSo['DontStopIfGoingOnBatteries']
                            StartWhenAvailable = [bool]$thamSo['StartWhenAvailable']
                        }
                    }
                    'New-ScheduledTask' {
                        $hanhDong = @()
                        if ($thamSo.ContainsKey('Action')) { $hanhDong = @($thamSo['Action']) }
                        $lich = @()
                        if ($thamSo.ContainsKey('Trigger')) { $lich = @($thamSo['Trigger']) }
                        return [pscustomobject]@{
                            Loai = 'Task'; Action = $hanhDong; Trigger = $lich; Principal = $thamSo['Principal']; Settings = $thamSo['Settings']
                            Description = $thamSo['Description']
                        }
                    }
                    default { return [pscustomobject]@{ Lenh = $ten } }
                }
            }
            function Get-ScheduledTask { [CmdletBinding()] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Get-ScheduledTask' $PSBoundParameters }
            function Get-ScheduledTaskInfo { [CmdletBinding()] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Get-ScheduledTaskInfo' $PSBoundParameters }
            function Disable-ScheduledTask { [CmdletBinding()] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Disable-ScheduledTask' $PSBoundParameters }
            function Enable-ScheduledTask { [CmdletBinding()] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Enable-ScheduledTask' $PSBoundParameters }
            function Start-ScheduledTask { [CmdletBinding()] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Start-ScheduledTask' $PSBoundParameters }
            function Stop-ScheduledTask { [CmdletBinding()] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Stop-ScheduledTask' $PSBoundParameters }
            function Register-ScheduledTask { [CmdletBinding()] param([string]$TaskPath, [string]$TaskName, $InputObject, [switch]$Force) Invoke-GiaLap 'Register-ScheduledTask' $PSBoundParameters }
            function Unregister-ScheduledTask { [CmdletBinding(SupportsShouldProcess = $true)] param([Parameter(ValueFromRemainingArguments = $true)] $ThamSo) Invoke-GiaLap 'Unregister-ScheduledTask' $PSBoundParameters }
            function New-ScheduledTask { [CmdletBinding()] param($Action, $Trigger, $Principal, $Settings, [string]$Description) Invoke-GiaLap 'New-ScheduledTask' $PSBoundParameters }
            function New-ScheduledTaskAction { [CmdletBinding()] param([string]$Execute, [string]$Argument, [string]$WorkingDirectory) Invoke-GiaLap 'New-ScheduledTaskAction' $PSBoundParameters }
            function New-ScheduledTaskTrigger {
                [CmdletBinding()] param([switch]$AtStartup, [switch]$Once, [datetime]$At, [timespan]$RepetitionInterval, [timespan]$RepetitionDuration)
                Invoke-GiaLap 'New-ScheduledTaskTrigger' $PSBoundParameters
            }
            function New-ScheduledTaskPrincipal { [CmdletBinding()] param([string]$UserId, [string]$LogonType, [string]$RunLevel) Invoke-GiaLap 'New-ScheduledTaskPrincipal' $PSBoundParameters }
            function New-ScheduledTaskSettingsSet {
                [CmdletBinding()]
                param([string]$MultipleInstances, [timespan]$ExecutionTimeLimit, [switch]$AllowStartIfOnBatteries, [switch]$DontStopIfGoingOnBatteries, [switch]$StartWhenAvailable)
                Invoke-GiaLap 'New-ScheduledTaskSettingsSet' $PSBoundParameters
            }
            Export-ModuleMember -Function *-ScheduledTask*
        } | Import-Module -Global -PassThru

        $global:KetQuaGia = @{}
        $hamGia = {
            $ten = $MyInvocation.MyCommand.Name
            $global:GhiNhan.Add($ten)
            if ($global:LoiTai -contains $ten) { throw "giả lập lỗi $ten" }
            if ($global:KetQuaGia.ContainsKey($ten)) { return $global:KetQuaGia[$ten] }
        }
        foreach ($ten in @('Get-ThongTinHeDieuHanh', 'Test-QuanTri', 'Get-DuongDanDotnet', 'Assert-DotnetRuntime', 'Get-ThuVienSecuGen',
                'Assert-QuyenThuVien', 'Get-ThuMucChuongTrinhTrongGoi', 'Assert-QuyenThuMucGoi', 'Assert-TrinhDuyet', 'Write-CanhBaoThietBi',
                'Get-ThuMucCai', 'Get-DiaChiDaCai', 'Get-SoGoi', 'Stop-TienTrinhDiemChi', 'Assert-CongTrong', 'Copy-ChuongTrinh',
                'Assert-QuyenThuMucCai', 'Set-CauHinhDiemChi', 'Get-TenLocalService', 'Add-ChinhSachTrinhDuyet', 'Show-TrangThaiDiemChi',
                'Show-CspTrangKiosk', 'Remove-ChinhSachTrinhDuyet')) {
            if (@($giuThat) -notcontains $ten) { Set-Item -Path "function:$ten" -Value $hamGia }
        }
        $goiGiaLap = Join-Path $thuMucTam 'goi'
        $null = New-Item -ItemType Directory -Path $goiGiaLap -Force
        [System.IO.File]::WriteAllText((Join-Path $goiGiaLap 'appsettings.json'),
            '{"Helper":{"AllowedOrigin":""},"Reader":{"Kind":"SecuGen"},"SecuGen":{"LibraryPath":"","QualityMinimum":50,"FakeDetectionLevel":0}}')
        $caiGiaLap = Join-Path $thuMucTam 'cai'
        $global:KetQuaGia['Get-ThongTinHeDieuHanh'] = [pscustomobject]@{ BanDung = 22631; LoaiMay = 1; HeDieuHanh64 = $true; TienTrinh64 = $true; KienTruc = 'AMD64' }
        $global:KetQuaGia['Test-QuanTri'] = $true
        $global:KetQuaGia['Get-DuongDanDotnet'] = 'C:\Program Files\dotnet\dotnet.exe'
        $global:KetQuaGia['Get-ThuVienSecuGen'] = 'C:\Program Files\SecuGen\SDK\sgfplib.dll'
        $global:KetQuaGia['Get-ThuMucChuongTrinhTrongGoi'] = $goiGiaLap
        $global:KetQuaGia['Get-ThuMucCai'] = $caiGiaLap
        $global:KetQuaGia['Get-TenLocalService'] = 'NT AUTHORITY\LOCAL SERVICE'
        $DiaChiKiosk = 'https://phieudongthuan.benhvien.example'
        $ThuMucSecuGen = 'C:\Program Files\SecuGen\SDK'

        function New-TacVuGiaLap([string]$trangThai, [int]$soLich = 2) {
            $lich = @(1..$soLich | ForEach-Object { [pscustomobject]@{ Repetition = [pscustomobject]@{ Interval = 'PT1M'; Duration = '' } } })
            return [pscustomobject]@{ State = $trangThai; Triggers = $lich }
        }
        function Invoke-KichBan([string]$lenh, [string[]]$loiTai, $tacVu, $tacVuSauDangKy) {
            $global:GhiNhan.Clear()
            $global:LoiTai = @($loiTai)
            $global:TacVu = $tacVu
            $global:TacVuSauDangKy = $tacVuSauDangKy
            $global:DaDangKy = $null
            $script:DaThayDoi = $false
            $dong = New-Object System.Collections.Generic.List[string]
            $loi = $null
            try {
                & $lenh 2>&1 6>&1 | ForEach-Object { $dong.Add([string]$_) }
            }
            catch {
                $loi = $_.Exception.Message
            }
            $trangThai = $null
            if ($null -ne $global:TacVu) { $trangThai = [string]$global:TacVu.State }
            return [ordered]@{ loi = $loi; dong = $dong.ToArray(); goi = $global:GhiNhan.ToArray(); daThayDoi = [bool]$script:DaThayDoi; tacVu = $trangThai }
        }

        """;

    [Fact]
    public async Task Acl_ProgramFilesChainPasses_AndEveryDangerousRightFails()
    {
        long[] bits = [.. FileBits.Select(b => b.Bit), .. HarmlessBits];
        var run = await RunAsync(
            AclFakes + """
                $kq['matFile'] = $QuyenSuaFile
                $kq['matCha'] = $QuyenSuaThuMucCha
                foreach ($loai in @('file', 'thu-muc', 'thu-muc-cha')) {
                    foreach ($bit in @($vao.Bits)) {
                        $d = New-DoiTuongGiaLap $loai 'S-1-5-32-544' @(New-QuyTacGiaLap 'S-1-5-32-545' $bit) 'C:\Program Files\SecuGen\SDK\x'
                        $kq["$loai|$bit"] = @(Get-ViPhamQuyen @($d))
                    }
                }
                $heThong = Read-HeThongGiaLap $vao.Sdk
                $kq['chuoi'] = @(Get-ViPhamQuyen @(Get-DoiTuongThuVien 'C:\Program Files\SecuGen\SDK\sgfplib.dll'))
                """,
            new JsonObject { ["Bits"] = ToJson(bits), ["Sdk"] = SdkInProgramFiles().ToJson() });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        Assert.Equal(0x500D0046, result["matFile"]!.GetValue<long>());
        Assert.Equal(0x100D0040, result["matCha"]!.GetValue<long>());
        Assert.Empty(Strings(result["chuoi"]));
        foreach (var kind in new[] { "file", "thu-muc" })
        {
            foreach (var (bit, name) in FileBits)
            {
                Assert.Equal([$@"C:\Program Files\SecuGen\SDK\x: BUILTIN\Users có quyền {name} (0x{bit:X})"], Strings(result[$"{kind}|{bit}"]));
            }

            foreach (var bit in HarmlessBits)
            {
                Assert.True(Strings(result[$"{kind}|{bit}"]).Length == 0, $"{kind}: quyền 0x{bit:X} không phải quyền sửa.");
            }
        }

        foreach (var (bit, name) in FileBits)
        {
            string[] expected = ParentBits.Contains(bit) ? [$@"C:\Program Files\SecuGen\SDK\x: BUILTIN\Users có quyền {name} (0x{bit:X})"] : [];
            Assert.Equal(expected, Strings(result[$"thu-muc-cha|{bit}"]));
        }

        foreach (var bit in HarmlessBits)
        {
            Assert.True(Strings(result[$"thu-muc-cha|{bit}"]).Length == 0, $"thư mục cha: quyền 0x{bit:X} không phải quyền sửa.");
        }
    }

    [Fact]
    public async Task Acl_EveryOtherAccountFails_WhileAdministratorsCreatorOwnerOwnerRightsDenyAndInheritOnlyEntriesPass()
    {
        var run = await RunAsync(
            AclFakes + """
                foreach ($sid in @($vao.Untrusted)) {
                    $kq["khac|$sid"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap 'file' 'S-1-5-32-544' @(New-QuyTacGiaLap $sid 1245631)))
                }
                foreach ($loai in @('file', 'thu-muc', 'thu-muc-cha')) {
                    foreach ($sid in @($vao.Trusted)) {
                        $kq["tin|$sid|$loai"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap $loai $sid @((New-QuyTacGiaLap $sid 2032127), (New-QuyTacGiaLap $sid 268435456))))
                    }
                    $kq["creatorOwner|$loai"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap $loai 'S-1-5-32-544' @(New-QuyTacGiaLap 'S-1-3-0' 268435456)))
                    $kq["ownerRights|$loai"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap $loai 'S-1-5-32-544' @(New-QuyTacGiaLap 'S-1-3-4' 2032127)))
                    $kq["deny|$loai"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap $loai 'S-1-5-32-544' @(New-QuyTacGiaLap 'S-1-1-0' 2032127 'Deny')))
                    $kq["inheritOnly|$loai"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap $loai 'S-1-5-32-544' @(New-QuyTacGiaLap 'S-1-5-11' 1245631 'Allow' $true)))
                }
                $heThong = Read-HeThongGiaLap $vao.Sdk
                $kq['gocLaThuMucCha'] = @(Get-ViPhamQuyen @(Get-ThongTinQuyen 'C:\' 'thu-muc-cha'))
                $kq['gocLaThuMucDll'] = @(Get-ViPhamQuyen @(Get-ThongTinQuyen 'C:\' 'thu-muc'))
                $kq['programFiles'] = @(Get-ViPhamQuyen @(Get-ThongTinQuyen 'C:\Program Files' 'thu-muc-cha'))
                """,
            new JsonObject { ["Untrusted"] = ToJson(UntrustedSids), ["Trusted"] = ToJson(TrustedSids), ["Sdk"] = SdkInProgramFiles().ToJson() });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        foreach (var sid in UntrustedSids)
        {
            var line = Assert.Single(Strings(result[$"khac|{sid}"]));
            Assert.EndsWith(" " + ModifyOnFile, line, StringComparison.Ordinal);
            Assert.StartsWith(SdkDll + ": ", line, StringComparison.Ordinal);
        }

        foreach (var kind in Kinds)
        {
            foreach (var sid in TrustedSids)
            {
                Assert.Empty(Strings(result[$"tin|{sid}|{kind}"]));
            }

            Assert.Empty(Strings(result[$"creatorOwner|{kind}"]));
            Assert.Empty(Strings(result[$"ownerRights|{kind}"]));
            Assert.Empty(Strings(result[$"deny|{kind}"]));
            Assert.Empty(Strings(result[$"inheritOnly|{kind}"]));
        }

        // C:\ cho Authenticated Users tạo thư mục con (AppendData): được khi là thư mục cha, không được khi DLL nằm ngay trong C:\.
        Assert.Empty(Strings(result["gocLaThuMucCha"]));
        Assert.Equal([@"C:\: NT AUTHORITY\Authenticated Users có quyền nối, thêm thư mục con (0x4)"], Strings(result["gocLaThuMucDll"]));
        Assert.Empty(Strings(result["programFiles"]));
    }

    [Fact]
    public async Task Acl_WrongOwnerLinkNonFixedDriveAndUnreadableObjectsFail()
    {
        var run = await RunAsync(
            AclFakes + """
                foreach ($chu in @($vao.Owners)) {
                    $c = $chu
                    if ($c -eq '') { $c = $null }
                    $kq["chu|$chu"] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap 'file' $c @()))
                }
                foreach ($loai in @('file', 'thu-muc', 'thu-muc-cha')) {
                    $d = New-DoiTuongGiaLap $loai 'S-1-5-18' @()
                    $d.LienKet = $true
                    $kq["lienKet|$loai"] = @(Get-ViPhamQuyen @($d))
                }
                foreach ($oDia in @($vao.Drives)) {
                    $d = New-DoiTuongGiaLap 'thu-muc-cha' 'S-1-5-18' @()
                    $d.LoaiODia = $oDia
                    $kq["oDia|$oDia"] = @(Get-ViPhamQuyen @($d))
                }
                $d = New-DoiTuongGiaLap 'file' $null @(New-QuyTacGiaLap 'S-1-1-0' 2032127)
                $d.Loi = 'không đọc được quyền (giả lập)'
                $kq['loiDoc'] = @(Get-ViPhamQuyen @($d))
                $d = New-DoiTuongGiaLap 'file' 'S-1-5-21-1000000001-1000000002-1000000003-1001' @(New-QuyTacGiaLap 'S-1-5-32-545' 1245631)
                $d.LienKet = $true
                $d.LoaiODia = 'Network'
                $kq['nhieu'] = @(Get-ViPhamQuyen @($d, (New-DoiTuongGiaLap 'thu-muc' 'S-1-5-18' @()), $null, (New-DoiTuongGiaLap 'thu-muc-cha' 'S-1-5-32-545' @() 'C:\Program Files\SecuGen')))
                """,
            new JsonObject
            {
                ["Owners"] = ToJson([SidSystem, SidAdministrators, SidTrustedInstaller, SidKioskUser, SidUsers, ""]),
                ["Drives"] = ToJson(["Fixed", "Network", "Removable", "CDRom", "Ram", "Unknown", "NoRootDirectory", ""]),
            });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        foreach (var sid in TrustedSids)
        {
            Assert.Empty(Strings(result[$"chu|{sid}"]));
        }

        Assert.Equal([$"{SdkDll}: chủ sở hữu là {SidKioskUser}"], Strings(result[$"chu|{SidKioskUser}"]));
        Assert.Equal([$@"{SdkDll}: chủ sở hữu là BUILTIN\Users"], Strings(result[$"chu|{SidUsers}"]));
        Assert.Equal([$"{SdkDll}: chủ sở hữu là (không rõ)"], Strings(result["chu|"]));
        foreach (var kind in Kinds)
        {
            Assert.Equal([$"{SdkDll}: là liên kết (symbolic link, junction hoặc mount point)"], Strings(result[$"lienKet|{kind}"]));
        }

        Assert.Empty(Strings(result["oDia|Fixed"]));
        foreach (var drive in new[] { "Network", "Removable", "CDRom", "Ram", "Unknown", "NoRootDirectory" })
        {
            Assert.Equal([$"{SdkDll}: không ở ổ đĩa trong của kiosk ({drive})"], Strings(result[$"oDia|{drive}"]));
        }

        Assert.Equal([$"{SdkDll}: không ở ổ đĩa trong của kiosk (không phải ổ đĩa của kiosk)"], Strings(result["oDia|"]));
        Assert.Equal([$"{SdkDll}: không đọc được quyền (giả lập)"], Strings(result["loiDoc"]));
        Assert.Equal(
            [
                $"{SdkDll}: không ở ổ đĩa trong của kiosk (Network)",
                $"{SdkDll}: là liên kết (symbolic link, junction hoặc mount point)",
                $"{SdkDll}: chủ sở hữu là {SidKioskUser}",
                $@"{SdkDll}: BUILTIN\Users {ModifyOnFile}",
                @"C:\Program Files\SecuGen: chủ sở hữu là BUILTIN\Users",
            ],
            Strings(result["nhieu"]));
    }

    [Fact]
    public async Task Acl_ProblemLineNamesThePathTheAccountOrItsSidAndTheRights()
    {
        var run = await RunAsync(
            AclFakes + """
                $d = New-DoiTuongGiaLap 'file' 'S-1-5-32-544' @((New-QuyTacGiaLap 'S-1-5-32-545' 2), (New-QuyTacGiaLap 'S-1-1-0' -1073741824),
                    (New-QuyTacGiaLap 'S-1-5-32-545' 65536), (New-QuyTacGiaLap 'S-1-5-21-1000000001-1000000002-1000000003-513' 268435456)) 'C:\a\b.dll'
                $kq['gop'] = @(Get-ViPhamQuyen @($d))
                $kq['cha'] = @(Get-ViPhamQuyen @(New-DoiTuongGiaLap 'thu-muc-cha' 'S-1-5-18' @(New-QuyTacGiaLap 'S-1-5-11' 1245631) 'C:\SecuGen'))
                $kq['soQuyen'] = @((ConvertTo-SoQuyen $null), (ConvertTo-SoQuyen -1), (ConvertTo-SoQuyen ([int32]-2147483648)),
                    (ConvertTo-SoQuyen ([System.Security.AccessControl.FileSystemRights]::FullControl)), (ConvertTo-SoQuyen 1245631),
                    (ConvertTo-SoQuyen ([int64]4294967298)))
                $kq['ten'] = @((Get-TenHienThi 'S-1-5-11'), (Get-TenHienThi 'S-1-5-21-1-2-3-4'), (Get-TenHienThi ''))
                """);
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        // Các quy tắc của cùng một tài khoản gộp một dòng; GENERIC_READ | GENERIC_WRITE kiểu int (số âm) vẫn đọc đúng.
        Assert.Equal(
            [
                @"C:\a\b.dll: BUILTIN\Users có quyền ghi, thêm file, xóa (0x10002)",
                @"C:\a\b.dll: Everyone có quyền ghi (GENERIC_WRITE) (0xC0000000)",
                $@"C:\a\b.dll: {SidDomainUsers} có quyền toàn quyền (GENERIC_ALL) (0x10000000)",
            ],
            Strings(result["gop"]));
        Assert.Equal([@"C:\SecuGen: NT AUTHORITY\Authenticated Users có quyền xóa (0x1301BF)"], Strings(result["cha"]));
        Assert.Equal([0L, 4294967295L, 2147483648L, 2032127L, 1245631L, 2L], Longs(result["soQuyen"]));
        Assert.Equal([@"NT AUTHORITY\Authenticated Users", "S-1-5-21-1-2-3-4", "(không rõ)"], Strings(result["ten"]));
    }

    [Fact]
    public async Task SdkCheck_CoversCompanionDllsTheFolderAndEveryParent()
    {
        var withWritableCompanion = SdkInProgramFiles();
        withWritableCompanion[$@"{Sdk}\phu-tro-1.dll"] = new(false, SidAdministrators, [.. UnderProgramFilesAcl(), new(SidUsers, Modify)]);
        var unlistable = SdkInProgramFiles();
        unlistable[Sdk] = unlistable[Sdk] with { ListError = true };
        var run = await RunAsync(
            AclFakes + """
                $dll = 'C:\Program Files\SecuGen\SDK\sgfplib.dll'
                $heThong = Read-HeThongGiaLap $vao.Sdk
                $kq['doiTuong'] = @(Get-DoiTuongText (Get-DoiTuongThuVien $dll))
                $kq['tot'] = Get-LoiNem { Assert-QuyenThuVien $dll }
                $heThong = Read-HeThongGiaLap $vao.WritableCompanion
                $kq['dllPhu'] = Get-LoiNem { Assert-QuyenThuVien $dll }
                $heThong = Read-HeThongGiaLap $vao.UnderRoot
                $kq['duoiGoc'] = Get-LoiNem { Assert-QuyenThuVien 'C:\SecuGen\SDK\sgfplib.dll' }
                $heThong = Read-HeThongGiaLap $vao.Downloads
                $kq['taiVe'] = @(Get-ViPhamQuyen @(Get-DoiTuongThuVien 'C:\Users\kiosk\Downloads\SDK\sgfplib.dll'))
                $heThong = Read-HeThongGiaLap $vao.Unlistable
                $kq['khongLietKe'] = @(Get-ViPhamQuyen @(Get-DoiTuongThuVien $dll))
                """,
            new JsonObject
            {
                ["Sdk"] = SdkInProgramFiles().ToJson(),
                ["WritableCompanion"] = withWritableCompanion.ToJson(),
                ["UnderRoot"] = SdkUnderRootFolder().ToJson(),
                ["Downloads"] = SdkInDownloads().ToJson(),
                ["Unlistable"] = unlistable.ToJson(),
            });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        // Mọi *.dll khác trong thư mục (không phân biệt hoa thường), không lấy file khác, thư mục con hay thư mục tên *.dll.
        Assert.Equal(
            [
                $@"file|{SdkDll}|False", $@"file|{Sdk}\phu-tro-1.dll|False", $@"file|{Sdk}\PHU-TRO-2.DLL|False", $"thu-muc|{Sdk}|False",
                @"thu-muc-cha|C:\Program Files\SecuGen|False", @"thu-muc-cha|C:\Program Files|False", @"thu-muc-cha|C:\|False",
            ],
            Strings(result["doiTuong"]));
        Assert.Null(result["tot"]);
        Assert.Equal(SdkMessagePrefix + $@"{Sdk}\phu-tro-1.dll: BUILTIN\Users {ModifyOnFile}" + SdkMessageSuffix, Text(result["dllPhu"]));

        // Thư mục SDK sạch nhưng thư mục chứa nó nhận "Authenticated Users: Modify" của C:\: đổi tên được thư mục cha rồi tạo SDK giả.
        Assert.Equal(
            SdkMessagePrefix + @"C:\SecuGen: NT AUTHORITY\Authenticated Users có quyền xóa (0x1301BF)" + SdkMessageSuffix,
            Text(result["duoiGoc"]));
        Assert.DoesNotContain("bỏ các quyền", Text(result["duoiGoc"]), StringComparison.Ordinal);

        var downloads = Strings(result["taiVe"]);
        Assert.Contains($@"C:\Users\kiosk\Downloads\SDK\sgfplib.dll: chủ sở hữu là {SidKioskUser}", downloads);
        Assert.Contains(
            $@"C:\Users\kiosk\Downloads\SDK\sgfplib.dll: {SidKioskUser} có quyền ghi, thêm file, nối, thêm thư mục con, xóa file, thư mục con, xóa, đổi quyền, chiếm quyền sở hữu (0x1F01FF)",
            downloads);
        Assert.Contains($@"C:\Users\kiosk: {SidKioskUser} có quyền xóa file, thư mục con, xóa, đổi quyền, chiếm quyền sở hữu (0x1F01FF)", downloads);
        Assert.DoesNotContain(downloads, l => l.StartsWith(@"C:\Users:", StringComparison.Ordinal) || l.StartsWith(@"C:\:", StringComparison.Ordinal));
        Assert.Equal(
            [$"{Sdk}: không liệt kê được các file trong thư mục (Access to the path is denied. (giả lập))"],
            Strings(result["khongLietKe"]));
    }

    [Fact]
    public async Task PackageAndInstallChecks_CoverEveryFileSubfolderAndParent_AndGiveTheirOwnAdvice()
    {
        var run = await RunAsync(
            AclFakes + """
                $goiTot = 'C:\Program Files\BTH-DOP\Goi\1a2b3c4\KioskFingerprintHelper'
                $heThong = Read-HeThongGiaLap $vao.Tree
                $kq['cay'] = @(Get-DoiTuongText (Get-DoiTuongThuMucChuongTrinh $goiTot))
                $kq['cayViPham'] = @(Get-ViPhamQuyen @(Get-DoiTuongThuMucChuongTrinh $goiTot))
                $heThong = Read-HeThongGiaLap $vao.GoodPackage
                $kq['goiTot'] = Get-LoiNem { Assert-QuyenThuMucGoi $goiTot }
                $heThong = Read-HeThongGiaLap $vao.SetupPackage
                $kq['goiSetup'] = Get-LoiNem { Assert-QuyenThuMucGoi 'C:\Setup\goi-1a2b3c4\KioskFingerprintHelper' }
                $heThong = Read-HeThongGiaLap $vao.GoodInstall
                $kq['caiTot'] = Get-LoiNem { Assert-QuyenThuMucCai 'C:\Program Files\BTH-DOP\DiemChi' }
                $heThong = Read-HeThongGiaLap $vao.LooseInstall
                $kq['caiLong'] = Get-LoiNem { Assert-QuyenThuMucCai 'C:\Program Files\BTH-DOP\DiemChi' }
                """,
            new JsonObject
            {
                ["Tree"] = PackageTree().ToJson(),
                ["GoodPackage"] = PackageInProgramFiles().ToJson(),
                ["SetupPackage"] = PackageInSetupFolder().ToJson(),
                ["GoodInstall"] = InstallFolderFs(loose: false).ToJson(),
                ["LooseInstall"] = InstallFolderFs(loose: true).ToJson(),
            });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        // Mọi file (quy tắc file), thư mục con (quy tắc thư mục chứa file), không đi vào liên kết; thư mục không liệt kê được bị báo.
        Assert.Equal(
            [
                $@"file|{GoodPackage}\KioskFingerprint.Helper.dll|False", $@"file|{GoodPackage}\appsettings.json|False",
                $@"thu-muc|{GoodPackage}\runtimes|False", $@"thu-muc|{GoodPackage}\lien-ket|False", $@"thu-muc|{GoodPackage}\khoa|False",
                $@"thu-muc|{GoodPackage}\runtimes\win|False", $@"thu-muc|{GoodPackage}\khoa|True", $@"file|{GoodPackage}\runtimes\win\a.dll|False",
                $"thu-muc|{GoodPackage}|False", @"thu-muc-cha|C:\Program Files\BTH-DOP\Goi\1a2b3c4|False",
                @"thu-muc-cha|C:\Program Files\BTH-DOP\Goi|False", @"thu-muc-cha|C:\Program Files\BTH-DOP|False",
                @"thu-muc-cha|C:\Program Files|False", @"thu-muc-cha|C:\|False",
            ],
            Strings(result["cay"]));
        Assert.Equal(
            [
                $@"{GoodPackage}\lien-ket: là liên kết (symbolic link, junction hoặc mount point)",
                $@"{GoodPackage}\khoa: không liệt kê được các file trong thư mục (Access to the path is denied. (giả lập))",
            ],
            Strings(result["cayViPham"]));
        Assert.Null(result["goiTot"]);

        // Gói giải nén vào C:\Setup: mọi file, thư mục nhận "Authenticated Users: Modify" của C:\ (C:\ thì được, chỉ tạo thư mục).
        const string authenticatedUsers = @"NT AUTHORITY\Authenticated Users";
        Assert.Equal(
            PackageMessagePrefix + string.Join(
                "; ",
                $@"{SetupPackage}\KioskFingerprint.Helper.dll: {authenticatedUsers} {ModifyOnFile}",
                $@"{SetupPackage}\appsettings.json: {authenticatedUsers} {ModifyOnFile}",
                $"{SetupPackage}: {authenticatedUsers} {ModifyOnFile}",
                $@"C:\Setup\goi-1a2b3c4: {authenticatedUsers} có quyền xóa (0x1301BF)",
                $@"C:\Setup: {authenticatedUsers} có quyền xóa (0x1301BF)") + PackageMessageSuffix,
            Text(result["goiSetup"]));

        Assert.Null(result["caiTot"]);
        Assert.Equal(
            InstallMessagePrefix + string.Join(
                "; ",
                $@"{InstallFolder}\KioskFingerprint.Helper.dll: BUILTIN\Users {ModifyOnFile}",
                $@"{InstallFolder}: BUILTIN\Users {ModifyOnFile}",
                $@"C:\Program Files\BTH-DOP: chủ sở hữu là {SidKioskUser}") + InstallMessageSuffix,
            Text(result["caiLong"]));
    }

    /// <summary>
    /// Rà soát 2, R2-2: chủ sở hữu bị báo là chính tài khoản đang chạy script (cài bằng tài khoản Administrator có sẵn, khi UAC tắt
    /// hay tạo khi chưa mở bằng "Run as administrator") thì câu báo có thêm một dòng nói nguyên nhân và cách sửa. Chủ sở hữu là tài
    /// khoản khác, tài khoản đang chạy là tài khoản quản trị tin cậy hay không đọc được thì không có dòng đó.
    /// </summary>
    [Fact]
    public async Task PermissionChecks_ExplainAnOwnerThatIsTheAccountRunningTheScript()
    {
        var sdk = SdkInProgramFiles();
        sdk[Sdk] = sdk[Sdk] with { Owner = SidBuiltInAdministrator };
        sdk[SdkDll] = sdk[SdkDll] with { Owner = SidBuiltInAdministrator };
        var package = PackageInProgramFiles();
        package[GoodPackage] = package[GoodPackage] with { Owner = SidBuiltInAdministrator };
        var install = InstallFolderFs(loose: false);
        install[@"C:\Program Files\BTH-DOP"] = install[@"C:\Program Files\BTH-DOP"] with { Owner = SidBuiltInAdministrator };
        string[] runners = [SidBuiltInAdministrator, SidKioskUser, SidAdministrators, SidSystem, ""];
        var run = await RunAsync(
            AclFakes + """
                $tenGiaLap['S-1-5-21-1000000001-1000000002-1000000003-500'] = 'KIOSK-GIA-LAP\Administrator'
                function Get-SidNguoiChay { return $global:SidNguoiChay }
                foreach ($sid in @($vao.Runners)) {
                    $global:SidNguoiChay = $sid
                    $heThong = Read-HeThongGiaLap $vao.Sdk
                    $kq["sdk|$sid"] = Get-LoiNem { Assert-QuyenThuVien 'C:\Program Files\SecuGen\SDK\sgfplib.dll' }
                    $heThong = Read-HeThongGiaLap $vao.Package
                    $kq["goi|$sid"] = Get-LoiNem { Assert-QuyenThuMucGoi 'C:\Program Files\BTH-DOP\Goi\1a2b3c4\KioskFingerprintHelper' }
                    $heThong = Read-HeThongGiaLap $vao.Install
                    $kq["cai|$sid"] = Get-LoiNem { Assert-QuyenThuMucCai 'C:\Program Files\BTH-DOP\DiemChi' }
                    $heThong = Read-HeThongGiaLap $vao.Downloads
                    $kq["taiVe|$sid"] = Get-LoiNem { Assert-QuyenThuVien 'C:\Users\kiosk\Downloads\SDK\sgfplib.dll' }
                }
                """,
            new JsonObject
            {
                ["Runners"] = ToJson(runners),
                ["Sdk"] = sdk.ToJson(),
                ["Package"] = package.ToJson(),
                ["Install"] = install.ToJson(),
                ["Downloads"] = SdkInDownloads().ToJson(),
            });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        const string administrator = @"KIOSK-GIA-LAP\Administrator";
        var sdkMessage = SdkMessagePrefix + $"{SdkDll}: chủ sở hữu là {administrator}; {Sdk}: chủ sở hữu là {administrator}" + SdkMessageSuffix;
        var packageMessage = PackageMessagePrefix + $"{GoodPackage}: chủ sở hữu là {administrator}" + PackageMessageSuffix;
        var installMessage = InstallMessagePrefix + $@"C:\Program Files\BTH-DOP: chủ sở hữu là {administrator}" + InstallMessageSuffix;
        Assert.Equal(sdkMessage + OwnerHint(administrator), Text(result[$"sdk|{SidBuiltInAdministrator}"]));
        Assert.Equal(packageMessage + OwnerHint(administrator), Text(result[$"goi|{SidBuiltInAdministrator}"]));
        Assert.Equal(installMessage + OwnerHint(administrator), Text(result[$"cai|{SidBuiltInAdministrator}"]));
        Assert.EndsWith(SdkMessageSuffix, Text(result[$"taiVe|{SidBuiltInAdministrator}"]), StringComparison.Ordinal);

        // SDK trong Downloads do người dùng kiosk tạo (không mở bằng "Run as administrator"), script chạy bằng chính tài khoản đó.
        var downloads = Text(result[$"taiVe|{SidKioskUser}"]);
        Assert.Contains($@"C:\Users\kiosk\Downloads\SDK\sgfplib.dll: chủ sở hữu là {SidKioskUser}", downloads, StringComparison.Ordinal);
        Assert.EndsWith(SdkMessageSuffix + OwnerHint(SidKioskUser), downloads, StringComparison.Ordinal);
        foreach (var runner in runners.Where(r => r != SidBuiltInAdministrator))
        {
            Assert.Equal(sdkMessage, Text(result[$"sdk|{runner}"]));
            Assert.Equal(packageMessage, Text(result[$"goi|{runner}"]));
            Assert.Equal(installMessage, Text(result[$"cai|{runner}"]));
        }

        foreach (var runner in runners.Where(r => r != SidKioskUser))
        {
            Assert.EndsWith(SdkMessageSuffix, Text(result[$"taiVe|{runner}"]), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Rà soát 2, R2-7: ví dụ đường dẫn trong câu báo lấy từ %ProgramFiles% của kiosk, không viết cứng C:\Program Files (Windows cài
    /// ở ổ khác thì ví dụ vẫn đúng).
    /// </summary>
    [Fact]
    public async Task AdviceMessages_TakeTheirExamplePathsFromProgramFiles()
    {
        const string programFiles = @"D:\Program Files";
        var run = await RunAsync(
            AclFakes + """
                $env:ProgramFiles = 'D:\Program Files'
                $heThong = Read-HeThongGiaLap $vao.UnderRoot
                $kq['sdk'] = Get-LoiNem { Assert-QuyenThuVien 'C:\SecuGen\SDK\sgfplib.dll' }
                $heThong = Read-HeThongGiaLap $vao.SetupPackage
                $kq['goi'] = Get-LoiNem { Assert-QuyenThuMucGoi 'C:\Setup\goi-1a2b3c4\KioskFingerprintHelper' }
                $kq['khongCoThuMuc'] = Get-LoiNem { Get-ThuVienSecuGen (Join-Path $thuMucTam 'khong-co') }
                $kq['dotnet'] = Get-LoiNem { Assert-DotnetRuntime (Join-Path $thuMucTam 'dotnet.exe') }
                $DiaChiKiosk = 'https://phieudongthuan.benhvien.example'
                $ThuMucSecuGen = ''
                $kq['thieuSdk'] = Get-LoiNem { Invoke-CaiDat }
                """,
            new JsonObject { ["UnderRoot"] = SdkUnderRootFolder().ToJson(), ["SetupPackage"] = PackageInSetupFolder().ToJson() });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        string OnD(string message) => message.Replace(@"C:\Program Files", programFiles, StringComparison.Ordinal);
        Assert.Equal(
            SdkMessagePrefix + @"C:\SecuGen: NT AUTHORITY\Authenticated Users có quyền xóa (0x1301BF)" + OnD(SdkMessageSuffix),
            Text(result["sdk"]));
        Assert.EndsWith(OnD(PackageMessageSuffix), Text(result["goi"]), StringComparison.Ordinal);
        Assert.EndsWith(
            @". -ThuMucSecuGen là thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro, ví dụ D:\Program Files\SecuGen\SDK.",
            Text(result["khongCoThuMuc"]),
            StringComparison.Ordinal);
        Assert.EndsWith(
            @": Cài .NET Runtime 10 và ASP.NET Core Runtime 10 bản Windows x64 vào thư mục mặc định D:\Program Files\dotnet (không cần Hosting Bundle) rồi chạy lại.",
            Text(result["dotnet"]),
            StringComparison.Ordinal);
        Assert.Equal(
            @"Thiếu -ThuMucSecuGen: thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro trên kiosk, ví dụ -ThuMucSecuGen 'D:\Program Files\SecuGen\SDK'.",
            Text(result["thieuSdk"]));
        Assert.All(
            new[] { "sdk", "goi", "khongCoThuMuc", "dotnet", "thieuSdk" },
            name => Assert.DoesNotContain(@"C:\Program Files", Text(result[name]), StringComparison.Ordinal));
    }

    [Fact]
    public async Task FolderWalk_OnARealFolder_ReportsLinksWithoutFollowingThem_AndUnreadableObjectsFail()
    {
        var run = await RunAsync("""
            $goc = Join-Path $thuMucTam 'that'
            $kfh = Join-Path $goc 'KioskFingerprintHelper'
            $null = New-Item -ItemType Directory -Path (Join-Path $kfh 'con') -Force
            Set-Content -LiteralPath (Join-Path $kfh 'a.dll') -Value 'x'
            Set-Content -LiteralPath (Join-Path (Join-Path $kfh 'con') 'b.json') -Value 'x'
            $ngoai = Join-Path $thuMucTam 'ngoai'
            $null = New-Item -ItemType Directory -Path $ngoai -Force
            Set-Content -LiteralPath (Join-Path $ngoai 'la.dll') -Value 'x'
            $kq['taoLienKet'] = $true
            try {
                $null = New-Item -ItemType SymbolicLink -Path (Join-Path $kfh 'lien-ket') -Target $ngoai
            }
            catch {
                $kq['taoLienKet'] = $false
            }
            $kq['mucCon'] = @(Get-MucCon $kfh | ForEach-Object { '{0}|{1}|{2}' -f (Split-Path -Leaf $_.DuongDan), $_.LaThuMuc, $_.LienKet } | Sort-Object)
            $kq['thuThapLoi'] = @(Get-ViPhamQuyen @(Get-ThongTinQuyen 'C:\khong-co\sgfplib.dll' 'file'))
            function Get-ThongTinQuyen([string]$duongDan, [string]$loai) { return [pscustomobject]@{ DuongDan = $duongDan; Loai = $loai } }
            $kq['duyet'] = @(Get-DoiTuongThuMucChuongTrinh $kfh | Where-Object { $_.Loai -ne 'thu-muc-cha' } |
                ForEach-Object { '{0}|{1}' -f $_.Loai, $_.DuongDan.Substring($goc.Length).Replace('\', '/') } | Sort-Object)
            """);
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        var unreadable = Assert.Single(Strings(result["thuThapLoi"]));
        Assert.StartsWith(@"C:\khong-co\sgfplib.dll: không đọc được quyền (", unreadable, StringComparison.Ordinal);
        if (!result["taoLienKet"]!.GetValue<bool>())
        {
            // Windows không bật Developer Mode thì không tạo được liên kết; máy build CI (ubuntu) luôn tạo được.
            Assert.NotEqual("true", Environment.GetEnvironmentVariable("CI"));
            return;
        }

        Assert.Equal(["a.dll|False|False", "con|True|False", "lien-ket|True|True"], Strings(result["mucCon"]));
        Assert.Equal(
            [
                "file|/KioskFingerprintHelper/a.dll", "file|/KioskFingerprintHelper/con/b.json", "thu-muc|/KioskFingerprintHelper",
                "thu-muc|/KioskFingerprintHelper/con", "thu-muc|/KioskFingerprintHelper/lien-ket",
            ],
            Strings(result["duyet"]));
    }

    [Fact]
    public async Task PathRules_ParentsRootsAndTheSecuGenLibraryPath()
    {
        string[] parents =
        [
            SdkDll, InstallFolder, @"C:\a", @"C:\a\", @"C:\", @"d:\x\y", @"\\may\chia\a\b", @"SDK\sgfplib.dll", "", @"C:\a\\b",
        ];
        string[] roots = [@"C:\x", @"\\may\chia\x", @"x\y", "C:x", @"\\?\C:\x", ""];
        string[] accepted = [SdkDll, "c:/SDK/SGFPLIB.DLL", @"D:\sgfplib.dll"];
        string[] rejected =
        [
            @"\\may\chia\sgfplib.dll", @"\\?\C:\SDK\sgfplib.dll", @"\\.\C:\SDK\sgfplib.dll", "sgfplib.dll", @"SDK\sgfplib.dll", @".\sgfplib.dll",
            "C:sgfplib.dll", @"C:\SDK\sgfplib.dll.bak", @"C:\SDK\khac.dll", @"C:\SDK\sgfplib.dll:luong", @"C:\SDK?\sgfplib.dll",
            @"C:\SDK\sgfp*.dll", @"C:\SDK\<\sgfplib.dll", @"C:\SDK\|\sgfplib.dll", "C:\\SDK\\\"\\sgfplib.dll", "C:\\SDK\u0001\\sgfplib.dll", "",
            "C:", @"1:\sgfplib.dll", "/sgfplib.dll",

            // Tên file chỉ có đuôi "sgfplib.dll": không phải thư viện SecuGen (D5, như chương trình điểm chỉ).
            @"C:\SDK\xsgfplib.dll", @"C:\SDK\khong-phai-sgfplib.dll",
        ];
        var run = await RunAsync(
            """
            $kq['cha'] = @(foreach ($p in @($vao.Parents)) { , @(Get-ThuMucCha $p) })
            $kq['goc'] = @(foreach ($p in @($vao.Roots)) { Get-GocDuongDan $p })
            $kq['secuGen'] = @(foreach ($p in @($vao.SecuGen)) { Test-DuongDanSecuGen $p })
            """,
            new JsonObject { ["Parents"] = ToJson(parents), ["Roots"] = ToJson(roots), ["SecuGen"] = ToJson([.. accepted, .. rejected]) });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        var parentLists = result["cha"]!.AsArray().Select(Strings).ToArray();
        Assert.Equal(parents.Length, parentLists.Length);
        Assert.Equal([Sdk, @"C:\Program Files\SecuGen", @"C:\Program Files", @"C:\"], parentLists[0]);
        Assert.Equal([@"C:\Program Files\BTH-DOP", @"C:\Program Files", @"C:\"], parentLists[1]);
        Assert.Equal([@"C:\"], parentLists[2]);
        Assert.Equal([@"C:\"], parentLists[3]);
        Assert.Empty(parentLists[4]);
        Assert.Equal([@"d:\x", @"d:\"], parentLists[5]);
        Assert.Equal([@"\\may\chia\a", @"\\may\chia"], parentLists[6]);
        Assert.Empty(parentLists[7]);
        Assert.Empty(parentLists[8]);
        Assert.Equal([@"C:\a", @"C:\"], parentLists[9]);

        // Đường dẫn thiết bị (\\?\) không có gốc là ký tự ổ đĩa: Get-ThongTinQuyen không đọc được loại ổ đĩa, Get-ViPhamQuyen báo.
        Assert.Equal([@"C:\", @"\\may\chia", "", "", @"\\?\C:", ""], Strings(result["goc"]));

        var secuGen = result["secuGen"]!.AsArray().Select(n => n!.GetValue<bool>()).ToArray();
        for (var i = 0; i < accepted.Length + rejected.Length; i++)
        {
            var path = i < accepted.Length ? accepted[i] : rejected[i - accepted.Length];
            Assert.True(secuGen[i] == i < accepted.Length, $"Test-DuongDanSecuGen '{path}' phải là {i < accepted.Length}.");
        }
    }

    [Fact]
    public async Task ConfigFileAcl_MustBeProtected_AndOnlyLetLocalServiceRead()
    {
        var run = await RunAsync("""
            function New-QuyTacCauHinh([string]$sid, $quyen, [string]$kieu = 'Allow') {
                return [pscustomobject]@{ AccessControlType = $kieu; IdentityReference = [pscustomobject]@{ Value = $sid }; FileSystemRights = $quyen }
            }
            $dung = @((New-QuyTacCauHinh 'S-1-5-32-544' 2032127), (New-QuyTacCauHinh 'S-1-5-18' 2032127), (New-QuyTacCauHinh 'S-1-5-19' 1179785))
            $kq['dung'] = @(Get-LoiQuyenCauHinh $true $dung)
            $kq['keThua'] = @(Get-LoiQuyenCauHinh $false $dung)
            $kq['themSid'] = @(Get-LoiQuyenCauHinh $true ($dung + @(New-QuyTacCauHinh 'S-1-5-32-545' 1179817)))
            $kq['localServiceSua'] = @(Get-LoiQuyenCauHinh $true @((New-QuyTacCauHinh 'S-1-5-32-544' 2032127), (New-QuyTacCauHinh 'S-1-5-19' 1245631)))
            $kq['khongLocalService'] = @(Get-LoiQuyenCauHinh $true @((New-QuyTacCauHinh 'S-1-5-32-544' 2032127), (New-QuyTacCauHinh 'S-1-5-18' 2032127)))
            $kq['tuChoi'] = @(Get-LoiQuyenCauHinh $true ($dung + @(New-QuyTacCauHinh 'S-1-1-0' 2032127 'Deny')))
            """);
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        Assert.Empty(Strings(result["dung"]));
        Assert.Equal(["còn kế thừa quyền của thư mục"], Strings(result["keThua"]));
        Assert.Equal(["còn quyền cho S-1-5-32-545 (1179817)"], Strings(result["themSid"]));
        Assert.Equal(["LOCAL SERVICE có quyền ngoài quyền đọc (1245631)"], Strings(result["localServiceSua"]));
        Assert.Equal(["LOCAL SERVICE không đọc được file"], Strings(result["khongLocalService"]));
        Assert.Empty(Strings(result["tuChoi"]));
    }

    [Fact]
    public async Task KioskAddress_IsNormalizedLikeTheHelper_AndEverythingElseIsRefused()
    {
        (string Input, string Expected)[] accepted =
        [
            (KioskAddress, KioskAddress), ("HTTPS://PhieuDongThuan.BenhVien.Example/", KioskAddress), (KioskAddress + ":443", KioskAddress),
            (KioskAddress + ":8443", KioskAddress + ":8443"), ("https://bệnhviện.example", "https://xn--bnhvin-ik8be.example"),
            ("https://xn--bnhvin-ik8be.example", "https://xn--bnhvin-ik8be.example"),
            ("https://XN--BNHVIN-IK8BE.example", "https://xn--bnhvin-ik8be.example"), ("https://10.0.0.5", "https://10.0.0.5"),
            ("https://[::1]", "https://[::1]"), ("https://host.example:00443", "https://host.example"),
            (" https://host.example ", "https://host.example"), ("https://host.example:1", "https://host.example:1"),
            ("https://host.example:65535", "https://host.example:65535"),
        ];
        string[] rejected =
        [
            KioskAddress + "/kiosk", KioskAddress + "?x", KioskAddress + "#x", "https://user@host.example", "https://*.example",
            "https://010.0.0.5", "https://10.0.0", "https://0x7f.0.0.1", "https://[::ffff:192.0.2.1]", "https://host.example:0",
            "https://host.example:65536", "https://host.example:99999999999", "https://host.example.", "https://host..example",
            "https://-host.example", "https://host.example//", @"https://host.example\", "https://host.example:", "https://host_name.example",
            "https://xn--bnhvin-zsa7an.example", "https://ho st.example", "https://straße.example", "ftp://host.example", "host.example",
            "https://",

            // IPv4 viết dạng IPv6 bằng số thập lục phân (::ffff:c000:201, ::c000:201): .NET viết lại thành ::ffff:192.0.2.1, ::192.0.2.1.
            "https://[::ffff:c000:201]", "https://[::c000:201]",

            // Cổng 10 chữ số vượt Int32 (2^32 + 443 cắt về Int32 là 443): câu báo địa chỉ sai, không phải lỗi đổi kiểu số.
            "https://host.example:9999999999", "https://host.example:4294967739",

            // Dấu "/" cuối theo sau là ký tự mà phép so theo văn hóa (toán tử -cne) bỏ qua: script so từng ký tự như chương trình điểm chỉ.
            "https://host.example/\u00ad", "https://host.example/\u200b", "https://host.example/\u00ad\u200b",
        ];
        var run = await RunAsync(
            """
            $kq['cauSai'] = $CauDiaChiSai
            $kq['ketQua'] = @(foreach ($d in @($vao.Addresses)) {
                    try { 'OK ' + (ConvertTo-DiaChiKiosk $d) } catch { 'LOI ' + $_.Exception.Message }
                })
            """,
            new JsonObject { ["Addresses"] = ToJson([.. accepted.Select(a => a.Input), .. rejected, "http://host.example", "", "   "]) });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        var wrong = "LOI " + Text(result["cauSai"]);
        var outcomes = Strings(result["ketQua"]);
        for (var i = 0; i < accepted.Length; i++)
        {
            Assert.True(outcomes[i] == "OK " + accepted[i].Expected, $"'{accepted[i].Input}': {outcomes[i]}");
        }

        for (var i = 0; i < rejected.Length; i++)
        {
            Assert.True(outcomes[accepted.Length + i] == wrong, $"'{rejected[i]}' phải bị từ chối: {outcomes[accepted.Length + i]}");
        }

        var last = accepted.Length + rejected.Length;
        Assert.Equal("LOI -DiaChiKiosk phải dùng https (địa chỉ trang kiosk của bệnh viện), ví dụ https://phieudongthuan.benhvien.example.", outcomes[last]);
        Assert.StartsWith("LOI Thiếu -DiaChiKiosk", outcomes[last + 1], StringComparison.Ordinal);
        Assert.StartsWith("LOI Thiếu -DiaChiKiosk", outcomes[last + 2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfigJson_IsAsciiAndRoundTrips_KeepingThePackageQualitySettings()
    {
        string[] values = ["a\"b", @"C:\x\y", "dòng1\nTab\t", "\u0001", "Bộ SDK", "\u007f", "/", "", "'đơn'"];
        const string libraryPath = "C:\\Program Files\\SecuGen\\Bộ SDK \"thử\"\\sgfplib.dll";
        string[] broken =
        [
            """{"SecuGen":{"QualityMinimum":0}}""", """{"SecuGen":{"QualityMinimum":101}}""", """{"SecuGen":{"QualityMinimum":"5x"}}""",
            """{"SecuGen":{"FakeDetectionLevel":10}}""", """{"Logging":{}}""", """{"Helper":{"Port":1}}""", """{"Reader":"SecuGen"}""",
            "không phải json", "[1,2]",
        ];
        var run = await RunAsync(
            """
            $kq['json'] = @(foreach ($s in @($vao.Values)) { ConvertTo-ChuoiJson $s })
            $kq['khoiPhuc'] = @(foreach ($s in @($vao.Values)) { ConvertTo-ChuoiJson $s | ConvertFrom-Json })
            $noiDung = New-NoiDungCauHinh $vao.Package 'https://phieudongthuan.benhvien.example' $vao.LibraryPath
            $kq['noiDung'] = $noiDung
            $doc = $noiDung | ConvertFrom-Json
            $kq['allowedOrigin'] = $doc.Helper.AllowedOrigin
            $kq['kind'] = $doc.Reader.Kind
            $kq['libraryPath'] = $doc.SecuGen.LibraryPath
            $kq['quality'] = $doc.SecuGen.QualityMinimum
            $kq['fake'] = $doc.SecuGen.FakeDetectionLevel
            $kq['macDinh'] = New-NoiDungCauHinh '{"Helper":{"AllowedOrigin":""},"Reader":{"Kind":"SecuGen"}}' 'https://a.example' 'C:\SDK\sgfplib.dll'
            $kq['hong'] = @(foreach ($goi in @($vao.Broken)) { Get-LoiNem { New-NoiDungCauHinh $goi 'https://a.example' 'C:\SDK\sgfplib.dll' } })
            """.Insert(0, AclFakes),
            new JsonObject
            {
                ["Values"] = ToJson(values),
                ["Package"] = """{"Helper":{"AllowedOrigin":"https://cu.example"},"Reader":{"Kind":"SecuGen"},"SecuGen":{"LibraryPath":"","QualityMinimum":60,"FakeDetectionLevel":3}}""",
                ["LibraryPath"] = libraryPath,
                ["Broken"] = ToJson(broken),
            });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        Assert.Equal(
            ["\"a\\\"b\"", "\"C:\\\\x\\\\y\"", "\"d\\u00f2ng1\\u000aTab\\u0009\"", "\"\\u0001\"", "\"B\\u1ed9 SDK\"", "\"\\u007f\"", "\"/\"", "\"\"", "\"'\\u0111\\u01a1n'\""],
            Strings(result["json"]));
        Assert.Equal(values, Strings(result["khoiPhuc"]));

        var content = Text(result["noiDung"])!;
        Assert.All(content, c => Assert.True(c is '\r' or '\n' || (c >= 0x20 && c <= 0x7E), $"Ký tự ngoài ASCII: U+{(int)c:X4}"));
        Assert.DoesNotContain("\n", content.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.EndsWith("}\r\n", content, StringComparison.Ordinal);
        Assert.Equal(KioskAddress, Text(result["allowedOrigin"]));
        Assert.Equal("SecuGen", Text(result["kind"]));
        Assert.Equal(libraryPath, Text(result["libraryPath"]));
        Assert.Equal(60, result["quality"]!.GetValue<long>());
        Assert.Equal(3, result["fake"]!.GetValue<long>());
        var defaults = Text(result["macDinh"])!;
        Assert.Contains("\"QualityMinimum\": 50,", defaults, StringComparison.Ordinal);
        Assert.Contains("\"FakeDetectionLevel\": 0\r\n", defaults, StringComparison.Ordinal);

        const string sameP = "dùng cai-dat-diem-chi.ps1 và thư mục KioskFingerprintHelper\\ của cùng một gói.";
        Assert.Equal(
            [
                "SecuGen:QualityMinimum trong appsettings.json của gói phải là số nguyên từ 1 đến 100: gói hỏng, tải lại gói.",
                "SecuGen:QualityMinimum trong appsettings.json của gói phải là số nguyên từ 1 đến 100: gói hỏng, tải lại gói.",
                "SecuGen:QualityMinimum trong appsettings.json của gói phải là số nguyên từ 1 đến 100: gói hỏng, tải lại gói.",
                "SecuGen:FakeDetectionLevel trong appsettings.json của gói phải là số nguyên từ 0 đến 9: gói hỏng, tải lại gói.",
                "appsettings.json của gói có mục Logging mà script không biết: " + sameP,
                "appsettings.json của gói có khóa Helper:Port mà script không biết: " + sameP,
                "Mục Reader trong appsettings.json của gói không đúng dạng: gói hỏng, tải lại gói.",
                "appsettings.json trong gói không phải JSON hợp lệ: gói hỏng, tải lại gói.",
                "appsettings.json trong gói không phải JSON hợp lệ: gói hỏng, tải lại gói.",
            ],
            Strings(result["hong"]));
    }

    [Fact]
    public async Task PolicyNumbering_FillsTheFirstGap_AndCspCheckReadsConnectSrcOrDefaultSrc()
    {
        // Giá trị tên "01" không phải số 1 trình duyệt đọc: ["01", "2"] vẫn trống chỗ số 1, số 2 bị bỏ qua.
        string[][] numbering =
        [
            ["1", "2", "4"], [], ["2", "3"], ["1", "abc", "01", "0", "2", "-1", "1.5"], ["1", "3", "5"], ["1", "2", "3"], ["01", "2"],
        ];
        (string Csp, string Expected)[] csp =
        [
            ("default-src 'self'; connect-src 'self' http://127.0.0.1:18130", "cho-phep"),
            ("default-src 'self'; connect-src 'self'", "chan"),
            ("default-src 'self' http://127.0.0.1:18130", "cho-phep"),
            ("connect-src 'self' http://127.0.0.1:18130, connect-src 'self'", "chan"),
            ("connect-src 'self' http://127.0.0.1:18130/", "cho-phep"),
            ("CONNECT-SRC 'self' HTTP://127.0.0.1:18130", "cho-phep"),
            ("img-src data:", "cho-phep"),
            ("", "khong-co"),
            ("   ", "khong-co"),
            ("connect-src 'self' http://127.0.0.1:18131", "chan"),
            ("connect-src 'self' http://localhost:18130", "chan"),
            ("default-src 'self' http://127.0.0.1:18130; connect-src 'self'", "chan"),

            // Một chính sách có hai connect-src: trình duyệt dùng cái đầu, bỏ qua cái sau.
            ("connect-src 'self'; connect-src 'self' http://127.0.0.1:18130", "chan"),
            ("connect-src 'self' http://127.0.0.1:18130; connect-src 'self'", "cho-phep"),
        ];
        var run = await RunAsync(
            """
            $kq['tiepTheo'] = @(foreach ($ds in @($vao.Numbering)) { Get-SoGiaTriTiepTheo ([string[]]@($ds)) })
            $kq['boQua'] = @(foreach ($ds in @($vao.Numbering)) { , @(Get-SoBiBoQua ([string[]]@($ds))) })
            $kq['csp'] = @(foreach ($c in @($vao.Csp)) { Test-CspChoPhep $c })
            """,
            new JsonObject
            {
                ["Numbering"] = new JsonArray([.. numbering.Select(n => (JsonNode)ToJson(n))]),
                ["Csp"] = ToJson(csp.Select(c => c.Csp)),
            });
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        Assert.Equal([3L, 1L, 1L, 3L, 2L, 4L, 1L], Longs(result["tiepTheo"]));
        var skipped = result["boQua"]!.AsArray().Select(Longs).ToArray();
        Assert.Equal(numbering.Length, skipped.Length);
        Assert.Equal([4L], skipped[0]);
        Assert.Empty(skipped[1]);
        Assert.Equal([2L, 3L], skipped[2]);
        Assert.Empty(skipped[3]);
        Assert.Equal([3L, 5L], skipped[4]);
        Assert.Empty(skipped[5]);
        Assert.Equal([2L], skipped[6]);
        Assert.Equal(csp.Select(c => c.Expected), Strings(result["csp"]));
    }

    [Fact]
    public async Task StatusAndExitCodes_AreExplainedForEveryCase()
    {
        var run = await RunAsync("""
            $hoi = @(
                @(403, '{"error":"origin"}'), @(500, ''), @(200, 'không phải json'), @(200, '{}'), @(200, '{"contract":2}'),
                @(200, '{"contract":1,"ready":false,"busy":true,"problem":null}'),
                @(200, '{"contract":1,"ready":true,"busy":false,"reader":{"model":"Máy đọc (giả lập)"},"problem":null}'),
                @(200, '{"contract":1,"ready":true,"busy":false,"reader":null,"problem":null}'),
                @(200, '{"contract":1,"ready":false,"busy":false,"problem":"reader_missing"}'),
                @(200, '{"contract":1,"ready":false,"busy":false,"problem":"sdk_missing"}'),
                @(200, '{"contract":1,"ready":false,"busy":false,"problem":"reader_error"}'),
                @(200, '{"contract":1,"ready":false,"busy":false,"problem":"khac"}'))
            $kq['trangThai'] = @(foreach ($h in $hoi) {
                    $m = Get-MoTaTrangThai $h[0] $h[1]
                    [ordered]@{ sanSang = $m.SanSang; ban = $m.Ban; cau = $m.Cau }
                })
            $kq['maThoat'] = @(foreach ($ma in @($null, 0, 2, 3, 4, 267009, 267011, 267014, -2147216609, 2147750687, -532462766, -2147024894, 5)) {
                    Get-MoTaMaThoat $ma
                })
            """);
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        var states = result["trangThai"]!.AsArray()
            .Select(n => (Ready: n!["sanSang"]!.GetValue<bool>(), Busy: n["ban"]!.GetValue<bool>(), Text: n["cau"]!.GetValue<string>()))
            .ToArray();
        Assert.Equal(12, states.Length);
        Assert.StartsWith("Chương trình điểm chỉ từ chối yêu cầu (HTTP 403): địa chỉ trang trong appsettings.json đã cài khác -DiaChiKiosk", states[0].Text, StringComparison.Ordinal);
        Assert.Equal("Chương trình điểm chỉ trả lời lạ (HTTP 500): xem nhật ký (docs/trien-khai.md, mục 11).", states[1].Text);
        Assert.Equal("Chương trình điểm chỉ trả lời sai dạng: chạy lại cai-dat-diem-chi.ps1 của đúng gói đã cài lên máy chủ.", states[2].Text);
        Assert.Equal(states[2].Text, states[3].Text);
        Assert.StartsWith("Chương trình điểm chỉ khác phiên bản (giao kèo 2, trang kiosk cần 1)", states[4].Text, StringComparison.Ordinal);
        Assert.Equal((false, true), (states[5].Ready, states[5].Busy));
        Assert.StartsWith("Máy đọc đang bận (đang lấy dấu)", states[5].Text, StringComparison.Ordinal);
        Assert.Equal((true, false, "Sẵn sàng (Máy đọc (giả lập))."), states[6]);
        Assert.Equal("Chưa sẵn sàng (problem = ): xem nhật ký (docs/trien-khai.md, mục 11).", states[7].Text);
        Assert.StartsWith("Chưa cắm máy đọc: cắm máy đọc vào cổng USB của kiosk", states[8].Text, StringComparison.Ordinal);
        Assert.StartsWith("Chưa cài thư viện SecuGen: chương trình không nạp được sgfplib.dll", states[9].Text, StringComparison.Ordinal);
        Assert.StartsWith("Máy đọc báo lỗi: rút máy đọc ra cắm lại", states[10].Text, StringComparison.Ordinal);
        Assert.Equal("Chưa sẵn sàng (problem = khac): xem nhật ký (docs/trien-khai.md, mục 11).", states[11].Text);
        Assert.All(states.Where((_, i) => i != 6), s => Assert.False(s.Ready));
        Assert.All(states.Where((_, i) => i != 5), s => Assert.False(s.Busy));

        Assert.Equal(
            [
                "chưa có kết quả",
                "mã 0: chương trình đã dừng bình thường",
                "mã 2: cấu hình sai, chương trình không chạy (appsettings.json thiếu, không đọc được hoặc sai; chạy lại script)",
                "mã 3: không mở được 127.0.0.1:18130 (chương trình khác đang nghe cổng, hoặc cổng nằm trong dải Windows giữ riêng)",
                "mã 4: máy đọc treo, chương trình tự thoát; Task Scheduler chạy lại trong vòng 1 phút",
                "mã 267009: đang chạy",
                "mã 267011: chưa chạy lần nào",
                "mã 267014: tác vụ bị dừng (script hoặc người dùng dừng)",
                "mã 0x8004131F: lần chạy mới bị bỏ qua vì chương trình đang chạy",
                "mã 0x8004131F: lần chạy mới bị bỏ qua vì chương trình đang chạy",
                "mã 0xE0434352: .NET báo lỗi không xử lý được (xem nhật ký)",
                "mã 0x80070002: không thấy file (dotnet.exe hoặc chương trình); chạy lại script",
                "mã 0x00000005",
            ],
            Strings(result["maThoat"]));
    }

    [Fact]
    public async Task PreflightChecks_BrowsersPortsRuntimesWindowsAndReader()
    {
        var run = await RunAsync("""
            function New-TrinhDuyet([string]$ten, [string]$phienBan) { [pscustomobject]@{ Ten = $ten; PhienBan = $phienBan; DuongDan = "C:\Program Files\$ten\$ten.exe" } }
            function ConvertTo-KetLuan($r) { [ordered]@{ loi = $r.Loi; canhBao = @($r.CanhBao) } }
            $kq['tdRong'] = ConvertTo-KetLuan (Get-KetLuanTrinhDuyet @() 146)
            $kq['tdCu'] = ConvertTo-KetLuan (Get-KetLuanTrinhDuyet @((New-TrinhDuyet 'Chrome' '145.0.1'), (New-TrinhDuyet 'Edge' '120.0')) 146)
            $kq['tdMotCu'] = ConvertTo-KetLuan (Get-KetLuanTrinhDuyet @((New-TrinhDuyet 'Chrome' '146.0.1.2'), (New-TrinhDuyet 'Edge' '145.1')) 146)
            $kq['tdMoi'] = ConvertTo-KetLuan (Get-KetLuanTrinhDuyet @((New-TrinhDuyet 'Chrome' '147.0'), (New-TrinhDuyet 'Edge' '146.0'), $null) 146)
            $kq['tdKhongRo'] = ConvertTo-KetLuan (Get-KetLuanTrinhDuyet @(New-TrinhDuyet 'Chrome' 'không rõ') 146)
            $kq['phienBan'] = @(foreach ($p in @('146.0.1.2', ' 147 ', '146', 'abc', '', '146a', '99999.1')) { Get-PhienBanChinh $p })

            $netsh = @('', 'Protocol tcp Port Exclusion Ranges', '', 'Start Port    End Port', '----------    --------', '     18100       18199',
                '     50000       50059     *', '', '* - Administered port exclusions.')
            $dai = @(Get-DaiCongGiuRieng $netsh)
            $kq['dai'] = @($dai | ForEach-Object { "$($_.Dau)-$($_.Cuoi)" })
            $kq['chuaCong'] = @(Get-DaiChuaCong 18130 $dai | ForEach-Object { "$($_.Dau)-$($_.Cuoi)" })
            $kq['khongChua'] = @(Get-DaiChuaCong 18130 @(Get-DaiCongGiuRieng @('1 100', '18131 18200')) | ForEach-Object { "$($_.Dau)-$($_.Cuoi)" })
            $kq['bien'] = @(Get-DaiChuaCong 18130 @(Get-DaiCongGiuRieng @('18130 18130')) | ForEach-Object { "$($_.Dau)-$($_.Cuoi)" })

            $p = 'C:\Program Files\dotnet\shared'
            $kq['rtDu'] = @(Get-ThieuRuntime @("Microsoft.AspNetCore.App 10.0.1 [$p\Microsoft.AspNetCore.App]", "Microsoft.NETCore.App 10.0.1 [$p\Microsoft.NETCore.App]"))
            $kq['rtThieuAsp'] = @(Get-ThieuRuntime @("Microsoft.NETCore.App 10.0.1 [$p\x]", "Microsoft.WindowsDesktop.App 10.0.1 [$p\x]"))
            $kq['rt9'] = @(Get-ThieuRuntime @("Microsoft.AspNetCore.App 9.0.11 [$p\x]", "Microsoft.NETCore.App 9.0.11 [$p\x]"))
            $kq['rtXemTruoc'] = @(Get-ThieuRuntime @("Microsoft.AspNetCore.App 10.0.0-rc.2.1 [$p\x]", "Microsoft.NETCore.App 10.0.0-rc.2.1 [$p\x]"))
            $kq['rtChuThuong'] = @(Get-ThieuRuntime @("microsoft.aspnetcore.app 10.0.1 [$p\x]", "Microsoft.NETCore.App 10.0.1 [$p\x]"))
            $kq['rtRong'] = @(Get-ThieuRuntime @())

            function New-May($banDung, $loaiMay, $os64, $tienTrinh64, $kienTruc) {
                [pscustomobject]@{ BanDung = $banDung; LoaiMay = $loaiMay; HeDieuHanh64 = $os64; TienTrinh64 = $tienTrinh64; KienTruc = $kienTruc }
            }
            $kq['osDung'] = @(Get-LoiHeDieuHanh (New-May 22631 1 $true $true 'AMD64'))
            $kq['osMayChu'] = @(Get-LoiHeDieuHanh (New-May 26100 3 $true $true 'AMD64'))
            $kq['osMayChuGiua'] = @(Get-LoiHeDieuHanh (New-May 20348 3 $true $true 'AMD64'))
            $kq['osWin10'] = @(Get-LoiHeDieuHanh (New-May 19045 1 $true $true 'AMD64'))
            $kq['osWin10Cu'] = @(Get-LoiHeDieuHanh (New-May 19044 1 $true $true 'AMD64'))
            $kq['cbWin11'] = @(Get-CanhBaoHeDieuHanh (New-May 22000 1 $true $true 'AMD64'))
            $kq['cbWin10'] = @(Get-CanhBaoHeDieuHanh (New-May 19045 1 $true $true 'AMD64'))
            $kq['cbWin10Cu'] = @(Get-CanhBaoHeDieuHanh (New-May 19044 1 $true $true 'AMD64'))
            $kq['cbMayChu'] = @(Get-CanhBaoHeDieuHanh (New-May 20348 3 $true $true 'AMD64'))
            $kq['osArm'] = @(Get-LoiHeDieuHanh (New-May 26100 1 $true $true 'ARM64'))
            $kq['osX86'] = @(Get-LoiHeDieuHanh (New-May 22631 1 $true $false 'AMD64'))
            $kq['os32'] = @(Get-LoiHeDieuHanh (New-May 22000 1 $false $false 'x86'))

            $kq['mdKhong'] = @(Get-CanhBaoMayDoc @())
            $kq['mdKhac'] = @(Get-CanhBaoMayDoc @([pscustomobject]@{ InstanceId = 'USB\VID_1234&PID_0000\1'; Class = 'USB'; ClassGuid = '' }))
            $kq['mdDung'] = @(Get-CanhBaoMayDoc @([pscustomobject]@{ InstanceId = 'USB\VID_1162&PID_0000\1'; Class = 'USBDevice'; ClassGuid = '' }))
            $kq['mdBiometric'] = @(Get-CanhBaoMayDoc @([pscustomobject]@{ InstanceId = 'USB\VID_1162&PID_0000\1'; Class = 'Biometric'; ClassGuid = '' }))
            $kq['mdGuid'] = @(Get-CanhBaoMayDoc @([pscustomobject]@{ InstanceId = 'USB\VID_1162&PID_0000\1'; Class = ''; ClassGuid = $LopBiometric }))
            """);
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        Assert.Equal("Kiosk chưa có Chrome hay Edge: cài Chrome hoặc Edge (từ bản 146) rồi chạy lại.", Text(result["tdRong"]!["loi"]));
        Assert.Equal(
            "Chrome, Edge trên kiosk đều dưới bản 146 (Chrome 145.0.1, Edge 120.0): cập nhật trình duyệt rồi chạy lại.",
            Text(result["tdCu"]!["loi"]));
        Assert.Null(result["tdMotCu"]!["loi"]);
        Assert.Equal(
            [@"Edge bản 145.1 (C:\Program Files\Edge\Edge.exe) dưới bản 146: trình duyệt này không gọi được chương trình điểm chỉ; cập nhật, hoặc chỉ mở trang kiosk bằng trình duyệt từ bản 146."],
            Strings(result["tdMotCu"]!["canhBao"]));
        Assert.Null(result["tdMoi"]!["loi"]);
        Assert.Empty(Strings(result["tdMoi"]!["canhBao"]));
        Assert.Equal(
            "Chrome, Edge trên kiosk đều dưới bản 146 (Chrome không rõ): cập nhật trình duyệt rồi chạy lại.",
            Text(result["tdKhongRo"]!["loi"]));
        Assert.Equal([146L, 147L, 146L, -1L, -1L, -1L, 99999L], Longs(result["phienBan"]));

        Assert.Equal(["18100-18199", "50000-50059"], Strings(result["dai"]));
        Assert.Equal(["18100-18199"], Strings(result["chuaCong"]));
        Assert.Empty(Strings(result["khongChua"]));
        Assert.Equal(["18130-18130"], Strings(result["bien"]));

        Assert.Empty(Strings(result["rtDu"]));
        Assert.Equal(["Microsoft.AspNetCore.App"], Strings(result["rtThieuAsp"]));
        Assert.Equal(["Microsoft.NETCore.App", "Microsoft.AspNetCore.App"], Strings(result["rt9"]));
        Assert.Empty(Strings(result["rtXemTruoc"]));
        Assert.Equal(["Microsoft.AspNetCore.App"], Strings(result["rtChuThuong"]));
        Assert.Equal(["Microsoft.NETCore.App", "Microsoft.AspNetCore.App"], Strings(result["rtRong"]));

        Assert.Empty(Strings(result["osDung"]));
        Assert.Equal(["Máy này chạy Windows bản máy chủ: chương trình điểm chỉ chỉ cài trên kiosk Windows 11 hoặc Windows 10 bản 22H2, x64."], Strings(result["osMayChu"]));
        // Windows Server 2022 (bản dựng 20348) nằm giữa Windows 10 và Windows 11 nhưng là bản máy chủ: vẫn từ chối.
        Assert.Equal(["Máy này chạy Windows bản máy chủ: chương trình điểm chỉ chỉ cài trên kiosk Windows 11 hoặc Windows 10 bản 22H2, x64."], Strings(result["osMayChuGiua"]));
        // Quyết định 133: Windows 10 bản 22H2 (bản dựng 19045) cài được, kèm một cảnh báo; bản Windows 10 cũ hơn thì không.
        Assert.Empty(Strings(result["osWin10"]));
        Assert.Equal(["Máy này chạy Windows bản dựng 19044: chương trình điểm chỉ chỉ cài trên kiosk Windows 11 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 (bản dựng 19045), x64."], Strings(result["osWin10Cu"]));
        Assert.Empty(Strings(result["cbWin11"]));
        Assert.Equal([Windows10Warning], Strings(result["cbWin10"]));
        Assert.Empty(Strings(result["cbWin10Cu"]));
        Assert.Empty(Strings(result["cbMayChu"]));
        Assert.Equal(
            ["Windows của máy này không phải bản x64 (ARM64): chương trình điểm chỉ và thư viện SecuGen dùng bản x64."],
            Strings(result["osArm"]));
        Assert.Equal(
            ["Đang chạy Windows PowerShell (x86): mở \"Windows PowerShell\" bản 64-bit (không phải bản x86) bằng \"Run as administrator\" rồi chạy lại."],
            Strings(result["osX86"]));
        Assert.Equal(
            ["Windows của máy này không phải bản x64 (x86): chương trình điểm chỉ và thư viện SecuGen dùng bản x64."],
            Strings(result["os32"]));

        const string noReader = "Không thấy máy đọc SecuGen đang cắm (thiết bị USB VID_1162): cắm máy đọc vào cổng USB của kiosk, cài driver của SecuGen. Script vẫn cài; cắm xong thì kiểm tra lại trên kiosk.";
        const string windowsDriver = "Máy đọc đang dùng driver vân tay của Windows (nhóm Biometric devices trong Device Manager), không phải driver của SecuGen: cài lại driver của SecuGen cho máy đọc.";
        Assert.Equal([noReader], Strings(result["mdKhong"]));
        Assert.Equal([noReader], Strings(result["mdKhac"]));
        Assert.Empty(Strings(result["mdDung"]));
        Assert.Equal([windowsDriver], Strings(result["mdBiometric"]));
        Assert.Equal([windowsDriver], Strings(result["mdGuid"]));
    }

    [Fact]
    public async Task DotSourcing_DefinesTheFunctionsWithoutRunningTheInstall()
    {
        var run = await RunAsync("""
            $kq['eap'] = [string]$ErrorActionPreference
            $kq['daThayDoi'] = [bool]$script:DaThayDoi
            $kq['thuMucGoiLaThuMucScript'] = ($ThuMucGoi -eq (Split-Path -Parent $duongDanScript))
            $kq['ham'] = @(foreach ($ten in @('Invoke-CaiDat', 'Invoke-GoCaiDat', 'Get-ViPhamQuyen', 'Get-DoiTuongThuVien', 'Get-DoiTuongThuMucChuongTrinh',
                    'Assert-QuyenThuVien', 'Assert-QuyenThuMucGoi', 'Assert-QuyenThuMucCai', 'Get-ThongTinQuyen', 'Get-MucCon')) {
                    if (Get-Command -Name $ten -CommandType Function -ErrorAction SilentlyContinue) { $ten }
                })
            """);
        if (run is null)
        {
            return;
        }

        Assert.True(string.IsNullOrWhiteSpace(run.Output), run.Output);
        var result = run.Result;
        Assert.Equal("Stop", Text(result["eap"]));
        Assert.False(result["daThayDoi"]!.GetValue<bool>());
        Assert.True(result["thuMucGoiLaThuMucScript"]!.GetValue<bool>());
        Assert.Equal(10, Strings(result["ham"]).Length);
    }

    [Fact]
    public async Task Parser_FindsNoErrorsNoPowerShell7SyntaxAndAnExplicitErrorActionOnEveryModuleCommand()
    {
        var run = await RunAsync("""
            $t = $null
            $e = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile($duongDanScript, [ref]$t, [ref]$e)
            $kq['loiPhanTich'] = @($e | ForEach-Object { "$($_.Extent.StartLineNumber): $($_.Message)" })
            $kq['cuPhapMoi'] = @($ast.FindAll({
                        param($n)
                        $n -is [System.Management.Automation.Language.TernaryExpressionAst] -or
                        $n -is [System.Management.Automation.Language.PipelineChainAst] -or
                        ($n -is [System.Management.Automation.Language.BinaryExpressionAst] -and [string]$n.Operator -eq 'QuestionQuestion') -or
                        ($n -is [System.Management.Automation.Language.AssignmentStatementAst] -and [string]$n.Operator -eq 'QuestionQuestionEquals') -or
                        ($n -is [System.Management.Automation.Language.MemberExpressionAst] -and $n.NullConditional) -or
                        ($n -is [System.Management.Automation.Language.IndexExpressionAst] -and $n.NullConditional)
                    }, $true) | ForEach-Object { "$($_.Extent.StartLineNumber): $($_.Extent.Text)" })
            $kq['goi'] = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] }, $true) | ForEach-Object {
                    $ten = $_.GetCommandName()
                    if ($ten -match '^\w+-(ScheduledTask\w*|Net[A-Z]\w*|Pnp\w*)$|^(Expand|Compress)-Archive$') {
                        $phan = @($_.CommandElements)
                        $giaTri = '(không có)'
                        for ($i = 0; $i -lt $phan.Count; $i++) {
                            if ($phan[$i] -is [System.Management.Automation.Language.CommandParameterAst] -and $phan[$i].ParameterName -eq 'ErrorAction') {
                                if ($null -ne $phan[$i].Argument) { $giaTri = [string]$phan[$i].Argument }
                                elseif ($i + 1 -lt $phan.Count) { $giaTri = [string]$phan[$i + 1] }
                            }
                        }
                        '{0}|{1}' -f $ten, $giaTri
                    }
                })
            """);
        if (run is null)
        {
            return;
        }

        var result = run.Result;
        Assert.Empty(Strings(result["loiPhanTich"]));
        Assert.Empty(Strings(result["cuPhapMoi"]));
        var calls = Strings(result["goi"]);
        foreach (var command in new[]
                 {
                     "Disable-ScheduledTask", "Stop-ScheduledTask", "Enable-ScheduledTask", "Start-ScheduledTask", "Register-ScheduledTask",
                     "Unregister-ScheduledTask", "New-ScheduledTask", "New-ScheduledTaskAction", "New-ScheduledTaskTrigger",
                     "New-ScheduledTaskPrincipal", "New-ScheduledTaskSettingsSet", "Get-ScheduledTask", "Get-ScheduledTaskInfo",
                     "Get-NetTCPConnection", "Get-PnpDevice",
                 })
        {
            Assert.Contains(calls, c => c.StartsWith(command + "|", StringComparison.Ordinal));
        }

        Assert.All(calls, c =>
        {
            var parts = c.Split('|');
            var allowed = parts[0].StartsWith("Get-", StringComparison.Ordinal) ? new[] { "Stop", "SilentlyContinue" } : ["Stop"];
            Assert.True(allowed.Contains(parts[1]), $"{parts[0]} gọi với -ErrorAction {parts[1]}.");
        });
    }

    [Fact]
    public async Task Install_PassesErrorActionStopToEveryTaskCommand_AndEndsWithTheFinalSteps()
    {
        var run = await RunAsync(FlowFakes + """
            $kq['moi'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            $kq['capNhat'] = Invoke-KichBan 'Invoke-CaiDat' @() (New-TacVuGiaLap 'Ready') (New-TacVuGiaLap 'Ready')
            $kq['motLich'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready' 1)
            """);
        if (run is null)
        {
            return;
        }

        foreach (var name in new[] { "moi", "capNhat" })
        {
            var flow = Flow(run.Result, name);
            Assert.True(flow.Error is null, $"{name}: {flow.Error}");
            Assert.Contains($"Đã cài chương trình điểm chỉ cho trang {KioskAddress}.", flow.Lines);
            Assert.Equal(FinalStepTwo, flow.Lines[^1]);
            Assert.Equal("Running", flow.TaskState);
            AssertModuleCallsStateErrorAction(flow.Calls);
            AssertInOrder(
                flow.Calls,
                "Get-ThuMucChuongTrinhTrongGoi", "Assert-QuyenThuMucGoi", "Get-ScheduledTask EA=SilentlyContinue", "Stop-TienTrinhDiemChi",
                "Assert-CongTrong", "Copy-ChuongTrinh", "Assert-QuyenThuMucCai", "Set-CauHinhDiemChi", "New-ScheduledTaskAction EA=Stop",
                "New-ScheduledTaskTrigger EA=Stop", "New-ScheduledTaskTrigger EA=Stop", "Get-TenLocalService", "New-ScheduledTaskPrincipal EA=Stop",
                "New-ScheduledTaskSettingsSet EA=Stop", "New-ScheduledTask EA=Stop", "Register-ScheduledTask EA=Stop", "Add-ChinhSachTrinhDuyet",
                "Start-ScheduledTask EA=Stop", "Show-TrangThaiDiemChi", "Show-CspTrangKiosk");
        }

        var update = Flow(run.Result, "capNhat");
        AssertInOrder(update.Calls, "Disable-ScheduledTask EA=Stop", "Stop-ScheduledTask EA=Stop", "Copy-ChuongTrinh");
        Assert.DoesNotContain(Flow(run.Result, "moi").Calls, c => c.StartsWith("Disable-ScheduledTask", StringComparison.Ordinal));

        var oneTrigger = Flow(run.Result, "motLich");
        Assert.Null(oneTrigger.Error);
        Assert.Contains(
            @"Cảnh báo: Tác vụ \BTH-DOP\DiemChi không có đủ hai lịch lặp lại mỗi phút không hạn: chương trình dừng thì có thể không tự chạy lại. Mở Task Scheduler xem tác vụ, báo lập trình viên.",
            oneTrigger.Lines);
    }

    /// <summary>
    /// Quyết định 133: trên Windows 10 bản 22H2 script vẫn cài đủ các bước, chỉ in thêm một cảnh báo ngay ở bước kiểm tra (trước khi đổi
    /// gì); Windows 11 không có cảnh báo đó; Windows 10 cũ hơn và Windows bản máy chủ thì dừng, chưa đổi gì.
    /// </summary>
    [Fact]
    public async Task Install_OnWindows10_22H2_WarnsOnceAndStillInstalls_OlderWindows10AndServerStopBeforeAnyChange()
    {
        var run = await RunAsync(FlowFakes + """
            function Set-MayGiaLap([int]$banDung, [int]$loaiMay) {
                $global:KetQuaGia['Get-ThongTinHeDieuHanh'] = [pscustomobject]@{ BanDung = $banDung; LoaiMay = $loaiMay; HeDieuHanh64 = $true; TienTrinh64 = $true; KienTruc = 'AMD64' }
            }
            $kq['win11'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            Set-MayGiaLap 19045 1
            $kq['win10'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            Set-MayGiaLap 19044 1
            $kq['win10Cu'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            Set-MayGiaLap 20348 3
            $kq['mayChu'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            """);
        if (run is null)
        {
            return;
        }

        const string warningLine = "Cảnh báo: " + Windows10Warning;
        var installedLine = $"Đã cài chương trình điểm chỉ cho trang {KioskAddress}.";
        var windows11 = Flow(run.Result, "win11");
        Assert.Null(windows11.Error);
        Assert.DoesNotContain(windows11.Lines, line => line.Contains("Windows 10", StringComparison.Ordinal));

        var windows10 = Flow(run.Result, "win10");
        Assert.Null(windows10.Error);
        Assert.Single(windows10.Lines, line => line == warningLine);
        Assert.Contains(installedLine, windows10.Lines);
        Assert.Equal("Running", windows10.TaskState);
        Assert.Equal(windows11.Calls, windows10.Calls);
        // Cảnh báo in ở bước kiểm tra, trước mọi thay đổi trên máy.
        Assert.True(Array.IndexOf(windows10.Lines, warningLine) < Array.IndexOf(windows10.Lines, installedLine));

        foreach (var name in new[] { "win10Cu", "mayChu" })
        {
            var stopped = Flow(run.Result, name);
            Assert.NotNull(stopped.Error);
            Assert.False(stopped.Changed, name);
            Assert.Equal(["Get-ThongTinHeDieuHanh"], stopped.Calls);
            Assert.DoesNotContain(warningLine, stopped.Lines);
        }

        Assert.StartsWith("Máy này chạy Windows bản dựng 19044:", Flow(run.Result, "win10Cu").Error, StringComparison.Ordinal);
        Assert.StartsWith("Máy này chạy Windows bản máy chủ:", Flow(run.Result, "mayChu").Error, StringComparison.Ordinal);
    }

    /// <summary>
    /// Tác vụ đăng ký đúng như hướng dẫn cài (rà soát 2, R2-1): hành động chạy dotnet.exe với DLL trong ngoặc kép, thư mục làm việc là
    /// thư mục cài; hai lịch (khởi động máy, từ lúc cài) đều lặp lại mỗi phút không hạn; tài khoản là tên LOCAL SERVICE theo ngôn ngữ
    /// của Windows (Get-TenLocalService), kiểu tài khoản dịch vụ, quyền thường; thiết lập bỏ qua lần chạy mới, không giới hạn thời gian
    /// chạy, chạy cả khi dùng pin, chạy bù khi lỡ lịch.
    /// </summary>
    [Fact]
    public async Task Install_RegistersTheTaskWithTwoRepeatingTriggersLocalServiceAndTheSettingsOfTheGuide()
    {
        var run = await RunAsync(FlowFakes + """
            $global:KetQuaGia['Get-TenLocalService'] = 'NT-AUTORITÄT\LOKALER DIENST'
            $kq['cai'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            $kq['thuMucCai'] = $caiGiaLap
            $kq['dangKy'] = $global:DaDangKy
            """);
        if (run is null)
        {
            return;
        }

        var flow = Flow(run.Result, "cai");
        Assert.True(flow.Error is null, flow.Error);
        var install = Text(run.Result["thuMucCai"])!;
        var registered = Assert.IsType<JsonObject>(run.Result["dangKy"]);
        Assert.Equal(@"\BTH-DOP\", Text(registered["TaskPath"]));
        Assert.Equal("DiemChi", Text(registered["TaskName"]));
        Assert.True(registered["Force"]!.GetValue<bool>());

        var task = Assert.IsType<JsonObject>(registered["InputObject"]);
        Assert.Equal("Task", Text(task["Loai"]));
        var action = Assert.IsType<JsonObject>(Assert.Single(task["Action"]!.AsArray()));
        Assert.Equal("Action", Text(action["Loai"]));
        Assert.Equal(@"C:\Program Files\dotnet\dotnet.exe", Text(action["Execute"]));
        Assert.Equal("\"" + Path.Combine(install, "KioskFingerprint.Helper.dll") + "\"", Text(action["Argument"]));
        Assert.Equal(install, Text(action["WorkingDirectory"]));

        // Lịch khởi động máy không tự lặp: script gán cho nó Repetition của lịch từ lúc cài.
        var triggers = task["Trigger"]!.AsArray().Select(t => Assert.IsType<JsonObject>(t)).ToArray();
        Assert.Equal(["AtStartup", "Once"], triggers.Select(t => Text(t["Kieu"])).Order(StringComparer.Ordinal));
        Assert.All(triggers, t =>
        {
            Assert.Equal("Trigger", Text(t["Loai"]));
            Assert.Equal("PT1M", Text(t["Repetition"]!["Interval"]));
            Assert.Equal(string.Empty, Text(t["Repetition"]!["Duration"]));
        });
        Assert.True(triggers.Single(t => Text(t["Kieu"]) == "Once")["CoGioBatDau"]!.GetValue<bool>());

        var principal = Assert.IsType<JsonObject>(task["Principal"]);
        Assert.Equal("Principal", Text(principal["Loai"]));
        Assert.Equal(@"NT-AUTORITÄT\LOKALER DIENST", Text(principal["UserId"]));
        Assert.Equal("ServiceAccount", Text(principal["LogonType"]));
        Assert.Equal("Limited", Text(principal["RunLevel"]));

        var settings = Assert.IsType<JsonObject>(task["Settings"]);
        Assert.Equal("Settings", Text(settings["Loai"]));
        Assert.Equal("IgnoreNew", Text(settings["MultipleInstances"]));
        Assert.Equal("PT0S", Text(settings["ExecutionTimeLimit"]));
        Assert.True(settings["AllowStartIfOnBatteries"]!.GetValue<bool>());
        Assert.True(settings["DontStopIfGoingOnBatteries"]!.GetValue<bool>());
        Assert.True(settings["StartWhenAvailable"]!.GetValue<bool>());
    }

    /// <summary>
    /// Quyết định 132: -MayNhanVien (máy tính Windows của nhân viên) không nới điều kiện nào của kiosk, vẫn chỉ Windows 11 hoặc
    /// Windows 10 bản 22H2 (quyết định 133), x64; chỉ đổi cách gọi máy trong câu báo. -DiaChiTrang là tên khác của -DiaChiKiosk; lệnh cài kiosk cũ (không có hai tham số mới) như cũ.
    /// </summary>
    [Fact]
    public async Task StaffPcSwitch_KeepsTheWindowsGate_AndDiaChiTrangIsAnotherNameForDiaChiKiosk()
    {
        var run = await RunAsync("""
            function New-MayGiaLap([int]$banDung, [int]$loaiMay) {
                return [pscustomobject]@{ BanDung = $banDung; LoaiMay = $loaiMay; HeDieuHanh64 = $true; TienTrinh64 = $true; KienTruc = 'AMD64' }
            }
            $kq['macDinh'] = [bool]$MayNhanVien
            $kq['tenKiosk'] = Get-TenMay
            $kq['kioskWin10'] = @(Get-LoiHeDieuHanh (New-MayGiaLap 19044 1))
            $MayNhanVien = $true
            $kq['tenMay'] = Get-TenMay
            $kq['win11'] = @(Get-LoiHeDieuHanh (New-MayGiaLap 22631 1))
            $kq['win10'] = @(Get-LoiHeDieuHanh (New-MayGiaLap 19044 1))
            $kq['win10Moi'] = @(Get-LoiHeDieuHanh (New-MayGiaLap 19045 1))
            $kq['canhBaoWin10'] = @(Get-CanhBaoHeDieuHanh (New-MayGiaLap 19045 1))
            $kq['mayChu'] = @(Get-LoiHeDieuHanh (New-MayGiaLap 26100 3))
            & {
                . $duongDanScript -MayNhanVien -DiaChiTrang 'https://PhieuDongThuan.BenhVien.example/' -ThuMucSecuGen 'C:\Program Files\SecuGen\SDK'
                $kq['tenMoi'] = [string]$DiaChiKiosk
                $kq['congTac'] = [bool]$MayNhanVien
                $kq['diaChi'] = ConvertTo-DiaChiKiosk $DiaChiKiosk
            }
            & {
                . $duongDanScript -DiaChiKiosk 'https://phieudongthuan.benhvien.example' -ThuMucSecuGen 'C:\Program Files\SecuGen\SDK'
                $kq['tenCu'] = [string]$DiaChiKiosk
                $kq['congTacCu'] = [bool]$MayNhanVien
            }
            """);
        if (run is null)
        {
            return;
        }

        // Nạp script kèm tham số (dot-source) cũng không chạy phần cài.
        Assert.True(string.IsNullOrWhiteSpace(run.Output), run.Output);
        var result = run.Result;
        Assert.False(result["macDinh"]!.GetValue<bool>());
        Assert.Equal("kiosk", Text(result["tenKiosk"]));
        Assert.Equal(["Máy này chạy Windows bản dựng 19044: chương trình điểm chỉ chỉ cài trên kiosk Windows 11 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 (bản dựng 19045), x64."], Strings(result["kioskWin10"]));

        Assert.Equal("máy nhân viên", Text(result["tenMay"]));
        Assert.Empty(Strings(result["win11"]));
        Assert.Equal(["Máy này chạy Windows bản dựng 19044: chương trình điểm chỉ chỉ cài trên máy nhân viên Windows 11 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 (bản dựng 19045), x64."], Strings(result["win10"]));
        Assert.Empty(Strings(result["win10Moi"]));
        Assert.Equal([Windows10Warning], Strings(result["canhBaoWin10"]));
        Assert.Equal(["Máy này chạy Windows bản máy chủ: chương trình điểm chỉ chỉ cài trên máy nhân viên Windows 11 hoặc Windows 10 bản 22H2, x64."], Strings(result["mayChu"]));

        Assert.Equal("https://PhieuDongThuan.BenhVien.example/", Text(result["tenMoi"]));
        Assert.True(result["congTac"]!.GetValue<bool>());
        Assert.Equal(KioskAddress, Text(result["diaChi"]));
        Assert.Equal(KioskAddress, Text(result["tenCu"]));
        Assert.False(result["congTacCu"]!.GetValue<bool>());
    }

    /// <summary>
    /// Quyết định 132: cài, gỡ trên máy nhân viên (-MayNhanVien) chạy đúng các bước của kiosk, theo đúng thứ tự; chỉ khác lời script in
    /// (dòng báo đầu, tên bước 1, dòng "Trang phiếu", câu về CSP, các việc còn lại kèm lưu ý Group Policy, câu gỡ xong) và mô tả tác
    /// vụ. Không có -MayNhanVien thì mọi lời in của kiosk như cũ.
    /// </summary>
    [Fact]
    public async Task StaffPcInstall_RunsTheKioskStepsInTheSameOrder_WithItsOwnWordingAndTaskDescription()
    {
        var run = await RunAsync("$giuThat = @('Show-CspTrangKiosk')\n" + FlowFakes + """
            function Invoke-WebRequest {
                [CmdletBinding()] param([string]$Uri, [switch]$UseBasicParsing, [int]$TimeoutSec)
                $global:TrangDaMo = $Uri
                return [pscustomobject]@{ Headers = @{ 'Content-Security-Policy' = "default-src 'self'; connect-src 'self'" } }
            }
            $kq['kiosk'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            $kq['moTaKiosk'] = [string]$global:DaDangKy.InputObject.Description
            $kq['goKiosk'] = Invoke-KichBan 'Invoke-GoCaiDat' @() (New-TacVuGiaLap 'Ready') $null
            $MayNhanVien = $true
            $kq['may'] = Invoke-KichBan 'Invoke-CaiDat' @() $null (New-TacVuGiaLap 'Ready')
            $kq['moTaMay'] = [string]$global:DaDangKy.InputObject.Description
            $kq['trangDaMo'] = [string]$global:TrangDaMo
            $kq['goMay'] = Invoke-KichBan 'Invoke-GoCaiDat' @() (New-TacVuGiaLap 'Ready') $null
            """);
        if (run is null)
        {
            return;
        }

        const string StepOne =
            "  1. Khởi động lại Chrome, Edge (hoặc mở chrome://policy, edge://policy → Reload policies): LoopbackNetworkAllowedForUrls có địa " +
            "chỉ trên, trạng thái OK.";
        const string CspStart =
            $"CSP của {KioskAddress}/kiosk chưa có http://127.0.0.1:18130 trong connect-src: web.config của site ConsentWeb trên máy chủ " +
            "cần sửa một lần theo docs/trien-khai.md, mục 5.56 (chưa sửa thì ";
        const string CspEnd = " không có nút điểm chỉ, người bệnh ký tay như cũ).";

        var kiosk = Flow(run.Result, "kiosk");
        Assert.True(kiosk.Error is null, kiosk.Error);
        Assert.Contains("== 1. Kiểm tra kiosk (sai một điều thì dừng, chưa đổi gì)", kiosk.Lines);
        Assert.Contains($"Trang kiosk     : {KioskAddress}", kiosk.Lines);
        Assert.Contains(CspStart + "kiosk" + CspEnd, kiosk.Lines);
        Assert.Equal(["Việc còn lại trên kiosk:", StepOne, FinalStepTwo], kiosk.Lines[^3..]);
        Assert.DoesNotContain(kiosk.Lines, l => l.Contains("nhân viên (", StringComparison.Ordinal) || l.Contains("MayNhanVien", StringComparison.Ordinal));
        Assert.Equal(
            "BTH-DOP: chương trình điểm chỉ trên kiosk (quyết định 130), nghe tại http://127.0.0.1:18130. Cài bằng cai-dat-diem-chi.ps1.",
            Text(run.Result["moTaKiosk"]));

        var staff = Flow(run.Result, "may");
        Assert.True(staff.Error is null, staff.Error);
        Assert.Equal(
            "Cài trên máy nhân viên (-MayNhanVien): trong các câu báo bên dưới, \"kiosk\" là máy này, \"trang kiosk\" là trang phiếu mà trình " +
            "duyệt của máy này mở, -DiaChiKiosk là -DiaChiTrang.",
            staff.Lines[0]);
        Assert.Contains("== 1. Kiểm tra máy nhân viên (sai một điều thì dừng, chưa đổi gì)", staff.Lines);
        Assert.Contains($"Trang phiếu     : {KioskAddress}", staff.Lines);
        Assert.DoesNotContain(staff.Lines, l => l.StartsWith("Trang kiosk", StringComparison.Ordinal));
        Assert.Contains(CspStart + "màn hình ký" + CspEnd, staff.Lines);
        Assert.Contains($"Đã cài chương trình điểm chỉ cho trang {KioskAddress}.", staff.Lines);
        Assert.Equal(
            [
                "Việc còn lại trên máy này:",
                StepOne,
                "  2. Mở trang phiếu bằng Chrome hoặc Edge, đăng nhập, mở một phiếu đang chờ người bệnh ký → \"Ký trên điện thoại\" → trong hộp " +
                "\"Chuyển sang chế độ ký\", dòng \"Máy đọc vân tay\" → \"Kiểm tra\": phải báo \"Sẵn sàng (…)\". Không có dòng \"Máy đọc vân tay\" là " +
                "máy chủ chưa bật điểm chỉ ở chế độ ký (SigningMode__Fingerprint__Enabled=true, docs/trien-khai.md mục 5.57) hoặc trang chưa " +
                "tải lại.",
                "  3. Máy thuộc miền (domain) mà Group Policy đã đặt chính sách LoopbackNetworkAllowedForUrls của Chrome, Edge: giá trị script " +
                "vừa ghi sẽ bị xóa ở lần làm mới chính sách, CNTT thêm địa chỉ trên vào chính sách đó trong GPO.",
            ],
            staff.Lines[^4..]);
        Assert.Equal(
            "BTH-DOP: chương trình điểm chỉ trên máy nhân viên (quyết định 132), nghe tại http://127.0.0.1:18130. Cài bằng " +
            "cai-dat-diem-chi.ps1 -MayNhanVien.",
            Text(run.Result["moTaMay"]));
        // Trang hỏi CSP như kiosk: CSP đặt chung cho cả site.
        Assert.Equal(KioskAddress + "/kiosk", Text(run.Result["trangDaMo"]));

        // Cùng các bước, cùng thứ tự, cùng -ErrorAction: máy nhân viên không bỏ bước kiểm tra nào của kiosk.
        Assert.Equal(kiosk.Calls, staff.Calls);
        AssertModuleCallsStateErrorAction(staff.Calls);
        AssertInOrder(
            staff.Calls,
            "Get-ThongTinHeDieuHanh", "Test-QuanTri", "Get-DuongDanDotnet", "Assert-DotnetRuntime", "Get-ThuVienSecuGen", "Assert-QuyenThuVien",
            "Get-ThuMucChuongTrinhTrongGoi", "Assert-QuyenThuMucGoi", "Assert-TrinhDuyet", "Write-CanhBaoThietBi", "Assert-CongTrong",
            "Copy-ChuongTrinh", "Assert-QuyenThuMucCai", "Set-CauHinhDiemChi", "Register-ScheduledTask EA=Stop", "Add-ChinhSachTrinhDuyet",
            "Start-ScheduledTask EA=Stop", "Show-TrangThaiDiemChi");

        var removedKiosk = Flow(run.Result, "goKiosk");
        var removedStaff = Flow(run.Result, "goMay");
        Assert.True(removedKiosk.Error is null, removedKiosk.Error);
        Assert.True(removedStaff.Error is null, removedStaff.Error);
        const string RemovedEnd = " chỉ ký tay. Không gỡ .NET, driver hay SDK của SecuGen. Khởi động lại Chrome, Edge để trình duyệt đọc lại chính sách.";
        Assert.Contains("== Gỡ chương trình điểm chỉ trên kiosk", removedKiosk.Lines);
        Assert.Equal("Đã gỡ chương trình điểm chỉ: kiosk" + RemovedEnd, removedKiosk.Lines[^1]);
        Assert.Contains("== Gỡ chương trình điểm chỉ trên máy nhân viên", removedStaff.Lines);
        Assert.Equal("Đã gỡ chương trình điểm chỉ: máy này" + RemovedEnd, removedStaff.Lines[^1]);
        Assert.Equal(removedKiosk.Calls, removedStaff.Calls);
        Assert.Contains("Unregister-ScheduledTask EA=Stop", removedStaff.Calls);
        Assert.Contains("Remove-ChinhSachTrinhDuyet", removedStaff.Calls);
    }

    [Fact]
    public async Task Install_StopsAtAFailingTaskCommand_OrWhenTheTaskIsMissingAfterRegistering()
    {
        var run = await RunAsync(FlowFakes + """
            foreach ($lenh in @('New-ScheduledTaskAction', 'New-ScheduledTaskPrincipal', 'New-ScheduledTaskSettingsSet', 'New-ScheduledTask', 'Register-ScheduledTask', 'Start-ScheduledTask')) {
                $kq[$lenh] = Invoke-KichBan 'Invoke-CaiDat' @($lenh) $null (New-TacVuGiaLap 'Ready')
            }
            $kq['khongThay'] = Invoke-KichBan 'Invoke-CaiDat' @() $null $null
            """);
        if (run is null)
        {
            return;
        }

        foreach (var command in new[] { "New-ScheduledTaskAction", "New-ScheduledTaskPrincipal", "New-ScheduledTaskSettingsSet", "New-ScheduledTask", "Register-ScheduledTask" })
        {
            var flow = Flow(run.Result, command);
            Assert.Equal($"giả lập lỗi {command}", flow.Error);
            Assert.True(flow.Changed);
            Assert.DoesNotContain("Add-ChinhSachTrinhDuyet", flow.Calls);
            Assert.DoesNotContain("Start-ScheduledTask EA=Stop", flow.Calls);
            Assert.DoesNotContain(flow.Lines, l => l.StartsWith("Đã cài chương trình điểm chỉ", StringComparison.Ordinal));
        }

        Assert.DoesNotContain("Register-ScheduledTask EA=Stop", Flow(run.Result, "New-ScheduledTaskPrincipal").Calls);

        var start = Flow(run.Result, "Start-ScheduledTask");
        Assert.Equal("giả lập lỗi Start-ScheduledTask", start.Error);
        Assert.Contains("Add-ChinhSachTrinhDuyet", start.Calls);
        Assert.DoesNotContain("Show-TrangThaiDiemChi", start.Calls);
        Assert.DoesNotContain(start.Lines, l => l.StartsWith("Đã cài chương trình điểm chỉ", StringComparison.Ordinal));

        var missing = Flow(run.Result, "khongThay");
        Assert.Equal(
            @"Đã đăng ký mà không thấy tác vụ \BTH-DOP\DiemChi: chạy lại script; vẫn vậy thì mở Task Scheduler xem tác vụ, báo lập trình viên.",
            missing.Error);
        Assert.DoesNotContain("Add-ChinhSachTrinhDuyet", missing.Calls);
    }

    [Fact]
    public async Task Install_StopFailureOrBusyPort_ReEnablesThePreviousTask_OrSaysItCouldNot()
    {
        var run = await RunAsync(FlowFakes + """
            $kq['tatLoi'] = Invoke-KichBan 'Invoke-CaiDat' @('Disable-ScheduledTask') (New-TacVuGiaLap 'Running') (New-TacVuGiaLap 'Ready')
            $kq['dungLoi'] = Invoke-KichBan 'Invoke-CaiDat' @('Stop-ScheduledTask') (New-TacVuGiaLap 'Running') (New-TacVuGiaLap 'Ready')
            $kq['congBan'] = Invoke-KichBan 'Invoke-CaiDat' @('Assert-CongTrong') (New-TacVuGiaLap 'Ready') (New-TacVuGiaLap 'Ready')
            $kq['batLaiLoi'] = Invoke-KichBan 'Invoke-CaiDat' @('Assert-CongTrong', 'Enable-ScheduledTask') (New-TacVuGiaLap 'Ready') (New-TacVuGiaLap 'Ready')
            $kq['chayLaiLoi'] = Invoke-KichBan 'Invoke-CaiDat' @('Assert-CongTrong', 'Start-ScheduledTask') (New-TacVuGiaLap 'Ready') (New-TacVuGiaLap 'Ready')
            $kq['khongCoTacVu'] = Invoke-KichBan 'Invoke-CaiDat' @('Assert-CongTrong') $null (New-TacVuGiaLap 'Ready')
            """);
        if (run is null)
        {
            return;
        }

        const string restored = @"Đã bật lại tác vụ \BTH-DOP\DiemChi như trước khi chạy script.";
        foreach (var (name, command) in new[] { ("tatLoi", "Disable-ScheduledTask"), ("dungLoi", "Stop-ScheduledTask"), ("congBan", "Assert-CongTrong") })
        {
            var flow = Flow(run.Result, name);
            Assert.Equal($"giả lập lỗi {command}", flow.Error);
            Assert.DoesNotContain("Copy-ChuongTrinh", flow.Calls);
            AssertInOrder(flow.Calls, "Enable-ScheduledTask EA=Stop", "Start-ScheduledTask EA=Stop");
            Assert.Contains(restored, flow.Lines);
            Assert.False(flow.Changed, name);
        }

        Assert.DoesNotContain("Stop-ScheduledTask EA=Stop", Flow(run.Result, "tatLoi").Calls);

        foreach (var (name, command) in new[] { ("batLaiLoi", "Enable-ScheduledTask"), ("chayLaiLoi", "Start-ScheduledTask") })
        {
            var flow = Flow(run.Result, name);
            Assert.Equal("giả lập lỗi Assert-CongTrong", flow.Error);
            Assert.Contains(
                $@"Cảnh báo: Không bật lại được tác vụ \BTH-DOP\DiemChi (giả lập lỗi {command}): sửa lỗi bên dưới rồi chạy lại script.",
                flow.Lines);
            Assert.DoesNotContain(restored, flow.Lines);
            Assert.True(flow.Changed, name);
        }

        Assert.DoesNotContain("Start-ScheduledTask EA=Stop", Flow(run.Result, "batLaiLoi").Calls);

        var noTask = Flow(run.Result, "khongCoTacVu");
        Assert.Equal("giả lập lỗi Assert-CongTrong", noTask.Error);
        Assert.DoesNotContain(noTask.Calls, c => c.StartsWith("Enable-ScheduledTask", StringComparison.Ordinal));
        Assert.False(noTask.Changed);
    }

    [Fact]
    public async Task Install_PermissionChecks_StopBeforeCopyingFromALoosePackage_AndBeforeRegisteringFromALooseInstallFolder()
    {
        var run = await RunAsync(
            "$giuThat = @('Assert-QuyenThuMucGoi', 'Assert-QuyenThuMucCai')\n" + FlowFakes + AclFakes + """
                $heThong = Read-HeThongGiaLap $vao.FileSystem
                $global:KetQuaGia['Get-ThuMucChuongTrinhTrongGoi'] = 'C:\Setup\goi-1a2b3c4\KioskFingerprintHelper'
                $kq['goiLong'] = Invoke-KichBan 'Invoke-CaiDat' @() (New-TacVuGiaLap 'Ready') (New-TacVuGiaLap 'Ready')
                # Thư mục gói tạm của test (có appsettings.json thật) không có trong hệ thống file giả: từ đây kiểm tra gói là hàm giả.
                Set-Item -Path 'function:Assert-QuyenThuMucGoi' -Value $hamGia
                $global:KetQuaGia['Get-ThuMucChuongTrinhTrongGoi'] = $goiGiaLap
                $global:KetQuaGia['Get-ThuMucCai'] = 'C:\Program Files\BTH-DOP\DiemChi'
                $kq['caiLong'] = Invoke-KichBan 'Invoke-CaiDat' @() (New-TacVuGiaLap 'Ready') (New-TacVuGiaLap 'Ready')
                """,
            new JsonObject { ["FileSystem"] = PackageInSetupFolder().Merge(InstallFolderFs(loose: true)).ToJson() });
        if (run is null)
        {
            return;
        }

        var package = Flow(run.Result, "goiLong");
        Assert.StartsWith(PackageMessagePrefix, package.Error, StringComparison.Ordinal);
        Assert.EndsWith(PackageMessageSuffix, package.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(package.Calls, c => c.Contains("ScheduledTask", StringComparison.Ordinal));
        Assert.DoesNotContain("Copy-ChuongTrinh", package.Calls);
        Assert.False(package.Changed);
        Assert.Equal("Ready", package.TaskState);

        // Đã chép nhưng chưa ghi cấu hình, chưa đăng ký; tác vụ cũ vẫn tắt (không chạy chương trình từ thư mục quyền lỏng).
        var install = Flow(run.Result, "caiLong");
        Assert.StartsWith(InstallMessagePrefix, install.Error, StringComparison.Ordinal);
        Assert.EndsWith(InstallMessageSuffix, install.Error, StringComparison.Ordinal);
        AssertInOrder(install.Calls, "Disable-ScheduledTask EA=Stop", "Copy-ChuongTrinh");
        Assert.DoesNotContain("Set-CauHinhDiemChi", install.Calls);
        Assert.DoesNotContain(install.Calls, c => c.StartsWith("Register-ScheduledTask", StringComparison.Ordinal) || c.StartsWith("Enable-ScheduledTask", StringComparison.Ordinal));
        Assert.True(install.Changed);
        Assert.Equal("Disabled", install.TaskState);
    }

    [Fact]
    public async Task Uninstall_StopsWhenTheTaskCannotBeRemoved_AndKeepsTheFolder()
    {
        var run = await RunAsync(FlowFakes + """
            function Invoke-Go([string[]]$loiTai, $tacVu) {
                $null = New-Item -ItemType Directory -Path $caiGiaLap -Force
                Set-Content -LiteralPath (Join-Path $caiGiaLap 'KioskFingerprint.Helper.dll') -Value 'x'
                $r = Invoke-KichBan 'Invoke-GoCaiDat' $loiTai $tacVu $null
                $r['conThuMuc'] = Test-Path -LiteralPath $caiGiaLap
                return $r
            }
            $kq['xoaLoi'] = Invoke-Go @('Unregister-ScheduledTask') (New-TacVuGiaLap 'Running')
            $kq['tatLoi'] = Invoke-Go @('Disable-ScheduledTask') (New-TacVuGiaLap 'Running')
            $kq['du'] = Invoke-Go @() (New-TacVuGiaLap 'Running')
            $kq['khongCo'] = Invoke-Go @() $null
            """);
        if (run is null)
        {
            return;
        }

        foreach (var (name, command) in new[] { ("xoaLoi", "Unregister-ScheduledTask"), ("tatLoi", "Disable-ScheduledTask") })
        {
            var flow = Flow(run.Result, name);
            Assert.Equal($"giả lập lỗi {command}", flow.Error);
            Assert.True(flow.FolderExists, name);
            Assert.DoesNotContain("Remove-ChinhSachTrinhDuyet", flow.Calls);
            Assert.DoesNotContain(@"Đã xóa tác vụ \BTH-DOP\DiemChi.", flow.Lines);
        }

        var removed = Flow(run.Result, "du");
        Assert.Null(removed.Error);
        AssertInOrder(
            removed.Calls, "Disable-ScheduledTask EA=Stop", "Stop-ScheduledTask EA=Stop", "Unregister-ScheduledTask EA=Stop", "Stop-TienTrinhDiemChi",
            "Remove-ChinhSachTrinhDuyet");
        AssertModuleCallsStateErrorAction(removed.Calls);
        Assert.Contains(@"Đã xóa tác vụ \BTH-DOP\DiemChi.", removed.Lines);
        Assert.False(removed.FolderExists);
        Assert.StartsWith("Đã gỡ chương trình điểm chỉ: kiosk chỉ ký tay.", removed.Lines[^1], StringComparison.Ordinal);

        var none = Flow(run.Result, "khongCo");
        Assert.Null(none.Error);
        Assert.Contains(@"Không có tác vụ \BTH-DOP\DiemChi.", none.Lines);
        Assert.False(none.FolderExists);
    }

    // ---------------------------------------------------------------------------------------------------------------------------
    // Hệ thống file giả lập (quyền theo mặc định của Windows 11).

    private sealed record Rule(string Sid, long Rights, string Type = "Allow", bool InheritOnly = false);

    private sealed record Item(
        bool IsFolder, string? Owner, Rule[] Rules, string DriveType = "Fixed", bool IsLink = false, bool ListError = false, string? ReadError = null);

    /// <summary>Đường dẫn → mục, giữ thứ tự thêm vào (thứ tự Get-MucCon giả liệt kê).</summary>
    private sealed class FakeFileSystem
    {
        private readonly List<KeyValuePair<string, Item>> items = [];

        public Item this[string path]
        {
            get => items.First(i => i.Key == path).Value;
            set
            {
                var index = items.FindIndex(i => i.Key == path);
                if (index >= 0)
                {
                    items[index] = new(path, value);
                }
                else
                {
                    items.Add(new(path, value));
                }
            }
        }

        public FakeFileSystem Merge(FakeFileSystem other)
        {
            foreach (var item in other.items)
            {
                this[item.Key] = item.Value;
            }

            return this;
        }

        public JsonObject ToJson() => new(items.Select(i => KeyValuePair.Create(i.Key, JsonSerializer.SerializeToNode(i.Value))));
    }

    /// <summary>C:\: Authenticated Users tạo được thư mục (AppendData), Modify chỉ cho mục con tạo sau (InheritOnly).</summary>
    private static Rule[] RootAcl() =>
    [
        new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidUsers, ReadAndExecute),
        new(SidAuthenticatedUsers, Modify, InheritOnly: true), new(SidAuthenticatedUsers, AppendData),
    ];

    private static Rule[] ProgramFilesAcl() =>
    [
        new(SidTrustedInstaller, FullControl), new(SidTrustedInstaller, GenericAll, InheritOnly: true), new(SidSystem, Modify),
        new(SidSystem, GenericAll, InheritOnly: true), new(SidAdministrators, Modify), new(SidAdministrators, GenericAll, InheritOnly: true),
        new(SidUsers, ReadAndExecute), new(SidUsers, GenericReadExecute, InheritOnly: true), new(SidCreatorOwner, GenericAll, InheritOnly: true),
        new(SidAllAppPackages, ReadAndExecute), new(SidAllAppPackages, GenericReadExecute, InheritOnly: true),
        new(SidAllRestrictedAppPackages, ReadAndExecute), new(SidAllRestrictedAppPackages, GenericReadExecute, InheritOnly: true),
    ];

    /// <summary>Thư mục, file quản trị tạo trong C:\Program Files (PowerShell "Run as administrator"): kế thừa quyền của C:\Program Files.</summary>
    private static Rule[] UnderProgramFilesAcl() =>
    [
        new(SidTrustedInstaller, FullControl), new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidUsers, ReadAndExecute),
        new(SidCreatorOwner, GenericAll, InheritOnly: true), new(SidAllAppPackages, ReadAndExecute), new(SidAllRestrictedAppPackages, ReadAndExecute),
    ];

    /// <summary>Thư mục, file tạo dưới C:\ (C:\Setup, C:\SecuGen): kế thừa "Authenticated Users: Modify" của C:\.</summary>
    private static Rule[] UnderRootAcl() =>
    [
        new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidUsers, ReadAndExecute), new(SidAuthenticatedUsers, Modify),
    ];

    private static FakeFileSystem ProgramFilesChain() => new()
    {
        [@"C:\"] = new(true, SidTrustedInstaller, RootAcl()),
        [@"C:\Program Files"] = new(true, SidTrustedInstaller, ProgramFilesAcl()),
    };

    private static FakeFileSystem SdkInProgramFiles()
    {
        var fs = ProgramFilesChain();
        fs[@"C:\Program Files\SecuGen"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[Sdk] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[SdkDll] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{Sdk}\phu-tro-1.dll"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{Sdk}\ghi-chu.txt"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{Sdk}\PHU-TRO-2.DLL"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{Sdk}\con.dll"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{Sdk}\x86"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{Sdk}\x86\sgfplib.dll"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        return fs;
    }

    /// <summary>Thư mục SDK đã bỏ kế thừa (chỉ quản trị sửa được) nhưng nằm trong C:\SecuGen nhận quyền của C:\.</summary>
    private static FakeFileSystem SdkUnderRootFolder() => new()
    {
        [@"C:\"] = new(true, SidTrustedInstaller, RootAcl()),
        [@"C:\SecuGen"] = new(true, SidAdministrators, UnderRootAcl()),
        [@"C:\SecuGen\SDK"] = new(true, SidAdministrators, [new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidUsers, ReadAndExecute)]),
        [@"C:\SecuGen\SDK\sgfplib.dll"] = new(false, SidAdministrators, [new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidUsers, ReadAndExecute)]),
    };

    /// <summary>SDK để trong thư mục Downloads của người dùng kiosk: người dùng là chủ sở hữu, toàn quyền.</summary>
    private static FakeFileSystem SdkInDownloads()
    {
        Rule[] user = [new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidKioskUser, FullControl)];
        return new()
        {
            [@"C:\"] = new(true, SidTrustedInstaller, RootAcl()),
            [@"C:\Users"] = new(true, SidSystem, [new(SidSystem, FullControl), new(SidAdministrators, FullControl), new(SidUsers, ReadAndExecute), new(SidEveryone, ReadAndExecute)]),
            [@"C:\Users\kiosk"] = new(true, SidSystem, user),
            [@"C:\Users\kiosk\Downloads"] = new(true, SidKioskUser, user),
            [@"C:\Users\kiosk\Downloads\SDK"] = new(true, SidKioskUser, user),
            [@"C:\Users\kiosk\Downloads\SDK\sgfplib.dll"] = new(false, SidKioskUser, user),
        };
    }

    private static FakeFileSystem PackageInProgramFiles()
    {
        var fs = ProgramFilesChain();
        foreach (var folder in new[] { @"C:\Program Files\BTH-DOP", @"C:\Program Files\BTH-DOP\Goi", @"C:\Program Files\BTH-DOP\Goi\1a2b3c4", GoodPackage })
        {
            fs[folder] = new(true, SidAdministrators, UnderProgramFilesAcl());
        }

        fs[$@"{GoodPackage}\KioskFingerprint.Helper.dll"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\appsettings.json"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\runtimes"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\runtimes\win"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\runtimes\win\a.dll"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        return fs;
    }

    /// <summary>Gói trong C:\Program Files có thêm một thư mục con là liên kết và một thư mục con không liệt kê được.</summary>
    private static FakeFileSystem PackageTree()
    {
        var fs = ProgramFilesChain();
        foreach (var folder in new[] { @"C:\Program Files\BTH-DOP", @"C:\Program Files\BTH-DOP\Goi", @"C:\Program Files\BTH-DOP\Goi\1a2b3c4", GoodPackage })
        {
            fs[folder] = new(true, SidAdministrators, UnderProgramFilesAcl());
        }

        fs[$@"{GoodPackage}\KioskFingerprint.Helper.dll"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\appsettings.json"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\runtimes"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\lien-ket"] = new(true, SidAdministrators, UnderProgramFilesAcl(), IsLink: true);
        fs[$@"{GoodPackage}\lien-ket\an.dll"] = new(false, SidKioskUser, [new(SidKioskUser, FullControl)]);
        fs[$@"{GoodPackage}\khoa"] = new(true, SidAdministrators, UnderProgramFilesAcl(), ListError: true);
        fs[$@"{GoodPackage}\runtimes\win"] = new(true, SidAdministrators, UnderProgramFilesAcl());
        fs[$@"{GoodPackage}\runtimes\win\a.dll"] = new(false, SidAdministrators, UnderProgramFilesAcl());
        return fs;
    }

    /// <summary>Gói giải nén vào C:\Setup (cách cũ của hướng dẫn): mọi mục nhận "Authenticated Users: Modify" của C:\.</summary>
    private static FakeFileSystem PackageInSetupFolder() => new()
    {
        [@"C:\"] = new(true, SidTrustedInstaller, RootAcl()),
        [@"C:\Setup"] = new(true, SidAdministrators, UnderRootAcl()),
        [@"C:\Setup\goi-1a2b3c4"] = new(true, SidAdministrators, UnderRootAcl()),
        [SetupPackage] = new(true, SidAdministrators, UnderRootAcl()),
        [$@"{SetupPackage}\KioskFingerprint.Helper.dll"] = new(false, SidAdministrators, UnderRootAcl()),
        [$@"{SetupPackage}\appsettings.json"] = new(false, SidAdministrators, UnderRootAcl()),
    };

    /// <summary>Thư mục cài; <paramref name="loose"/>: C:\Program Files\BTH-DOP có từ trước do người dùng kiosk làm chủ, DiemChi cho Users sửa.</summary>
    private static FakeFileSystem InstallFolderFs(bool loose)
    {
        var fs = ProgramFilesChain();
        Rule[] users = [.. UnderProgramFilesAcl(), new(SidUsers, Modify)];
        fs[@"C:\Program Files\BTH-DOP"] = new(true, loose ? SidKioskUser : SidAdministrators, UnderProgramFilesAcl());
        fs[InstallFolder] = new(true, SidAdministrators, loose ? users : UnderProgramFilesAcl());
        fs[$@"{InstallFolder}\KioskFingerprint.Helper.dll"] = new(false, SidAdministrators, loose ? users : UnderProgramFilesAcl());
        fs[$@"{InstallFolder}\appsettings.json"] = new(
            false, SidAdministrators, [new(SidAdministrators, FullControl), new(SidSystem, FullControl), new(SidLocalService, ReadOnly)]);
        return fs;
    }

    // ---------------------------------------------------------------------------------------------------------------------------
    // Chạy script.

    private sealed record ScriptRun(string Output, JsonObject Result);

    private sealed record FlowRun(string? Error, string[] Lines, string[] Calls, bool Changed, string? TaskState, bool FolderExists);

    private static FlowRun Flow(JsonObject result, string name)
    {
        var flow = result[name]?.AsObject() ?? throw new InvalidOperationException($"Không có kết quả {name}.");
        return new(
            Text(flow["loi"]), Strings(flow["dong"]), Strings(flow["goi"]), flow["daThayDoi"]!.GetValue<bool>(), Text(flow["tacVu"]),
            flow["conThuMuc"]?.GetValue<bool>() ?? false);
    }

    /// <summary>Mọi lệnh ScheduledTasks đã gọi đều ghi rõ -ErrorAction: Stop, riêng Get-ScheduledTask là SilentlyContinue (chưa có tác vụ).</summary>
    private static void AssertModuleCallsStateErrorAction(string[] calls)
    {
        var moduleCalls = calls.Where(c => c.Contains(" EA=", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(moduleCalls);
        Assert.All(moduleCalls, c => Assert.True(
            c == "Get-ScheduledTask EA=SilentlyContinue" || (!c.StartsWith("Get-", StringComparison.Ordinal) && c.EndsWith(" EA=Stop", StringComparison.Ordinal)),
            $"Gọi {c}."));
    }

    /// <summary>Dòng gợi ý script thêm vào câu báo quyền khi chủ sở hữu bị báo là chính tài khoản đang chạy script (R2-2).</summary>
    private static string OwnerHint(string account) =>
        $"\nChủ sở hữu {account} là chính tài khoản đang chạy script: Windows để tài khoản làm chủ sở hữu những file, thư mục nó tạo " +
        "khi dùng tài khoản Administrator có sẵn (chưa bật Admin Approval Mode), khi UAC tắt hay khi không mở bằng \"Run as administrator\". " +
        "Chép, giải nén lại (thư mục cài: chạy -GoCaiDat rồi cài lại) bằng Windows PowerShell mở bằng \"Run as administrator\" từ một tài " +
        "khoản quản trị không phải Administrator có sẵn, khi UAC bật; cách khác xem docs/trien-khai.md, mục 11.";

    /// <summary>Các mục có trong <paramref name="calls"/> theo đúng thứ tự (mỗi mục tìm sau mục trước).</summary>
    private static void AssertInOrder(string[] calls, params string[] expected)
    {
        var from = 0;
        foreach (var item in expected)
        {
            var index = Array.IndexOf(calls, item, from);
            Assert.True(index >= 0, $"Không thấy {item} sau vị trí {from}: {string.Join(", ", calls)}");
            from = index + 1;
        }
    }

    private static JsonArray ToJson(IEnumerable<string> values) => new([.. values.Select(v => (JsonNode?)JsonValue.Create(v))]);

    private static JsonArray ToJson(IEnumerable<long> values) => new([.. values.Select(v => (JsonNode?)JsonValue.Create(v))]);

    private static string? Text(JsonNode? node) => node?.GetValue<string>();

    private static string[] Strings(JsonNode? node) => node switch
    {
        null => [],
        JsonArray array => [.. array.Select(n => n?.GetValue<string>() ?? string.Empty)],
        _ => [node.GetValue<string>()],
    };

    private static long[] Longs(JsonNode? node) => node switch
    {
        null => [],
        JsonArray array => [.. array.Select(n => n!.GetValue<long>())],
        _ => [node.GetValue<long>()],
    };

    /// <summary>
    /// Chạy <paramref name="body"/> sau khi nạp script (dot-source) trong một phạm vi con, bằng pwsh. Biến có sẵn cho body:
    /// <c>$vao</c> (<paramref name="input"/>), <c>$kq</c> (ghi kết quả), <c>$thuMucTam</c>, <c>$duongDanScript</c>. %ProgramFiles% là
    /// C:\Program Files như trên kiosk (máy build Linux không có biến này; câu báo của script lấy ví dụ đường dẫn từ nó). Không có pwsh
    /// thì bỏ qua (trả null), trừ trên máy build CI.
    /// </summary>
    private static async Task<ScriptRun?> RunAsync(string body, JsonObject? input = null)
    {
        var pwsh = FindPwsh();
        if (pwsh is null)
        {
            // Máy build CI (ubuntu) luôn có pwsh; máy dev không có thì bỏ qua.
            Assert.NotEqual("true", Environment.GetEnvironmentVariable("CI"));
            return null;
        }

        var dir = Directory.CreateTempSubdirectory("cai-dat-diem-chi-");
        try
        {
            var script = Path.Combine(dir.FullName, "cai-dat-diem-chi.ps1");
            await File.WriteAllBytesAsync(script, ScriptBytes());
            var inputFile = Path.Combine(dir.FullName, "vao.json");
            await File.WriteAllTextAsync(inputFile, (input ?? []).ToJsonString(), new UTF8Encoding(false));
            var resultFile = Path.Combine(dir.FullName, "ket-qua.json");
            var driver = Path.Combine(dir.FullName, "chay.ps1");
            await File.WriteAllTextAsync(driver, $$"""
                $ErrorActionPreference = 'Stop'
                $env:ProgramFiles = 'C:\Program Files'
                $duongDanScript = {{Quote(script)}}
                $thuMucTam = {{Quote(dir.FullName)}}
                $vao = [System.IO.File]::ReadAllText({{Quote(inputFile)}}) | ConvertFrom-Json
                $kq = [ordered]@{}
                & {
                    . $duongDanScript
                {{body}}
                }
                [System.IO.File]::WriteAllText({{Quote(resultFile)}}, (ConvertTo-Json -InputObject $kq -Depth 12 -Compress), (New-Object System.Text.UTF8Encoding($false)))
                """, new UTF8Encoding(true));

            var start = new ProcessStartInfo(pwsh, ["-NoProfile", "-NonInteractive", "-File", driver])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            start.Environment["POWERSHELL_TELEMETRY_OPTOUT"] = "1";
            start.Environment["POWERSHELL_UPDATECHECK"] = "Off";
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2)))
            {
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill(entireProcessTree: true);
                    throw new TimeoutException("pwsh chạy quá 2 phút.");
                }
            }

            Assert.True(process.ExitCode == 0, $"pwsh lỗi ({process.ExitCode}): {await error}\n{await output}");
            Assert.True(string.IsNullOrWhiteSpace(await error), await error);
            Assert.True(File.Exists(resultFile), $"Không có kết quả: {await output}");
            var result = JsonNode.Parse(await File.ReadAllTextAsync(resultFile))!.AsObject();
            return new ScriptRun(await output, result);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string? FindPwsh()
    {
        var name = OperatingSystem.IsWindows() ? "pwsh.exe" : "pwsh";
        return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => Path.Combine(d, name))
            .FirstOrDefault(File.Exists);
    }

    private static byte[] ScriptBytes()
    {
        using var stream = typeof(KioskInstallScriptTests).Assembly.GetManifestResourceStream("Deploy.Kiosk.cai-dat-diem-chi.ps1")
            ?? throw new InvalidOperationException("Thiếu cai-dat-diem-chi.ps1 trong tài nguyên test.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
