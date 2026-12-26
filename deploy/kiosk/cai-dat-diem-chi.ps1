<#
.SYNOPSIS
  Cài, cập nhật hoặc gỡ chương trình điểm chỉ trên kiosk Windows (quyết định 130) hoặc trên máy tính Windows của nhân viên
  (-MayNhanVien, quyết định 132) có máy đọc vân tay SecuGen.

.DESCRIPTION
  Chương trình điểm chỉ (thư mục KioskFingerprintHelper\ của gói) chạy bằng tài khoản LOCAL SERVICE, chỉ nghe tại
  http://127.0.0.1:18130 và chỉ trả lời trang kiosk có địa chỉ (Origin) đúng bằng -DiaChiKiosk. Script không có tham số bí mật nào.
  Cổng cấp phép (quyết định 130, 132): chưa có thư trả lời bằng văn bản của SecuGen cho phép hai điểm (c), (d) của giấy phép SDK
  thì không cài chương trình với máy đọc thật trên bất kỳ máy nào (kiosk, máy nhân viên), kể cả máy chạy thử (docs/trien-khai.md,
  mục 9b, 9c).
  Máy tính của nhân viên (-MayNhanVien, quyết định 132): để người bệnh điểm chỉ ở chế độ ký của trang phiếu mở trên máy đó. Cài y
  như trên kiosk (cùng các bước kiểm tra, chương trình, tác vụ, chính sách trình duyệt); -DiaChiTrang (tên khác của -DiaChiKiosk)
  là địa chỉ trang phiếu mà trình duyệt của máy mở, mỗi máy một địa chỉ (UAT hoặc Prod). Chỉ khác lời script in: mô tả tác vụ,
  phần tóm tắt, các việc còn lại sau khi cài (kèm lưu ý về Group Policy của máy thuộc miền); trong các câu báo khác, "kiosk" là
  máy đang cài. Script không biến máy thành kiosk: không khóa máy, không đổi tài khoản Windows.

  Cài (chạy lại nhiều lần được, kể cả khi cập nhật gói):
    1. Kiểm tra, sai một điều thì dừng (mã thoát 1), chưa đổi gì: -DiaChiKiosk đúng dạng; có -ThuMucSecuGen; Windows 11 x64
       (bản máy trạm, bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 x64 (bản dựng 19045, quyết định 133: cài được, script in
       một cảnh báo vì Windows 10 đã hết bản vá bảo mật thường kỳ và không nằm trong danh sách hệ điều hành Microsoft hỗ trợ cho
       .NET 10), Windows PowerShell bản 64-bit; quyền quản trị; "%ProgramFiles%\dotnet\dotnet.exe
       --list-runtimes" có Microsoft.NETCore.App 10.* và Microsoft.AspNetCore.App 10.*; có sgfplib.dll trong -ThuMucSecuGen (ổ đĩa
       trong của kiosk); chỉ quản trị sửa được sgfplib.dll, các DLL khác cùng thư mục, thư mục đó và mọi thư mục chứa nó tới gốc ổ
       đĩa; gói có đủ file; chỉ quản trị sửa được thư mục KioskFingerprintHelper\ của gói (mọi file, thư mục con) và mọi thư mục
       chứa nó; có Chrome hoặc Edge từ bản 146.
       "Chỉ quản trị sửa được" (chương trình chạy bằng LOCAL SERVICE nạp các file này): ở ổ đĩa trong, không phải liên kết (symbolic
       link, junction, mount point), chủ sở hữu là SYSTEM, Administrators hoặc TrustedInstaller, không tài khoản nào khác được ghi,
       thêm, xóa, đổi quyền, chiếm quyền (thư mục cha: được thêm file, thư mục mới; không được xóa, đổi quyền, chiếm quyền).
       Chỉ cảnh báo, vẫn cài: một trình duyệt dưới bản 146; không thấy thiết bị USB VID_1162 (máy đọc SecuGen); máy đọc dùng
       driver lớp Biometric của Windows; chữ ký số (Authenticode) của sgfplib.dll không hợp lệ.
    2. Tắt, dừng tác vụ \BTH-DOP\DiemChi và chương trình điểm chỉ đang chạy (chỉ dotnet.exe chạy KioskFingerprint.Helper.dll), rồi
       kiểm tra cổng 18130: không có chương trình nào nghe, không nằm trong dải cổng Windows giữ riêng. Sai thì bật lại tác vụ
       như cũ và dừng (mã thoát 1), chưa đổi gì.
    3. Chép KioskFingerprintHelper\ vào %ProgramFiles%\BTH-DOP\DiemChi (thay file cũ), rồi kiểm tra thư mục cài như thư mục gói
       (thư mục %ProgramFiles%\BTH-DOP có từ trước mà quyền lỏng thì dừng, chưa đăng ký tác vụ).
    4. Ghi appsettings.json (UTF-8 không BOM) từ file của gói: Helper:AllowedOrigin là địa chỉ đã chuẩn hóa, Reader:Kind là
       SecuGen, SecuGen:LibraryPath là đường dẫn đầy đủ tới sgfplib.dll, giữ QualityMinimum và FakeDetectionLevel của gói;
       khóa quyền file (bỏ kế thừa; Administrators, SYSTEM toàn quyền; LOCAL SERVICE chỉ đọc).
    5. Đăng ký (hoặc thay) tác vụ \BTH-DOP\DiemChi: tài khoản LOCAL SERVICE; chạy khi khởi động máy và từ lúc cài, lặp lại mỗi
       phút không hạn (đang chạy thì bỏ qua lần mới); không giới hạn thời gian chạy; chạy cả khi dùng pin; chạy bù khi lỡ lịch.
    6. Thêm đúng địa chỉ trang kiosk vào chính sách LoopbackNetworkAllowedForUrls của Chrome và Edge nếu chưa có (giá trị số trống
       tiếp theo; không đổi gì khác trong registry).
    7. Chạy tác vụ; hỏi trạng thái chương trình trong khoảng 15 giây, in tên mẫu máy đọc hoặc lỗi; kiểm tra CSP của
       <địa chỉ trang kiosk>/kiosk có http://127.0.0.1:18130 (chưa có thì sửa web.config của ConsentWeb một lần, mục 5.56).
  Gỡ (-GoCaiDat): tắt, dừng rồi xóa tác vụ; dừng chương trình; xóa khỏi LoopbackNetworkAllowedForUrls của Chrome và Edge chỉ các
  giá trị bằng địa chỉ trang kiosk (-DiaChiKiosk, không có thì lấy từ appsettings.json đã cài); xóa %ProgramFiles%\BTH-DOP\DiemChi.
  Chạy trong Windows PowerShell 5.1 (bản 64-bit) mở bằng "Run as administrator" trên máy cần cài. Mã thoát: 0 đã cài hoặc đã gỡ (kể cả
  khi bước kiểm tra sau cài báo chưa sẵn sàng: đọc các dòng script in), 1 dừng vì lỗi.
  Giải nén gói vào thư mục chỉ quản trị sửa được (ví dụ C:\Program Files\BTH-DOP\Goi\<mã gói>) bằng Expand-Archive trong PowerShell
  "Run as administrator" rồi chạy script từ đó: script không tự bảo vệ được nếu chính nó bị sửa trước khi chạy.
  Hướng dẫn đầy đủ: docs/trien-khai.md, mục 9b (kiosk), 9c (máy nhân viên), 5.56, 5.57 (máy chủ), 11 (xử lý sự cố).

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File 'C:\Program Files\BTH-DOP\Goi\1a2b3c4\cai-dat-diem-chi.ps1' -DiaChiKiosk 'https://phieudongthuan.benhvien.example' -ThuMucSecuGen 'C:\Program Files\SecuGen\SDK'

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File 'C:\Program Files\BTH-DOP\Goi\1a2b3c4\cai-dat-diem-chi.ps1' -MayNhanVien -DiaChiTrang 'https://phieudongthuan.benhvien.example' -ThuMucSecuGen 'C:\Program Files\SecuGen\SDK'

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File 'C:\Program Files\BTH-DOP\Goi\1a2b3c4\cai-dat-diem-chi.ps1' -GoCaiDat
#>
[CmdletBinding()]
param(
    # Địa chỉ trang kiosk mà trình duyệt mở (UAT hoặc Prod): https://tên-máy-chủ hoặc https://tên-máy-chủ:cổng, không có đường
    # dẫn. Bắt buộc khi cài; khi gỡ thì tùy chọn (không có thì lấy từ appsettings.json đã cài). Tên khác: -DiaChiTrang (trên máy
    # nhân viên là địa chỉ trang phiếu mà trình duyệt của máy mở).
    [Alias('DiaChiTrang')]
    [string]$DiaChiKiosk,
    # Thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro trên kiosk, ví dụ C:\Program Files\SecuGen\SDK. Bắt buộc khi cài.
    [string]$ThuMucSecuGen,
    # Thư mục gói có KioskFingerprintHelper\; bỏ trống thì dùng thư mục chứa script này.
    [string]$ThuMucGoi,
    # Gỡ chương trình điểm chỉ khỏi kiosk (hoặc máy nhân viên).
    [switch]$GoCaiDat,
    # Máy đang cài là máy tính Windows của nhân viên, không phải kiosk (quyết định 132): người bệnh điểm chỉ ở chế độ ký của
    # trang phiếu. Kiểm tra và cài như trên kiosk; chỉ khác lời script in (mô tả tác vụ, tóm tắt, việc còn lại sau khi cài).
    [switch]$MayNhanVien
)

$ErrorActionPreference = 'Stop'

# Thư mục gói mặc định tính ở đây, không tính trong param(): Windows PowerShell 5.1 gọi bằng "powershell -File" để trống
# $PSScriptRoot khi tính giá trị mặc định của tham số (gói 131 báo lỗi Join-Path "empty string").
if (-not $ThuMucGoi) {
    $ThuMucGoi = $PSScriptRoot
    if (-not $ThuMucGoi) { $ThuMucGoi = Split-Path -Parent $MyInvocation.MyCommand.Path }
}

# Giao kèo với trang kiosk (docs/api.md, mục 6g1): địa chỉ và cổng cố định.
$CongDiemChi = 18130
$DiaChiDiemChi = 'http://127.0.0.1:18130'
# Tác vụ Task Scheduler \BTH-DOP\DiemChi.
$ThuMucTacVu = '\BTH-DOP\'
$TenTacVu = 'DiemChi'
$TenThuMucChuongTrinh = 'KioskFingerprintHelper'
$TenDll = 'KioskFingerprint.Helper.dll'
$FileChuongTrinh = @('KioskFingerprint.Helper.dll', 'KioskFingerprint.Helper.deps.json', 'KioskFingerprint.Helper.runtimeconfig.json', 'appsettings.json')
$PhienBanTrinhDuyetToiThieu = 146
# Tài khoản chạy chương trình: LOCAL SERVICE (theo SID, không phụ thuộc ngôn ngữ của Windows).
$SidLocalService = 'S-1-5-19'
# Chính sách trình duyệt duy nhất script ghi: cho đúng trang kiosk gọi 127.0.0.1 (Chrome, Edge từ bản 146).
$KhoaChinhSach = [ordered]@{
    Chrome = 'SOFTWARE\Policies\Google\Chrome\LoopbackNetworkAllowedForUrls'
    Edge   = 'SOFTWARE\Policies\Microsoft\Edge\LoopbackNetworkAllowedForUrls'
}
# Tài khoản quản trị của Windows (theo SID): chỉ các tài khoản này được làm chủ sở hữu, được có quyền sửa thư viện SecuGen, file
# của chương trình điểm chỉ và các thư mục chứa chúng. Chương trình chạy bằng LOCAL SERVICE nạp các file đó: tài khoản khác thay được
# một file (hay đổi tên một thư mục trên đường dẫn rồi tạo thư mục giả) thì chương trình nạp mã lạ, đọc được mọi dấu vân tay.
$SidQuanTri = [ordered]@{
    'S-1-5-18'                                                       = 'SYSTEM'
    'S-1-5-32-544'                                                   = 'Administrators'
    'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464' = 'TrustedInstaller'
}
# Quy tắc không tính: CREATOR OWNER (chỉ dùng khi tạo file, thư mục con) và OWNER RIGHTS (quyền của chủ sở hữu, đã phải là quản trị).
$SidBoQua = @('S-1-3-0', 'S-1-3-4')
# Quyền sửa được một file, hoặc thư mục chứa file (thư mục của sgfplib.dll, thư mục chương trình và thư mục con của nó): ghi dữ liệu
# hoặc thêm file (0x2), nối dữ liệu hoặc thêm thư mục con (0x4), xóa file, thư mục con (0x40), xóa (0x10000), đổi quyền (0x40000),
# chiếm quyền sở hữu (0x80000), GENERIC_ALL (0x10000000), GENERIC_WRITE (0x40000000). Write, Modify, FullControl đều có các bit này.
$QuyenSuaFile = [int64](0x2 -bor 0x4 -bor 0x40 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000 -bor 0x40000000)
# Quyền sửa được một thư mục cha (từ thư mục chứa thư mục trên tới gốc ổ đĩa): xóa file, thư mục con (0x40), xóa (0x10000), đổi quyền,
# chiếm quyền sở hữu, GENERIC_ALL. Thêm file, thư mục mới (0x2, 0x4, GENERIC_WRITE) không thay được gì trên đường dẫn nên được (C:\
# cho Authenticated Users tạo thư mục).
$QuyenSuaThuMucCha = [int64](0x40 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000)
# Tên quyền trong câu báo (bit nào có trong quyền của tài khoản thì ghi tên đó).
$TenQuyen = [ordered]@{
    0x2        = 'ghi, thêm file'
    0x4        = 'nối, thêm thư mục con'
    0x40       = 'xóa file, thư mục con'
    0x10000    = 'xóa'
    0x40000    = 'đổi quyền'
    0x80000    = 'chiếm quyền sở hữu'
    0x10000000 = 'toàn quyền (GENERIC_ALL)'
    0x40000000 = 'ghi (GENERIC_WRITE)'
}
# Quyền đọc (Read) và Synchronize: quyền duy nhất của LOCAL SERVICE trên appsettings.json đã cài.
$QuyenChiDoc = [int64]0x120089
# Các khóa appsettings.json của gói mà script ghi (giống backend/src/KioskFingerprint.Helper/appsettings.json).
$KhoaCauHinh = [ordered]@{
    Helper  = @('AllowedOrigin')
    Reader  = @('Kind')
    SecuGen = @('LibraryPath', 'QualityMinimum', 'FakeDetectionLevel')
}
# Lớp thiết bị Biometric của Windows (driver vân tay của Windows Hello).
$LopBiometric = '{53D29EF7-377C-4D14-864B-EB3A85769359}'
$CauDiaChiSai = '-DiaChiKiosk không hợp lệ: chỉ ghi https://tên-máy-chủ hoặc https://tên-máy-chủ:cổng, đúng địa chỉ trang kiosk mà trình duyệt mở (ví dụ https://phieudongthuan.benhvien.example), không có đường dẫn (/kiosk), dấu ?, dấu #, tên đăng nhập hay ký tự đại diện (*).'
# Đã đổi gì trên kiosk chưa (để báo khi dừng giữa chừng).
$script:DaThayDoi = $false
# Tên tài khoản đã đổi từ SID (đổi một lần mỗi SID: tài khoản miền đổi chậm khi không tới được máy chủ miền).
$script:TenTaiKhoanDaDoi = @{}

function Write-Buoc([string]$noiDung) {
    Write-Host ''
    Write-Host "== $noiDung" -ForegroundColor Cyan
}

function Write-CanhBao([string]$noiDung) {
    Write-Host "Cảnh báo: $noiDung" -ForegroundColor Yellow
}

# Cách gọi máy đang cài trong lời script in: kiosk (mặc định, quyết định 130) hoặc máy nhân viên (-MayNhanVien, quyết định 132).
function Get-TenMay {
    if ($MayNhanVien) { return 'máy nhân viên' }
    return 'kiosk'
}

function Test-QuanTri {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Thư mục cài và dotnet.exe tính khi chạy, không tính lúc nạp script (kiểm thử các hàm trên máy không phải Windows).
function Get-ThuMucCai {
    return (Join-Path $env:ProgramFiles 'BTH-DOP\DiemChi')
}

function Get-DuongDanDotnet {
    return (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe')
}

# Chạy lệnh ngoài, trả mã thoát và các dòng in ra. Windows PowerShell 5.1 với ErrorActionPreference Stop biến dòng stderr của lệnh
# ngoài thành lỗi dừng script: trong hàm này đặt Continue (chỉ trong phạm vi hàm).
function Invoke-LenhNgoai([string]$lenh, [string[]]$thamSo) {
    $ErrorActionPreference = 'Continue'
    $dong = @(& $lenh @thamSo 2>$null)
    return [pscustomobject]@{ MaThoat = $LASTEXITCODE; Dong = [string[]]@($dong | ForEach-Object { [string]$_ }) }
}

# Chuẩn hóa địa chỉ trang kiosk như chương trình điểm chỉ (OriginNormalizer ở môi trường Production) để giá trị ghi vào
# Helper:AllowedOrigin và chính sách trình duyệt đúng bằng header Origin trình duyệt gửi: chỉ https; scheme, tên máy chủ chữ
# thường; bỏ :443; tên miền tiếng Việt đổi sang punycode; từ chối đường dẫn, ?, #, tên đăng nhập, ký tự đại diện. Sai thì báo lỗi.
function ConvertTo-DiaChiKiosk([string]$giaTri) {
    $chuoi = ([string]$giaTri).Trim()
    if (-not $chuoi) {
        throw 'Thiếu -DiaChiKiosk: địa chỉ trang kiosk mà trình duyệt mở (UAT hoặc Prod), ví dụ -DiaChiKiosk ''https://phieudongthuan.benhvien.example''.'
    }
    $phan = [regex]::Match($chuoi, '^(?<scheme>[A-Za-z][A-Za-z0-9+.\-]*)://(?<sau>.*)\z', [System.Text.RegularExpressions.RegexOptions]::Singleline)
    if (-not $phan.Success) { throw $CauDiaChiSai }
    $scheme = $phan.Groups['scheme'].Value.ToLowerInvariant()
    if ($scheme -eq 'http') {
        throw '-DiaChiKiosk phải dùng https (địa chỉ trang kiosk của bệnh viện), ví dụ https://phieudongthuan.benhvien.example.'
    }
    if ($scheme -ne 'https') { throw $CauDiaChiSai }

    # Sau tên máy chủ chỉ được có một dấu "/" hoặc không có gì; xét trên chuỗi gốc như chương trình điểm chỉ. So từng ký tự
    # (Ordinal), không dùng -cne: toán tử đó so theo văn hóa, bỏ qua ký tự như U+00AD, U+200B sau dấu "/".
    $sau = $phan.Groups['sau'].Value
    $cat = $sau.IndexOfAny([char[]]@('/', '?', '#', '\'))
    $mayChu = $sau
    if ($cat -ge 0) {
        if (-not [string]::Equals($sau.Substring($cat), '/', [System.StringComparison]::Ordinal)) { throw $CauDiaChiSai }
        $mayChu = $sau.Substring(0, $cat)
    }
    # Từ chối thêm: ký tự trình duyệt và .NET có thể đổi khác nhau (ß, ς, ký tự nối vô hình, dấu chấm không phải ASCII).
    if (-not $mayChu -or $mayChu -match '[@%*\s\x00-\x1F\x7F\u00DF\u03C2\u200C\u200D\u3002\uFF0E\uFF61]') { throw $CauDiaChiSai }

    # IPv6 chỉ nhận dạng số thập lục phân và không phải địa chỉ IPv4 viết dạng IPv6 (::ffff:192.0.2.1): trình duyệt và .NET viết lại
    # các địa chỉ đó mỗi bên một kiểu.
    $ipv6 = [regex]::Match($mayChu, '^\[(?<ip>[0-9A-Fa-f:]+)\](:(?<cong>[0-9]+))?\z')
    $thuong = [regex]::Match($mayChu, '^(?<ten>[^:\[\]]+)(:(?<cong>[0-9]+))?\z')
    if ($ipv6.Success) {
        $ip = $null
        if (-not [System.Net.IPAddress]::TryParse($ipv6.Groups['ip'].Value, [ref]$ip) -or
            $ip.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetworkV6 -or $ip.ToString().Contains('.')) { throw $CauDiaChiSai }
        $ten = '[' + $ip.ToString() + ']'
        $cong = $ipv6.Groups['cong']
    }
    elseif ($thuong.Success) {
        $cong = $thuong.Groups['cong']
        try {
            $ten = (New-Object System.Globalization.IdnMapping).GetAscii($thuong.Groups['ten'].Value.ToLowerInvariant()).ToLowerInvariant()
        }
        catch {
            throw $CauDiaChiSai
        }
        # Nhãn cuối là số (10, 0x7f) thì trình duyệt và .NET coi tên máy chủ là địa chỉ IPv4: chỉ nhận dạng a.b.c.d chuẩn (0-255,
        # không có số 0 ở đầu), không nhận dạng viết gọn, bát phân hay thập lục phân (mỗi bên đổi một kiểu).
        $nhanCuoi = $ten.Substring($ten.LastIndexOf('.') + 1)
        if ($nhanCuoi -cmatch '^([0-9]+|0x[0-9a-f]*)\z') {
            if ($ten -cnotmatch '^((25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])\.){3}(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])\z') {
                throw $CauDiaChiSai
            }
        }
        elseif ($ten -cnotmatch '^(?=.{1,253}\z)[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*\z') {
            throw $CauDiaChiSai
        }
    }
    else {
        throw $CauDiaChiSai
    }

    $phanCong = ''
    if ($cong.Success) {
        if ($cong.Value.Length -gt 10) { throw $CauDiaChiSai }
        $so = [int64]$cong.Value
        if ($so -lt 1 -or $so -gt 65535) { throw $CauDiaChiSai }
        if ($so -ne 443) { $phanCong = ':' + $so }
    }
    return 'https://' + $ten + $phanCong
}

# Quy tắc SecuGen:LibraryPath của chương trình điểm chỉ (D5): đường dẫn đầy đủ bắt đầu bằng ký tự ổ đĩa (C:\...), không phải đường
# dẫn mạng (\\máy\...) hay đường dẫn thiết bị (\\?\, \\.\), không có ký tự cấm, tên file là sgfplib.dll (không phân biệt hoa thường).
function Test-DuongDanSecuGen([string]$duongDan) {
    if ($duongDan.Length -lt 3) { return $false }
    if ([string]$duongDan[0] -cnotmatch '^[A-Za-z]\z' -or $duongDan[1] -ne [char]':' -or ($duongDan[2] -ne [char]'\' -and $duongDan[2] -ne [char]'/')) {
        return $false
    }
    for ($i = 2; $i -lt $duongDan.Length; $i++) {
        $kyTu = $duongDan[$i]
        if ([char]::IsControl($kyTu) -or ':<>"|?*'.IndexOf($kyTu) -ge 0) { return $false }
    }
    $ten = $duongDan.Substring($duongDan.LastIndexOfAny([char[]]@('\', '/')) + 1)
    return [string]::Equals($ten, 'sgfplib.dll', [System.StringComparison]::OrdinalIgnoreCase)
}

# Các bản .NET còn thiếu trong kết quả "dotnet --list-runtimes": cần Microsoft.NETCore.App 10.* và Microsoft.AspNetCore.App 10.*.
function Get-ThieuRuntime([string[]]$dong) {
    $thieu = New-Object System.Collections.Generic.List[string]
    foreach ($ten in @('Microsoft.NETCore.App', 'Microsoft.AspNetCore.App')) {
        $mau = '^' + [regex]::Escape($ten) + ' 10\.[0-9]+\.[0-9]+\S* \['
        $co = @(@($dong) | Where-Object { [string]$_ -cmatch $mau })
        if ($co.Count -eq 0) { $thieu.Add($ten) }
    }
    return $thieu.ToArray()
}

function Get-ThongTinHeDieuHanh {
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $kienTruc = $env:PROCESSOR_ARCHITEW6432
    if (-not $kienTruc) { $kienTruc = $env:PROCESSOR_ARCHITECTURE }
    return [pscustomobject]@{
        BanDung      = [int]$os.BuildNumber
        LoaiMay      = [int]$os.ProductType
        HeDieuHanh64 = [Environment]::Is64BitOperatingSystem
        TienTrinh64  = [Environment]::Is64BitProcess
        KienTruc     = [string]$kienTruc
    }
}

# Bản dựng thấp nhất được cài: Windows 10 bản 22H2 (19045, quyết định 133); Windows 11 bắt đầu từ bản dựng 22000.
$BanDungThapNhat = 19045
$BanDungWindows11 = 22000

# Lỗi về hệ điều hành: phải là Windows bản máy trạm x64, Windows 11 (bản dựng 22000 trở lên) hoặc Windows 10 bản 22H2 (bản dựng
# 19045, quyết định 133); PowerShell chạy bản 64-bit (registry và %ProgramFiles% của bản x86 trỏ sang chỗ khác).
function Get-LoiHeDieuHanh($may) {
    $loi = New-Object System.Collections.Generic.List[string]
    if ([int]$may.LoaiMay -ne 1) {
        $loi.Add("Máy này chạy Windows bản máy chủ: chương trình điểm chỉ chỉ cài trên $(Get-TenMay) Windows 11 hoặc Windows 10 bản 22H2, x64.")
    }
    elseif ([int]$may.BanDung -lt $BanDungThapNhat) {
        $loi.Add("Máy này chạy Windows bản dựng $($may.BanDung): chương trình điểm chỉ chỉ cài trên $(Get-TenMay) Windows 11 (bản dựng $BanDungWindows11 trở lên) hoặc Windows 10 bản 22H2 (bản dựng $BanDungThapNhat), x64.")
    }
    if (-not $may.HeDieuHanh64 -or [string]$may.KienTruc -ne 'AMD64') {
        $loi.Add("Windows của máy này không phải bản x64 ($($may.KienTruc)): chương trình điểm chỉ và thư viện SecuGen dùng bản x64.")
    }
    elseif (-not $may.TienTrinh64) {
        $loi.Add('Đang chạy Windows PowerShell (x86): mở "Windows PowerShell" bản 64-bit (không phải bản x86) bằng "Run as administrator" rồi chạy lại.')
    }
    return $loi.ToArray()
}

# Cảnh báo khi máy chạy Windows 10 bản 22H2 (quyết định 133): cài được, nhưng Windows 10 đã hết bản vá bảo mật thường kỳ và không
# nằm trong danh sách hệ điều hành Microsoft hỗ trợ cho .NET 10. Windows 11 thì không cảnh báo.
function Get-CanhBaoHeDieuHanh($may) {
    if ([int]$may.LoaiMay -eq 1 -and [int]$may.BanDung -ge $BanDungThapNhat -and [int]$may.BanDung -lt $BanDungWindows11) {
        return @("Máy này chạy Windows 10 (bản dựng $($may.BanDung)). Windows 10 đã hết bản vá bảo mật thường kỳ và không nằm trong danh sách hệ điều hành Microsoft hỗ trợ cho .NET 10: chương trình điểm chỉ vẫn được cài theo quyết định 133, bệnh viện đã chấp nhận rủi ro này. Nên nâng máy lên Windows 11.")
    }
    return @()
}

# Quyền (FileSystemRights hoặc số) thành số không âm 32 bit kiểu int64: GENERIC_READ (0x80000000) là bit dấu của số int, đổi thẳng
# sang int64 thì thành số âm.
function ConvertTo-SoQuyen($quyen) {
    if ($null -eq $quyen) { return [int64]0 }
    return ([int64]$quyen -band [int64]4294967295)
}

# Tên tài khoản của một SID (ví dụ NT AUTHORITY\Authenticated Users); Windows không đổi được (SID lạ, máy không phải Windows) thì $null.
function Get-TenTaiKhoan([string]$sid) {
    if (-not $script:TenTaiKhoanDaDoi.ContainsKey($sid)) {
        $ten = $null
        try {
            $ten = (New-Object System.Security.Principal.SecurityIdentifier $sid).Translate([System.Security.Principal.NTAccount]).Value
        }
        catch {
            $ten = $null
        }
        $script:TenTaiKhoanDaDoi[$sid] = $ten
    }
    return $script:TenTaiKhoanDaDoi[$sid]
}

# Tài khoản trong câu báo: tên tài khoản nếu đổi được từ SID, không thì chính SID.
function Get-TenHienThi([string]$sid) {
    if (-not $sid) { return '(không rõ)' }
    $ten = Get-TenTaiKhoan $sid
    if ($ten) { return $ten }
    return $sid
}

# Các vấn đề về quyền của những file, thư mục mà chương trình điểm chỉ (LOCAL SERVICE) nạp hoặc đi qua, mỗi vấn đề một dòng
# "<đường dẫn>: <vấn đề>". Mỗi đối tượng (Get-ThongTinQuyen): DuongDan; Loai là file, thu-muc (thư mục chứa file được nạp, thư mục
# chương trình và thư mục con của nó) hoặc thu-muc-cha; LoaiODia (DriveType); LienKet (reparse point); ChuSoHuu (SID); QuyTac, mỗi quy
# tắc có Sid, Quyen (số), Kieu (Allow, Deny), ChiKeThua (InheritOnly); Loi (không đọc được). Đạt khi: ở ổ đĩa trong (Fixed); không
# phải liên kết; chủ sở hữu là tài khoản quản trị ($SidQuanTri); không quy tắc Allow nào áp cho chính đối tượng cho tài khoản khác
# quyền sửa ($QuyenSuaFile; thư mục cha: $QuyenSuaThuMucCha). Không tính quy tắc Deny, quy tắc InheritOnly (chỉ áp cho file, thư mục
# con tạo sau), quy tắc của CREATOR OWNER, OWNER RIGHTS.
function Get-ViPhamQuyen($doiTuong) {
    $viPham = New-Object System.Collections.Generic.List[string]
    foreach ($d in @($doiTuong)) {
        if ($null -eq $d) { continue }
        $duongDan = [string]$d.DuongDan
        if ($d.Loi) {
            $viPham.Add("$($duongDan): $($d.Loi)")
            continue
        }
        if ([string]$d.LoaiODia -ne 'Fixed') {
            $loaiODia = [string]$d.LoaiODia
            if (-not $loaiODia) { $loaiODia = 'không phải ổ đĩa của kiosk' }
            $viPham.Add("$($duongDan): không ở ổ đĩa trong của kiosk ($loaiODia)")
        }
        if ($d.LienKet) { $viPham.Add("$($duongDan): là liên kết (symbolic link, junction hoặc mount point)") }
        if (-not $SidQuanTri.Contains([string]$d.ChuSoHuu)) {
            $viPham.Add("$($duongDan): chủ sở hữu là $(Get-TenHienThi ([string]$d.ChuSoHuu))")
        }
        $mat = $QuyenSuaFile
        if ([string]$d.Loai -eq 'thu-muc-cha') { $mat = $QuyenSuaThuMucCha }
        # Các quy tắc của cùng một tài khoản (quy tắc riêng, quy tắc kế thừa) gộp thành một dòng.
        $theoSid = [ordered]@{}
        foreach ($q in @($d.QuyTac)) {
            if ($null -eq $q -or [string]$q.Kieu -ne 'Allow' -or $q.ChiKeThua) { continue }
            $sid = [string]$q.Sid
            if ($SidQuanTri.Contains($sid) -or $SidBoQua -contains $sid) { continue }
            $quyen = ConvertTo-SoQuyen $q.Quyen
            if (($quyen -band $mat) -eq 0) { continue }
            if ($theoSid.Contains($sid)) { $theoSid[$sid] = [int64]$theoSid[$sid] -bor $quyen }
            else { $theoSid[$sid] = $quyen }
        }
        foreach ($sid in @($theoSid.Keys)) {
            $quyen = [int64]$theoSid[$sid]
            # Duyệt từng cặp (bit, tên): $TenQuyen[<số>] của từ điển [ordered] lấy theo vị trí, không theo khóa.
            $ten = @(foreach ($muc in $TenQuyen.GetEnumerator()) { if (($quyen -band $mat -band [int64]$muc.Key) -ne 0) { $muc.Value } }) -join ', '
            $viPham.Add(('{0}: {1} có quyền {2} (0x{3:X})' -f $duongDan, (Get-TenHienThi $sid), $ten, $quyen))
        }
    }
    return $viPham.ToArray()
}

# SID của tài khoản đang chạy script; không đọc được thì chuỗi rỗng.
function Get-SidNguoiChay {
    try {
        return [string][System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    }
    catch {
        return ''
    }
}

# Dòng gợi ý thêm vào câu báo (sau một dấu xuống dòng) khi chủ sở hữu bị báo của một file, thư mục là chính tài khoản đang chạy
# script; không có thì chuỗi rỗng. Khi UAC bật, Windows PowerShell mở bằng "Run as administrator" tạo file, thư mục thuộc nhóm
# Administrators; dùng tài khoản Administrator có sẵn của Windows (chưa bật Admin Approval Mode), khi UAC tắt hay khi không mở bằng
# "Run as administrator" thì chúng thuộc về chính tài khoản đó.
function Get-GoiYChuSoHuu($doiTuong) {
    $sid = Get-SidNguoiChay
    if (-not $sid -or $SidQuanTri.Contains($sid)) { return '' }
    foreach ($d in @($doiTuong)) {
        if ($null -ne $d -and -not $d.Loi -and [string]::Equals([string]$d.ChuSoHuu, $sid, [System.StringComparison]::OrdinalIgnoreCase)) {
            return ("`nChủ sở hữu " + (Get-TenHienThi $sid) + ' là chính tài khoản đang chạy script: Windows để tài khoản làm chủ sở hữu những file, thư mục nó tạo khi dùng tài khoản Administrator có sẵn (chưa bật Admin Approval Mode), khi UAC tắt hay khi không mở bằng "Run as administrator". ' +
                'Chép, giải nén lại (thư mục cài: chạy -GoCaiDat rồi cài lại) bằng Windows PowerShell mở bằng "Run as administrator" từ một tài khoản quản trị không phải Administrator có sẵn, khi UAC bật; cách khác xem docs/trien-khai.md, mục 11.')
        }
    }
    return ''
}

# Gốc của đường dẫn Windows: "C:\" hoặc "\\máy\thư-mục-chia-sẻ"; không có gốc thì chuỗi rỗng.
function Get-GocDuongDan([string]$duongDan) {
    $goc = [regex]::Match([string]$duongDan, '^(?:[A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)')
    if ($goc.Success) { return $goc.Value }
    return ''
}

# Các thư mục chứa một file hoặc thư mục, từ thư mục chứa gần nhất tới gốc ổ đĩa (kể cả gốc). Đường dẫn đã đầy đủ (Resolve-Path).
function Get-ThuMucCha([string]$duongDan) {
    $ketQua = New-Object System.Collections.Generic.List[string]
    $goc = Get-GocDuongDan $duongDan
    if (-not $goc) { return $ketQua.ToArray() }
    $phan = @($duongDan.Substring($goc.Length).Split([char[]]@('\'), [System.StringSplitOptions]::RemoveEmptyEntries))
    for ($i = $phan.Count - 1; $i -ge 1; $i--) {
        $ketQua.Add($goc.TrimEnd('\') + '\' + ($phan[0..($i - 1)] -join '\'))
    }
    if ($phan.Count -gt 0) { $ketQua.Add($goc) }
    return $ketQua.ToArray()
}

# Lỗi quyền của appsettings.json đã cài: phải bỏ kế thừa; chỉ Administrators, SYSTEM và LOCAL SERVICE (chỉ đọc) có quyền.
function Get-LoiQuyenCauHinh([bool]$boKeThua, $quyTac) {
    $loi = New-Object System.Collections.Generic.List[string]
    if (-not $boKeThua) { $loi.Add('còn kế thừa quyền của thư mục') }
    $docDuoc = $false
    foreach ($q in @($quyTac)) {
        if ($null -eq $q -or [string]$q.AccessControlType -ne 'Allow') { continue }
        $sid = [string]$q.IdentityReference.Value
        $quyen = [int64]$q.FileSystemRights
        if ($sid -eq $SidLocalService) {
            if (($quyen -band (-bnot $QuyenChiDoc)) -ne 0) { $loi.Add("LOCAL SERVICE có quyền ngoài quyền đọc ($($q.FileSystemRights))") }
            if (($quyen -band 1) -ne 0) { $docDuoc = $true }
        }
        elseif ($sid -ne 'S-1-5-32-544' -and $sid -ne 'S-1-5-18') {
            $loi.Add("còn quyền cho $sid ($($q.FileSystemRights))")
        }
    }
    if (-not $docDuoc) { $loi.Add('LOCAL SERVICE không đọc được file') }
    return $loi.ToArray()
}

# Dải cổng TCP Windows giữ riêng, đọc từ kết quả "netsh int ipv4 show excludedportrange protocol=tcp" (dòng "<đầu> <cuối> [*]";
# tiêu đề theo ngôn ngữ của Windows nên chỉ đọc các dòng số).
function Get-DaiCongGiuRieng([string[]]$dong) {
    $dai = New-Object System.Collections.Generic.List[object]
    foreach ($d in @($dong)) {
        if ([string]$d -cmatch '^\s*([0-9]{1,5})\s+([0-9]{1,5})(\s+\*)?\s*\z') {
            $dai.Add([pscustomobject]@{ Dau = [int]$Matches[1]; Cuoi = [int]$Matches[2] })
        }
    }
    return $dai.ToArray()
}

function Get-DaiChuaCong([int]$cong, $dai) {
    return @(@($dai) | Where-Object { $null -ne $_ -and $cong -ge $_.Dau -and $cong -le $_.Cuoi })
}

# Số bản chính của trình duyệt (146 trong "146.0.7680.80"); không đọc được thì -1.
function Get-PhienBanChinh([string]$phienBan) {
    if ($phienBan -cmatch '^\s*([0-9]{1,5})(\.|\s*\z)') { return [int]$Matches[1] }
    return -1
}

# Kết luận về trình duyệt đã cài: Loi (dừng) khi không có Chrome hay Edge từ bản tối thiểu; CanhBao cho từng trình duyệt dưới bản đó.
function Get-KetLuanTrinhDuyet($danhSach, [int]$toiThieu) {
    $ds = @(@($danhSach) | Where-Object { $null -ne $_ })
    $canhBao = New-Object System.Collections.Generic.List[string]
    $dat = @($ds | Where-Object { (Get-PhienBanChinh $_.PhienBan) -ge $toiThieu })
    $loi = $null
    if ($ds.Count -eq 0) {
        $loi = "Kiosk chưa có Chrome hay Edge: cài Chrome hoặc Edge (từ bản $toiThieu) rồi chạy lại."
    }
    elseif ($dat.Count -eq 0) {
        $loi = "Chrome, Edge trên kiosk đều dưới bản $toiThieu (" + (($ds | ForEach-Object { "$($_.Ten) $($_.PhienBan)" }) -join ', ') +
            '): cập nhật trình duyệt rồi chạy lại.'
    }
    else {
        foreach ($t in $ds) {
            if ((Get-PhienBanChinh $t.PhienBan) -lt $toiThieu) {
                $canhBao.Add("$($t.Ten) bản $($t.PhienBan) ($($t.DuongDan)) dưới bản $($toiThieu): trình duyệt này không gọi được chương trình điểm chỉ; cập nhật, hoặc chỉ mở trang kiosk bằng trình duyệt từ bản $toiThieu.")
            }
        }
    }
    return [pscustomobject]@{ Loi = $loi; CanhBao = $canhBao.ToArray() }
}

# Cảnh báo về máy đọc (thiết bị từ Get-PnpDevice -PresentOnly): không thấy thiết bị USB của SecuGen (VID_1162); máy đọc dùng driver
# lớp Biometric của Windows thay vì driver của SecuGen.
function Get-CanhBaoMayDoc($thietBi) {
    $canhBao = New-Object System.Collections.Generic.List[string]
    $secuGen = @(@($thietBi) | Where-Object { $null -ne $_ -and [string]$_.InstanceId -match '(^|\\)VID_1162&' })
    if ($secuGen.Count -eq 0) {
        $canhBao.Add('Không thấy máy đọc SecuGen đang cắm (thiết bị USB VID_1162): cắm máy đọc vào cổng USB của kiosk, cài driver của SecuGen. Script vẫn cài; cắm xong thì kiểm tra lại trên kiosk.')
    }
    elseif (@($secuGen | Where-Object { [string]$_.Class -eq 'Biometric' -or [string]$_.ClassGuid -eq $LopBiometric }).Count -gt 0) {
        $canhBao.Add('Máy đọc đang dùng driver vân tay của Windows (nhóm Biometric devices trong Device Manager), không phải driver của SecuGen: cài lại driver của SecuGen cho máy đọc.')
    }
    return $canhBao.ToArray()
}

# Số của giá trị mới trong danh sách chính sách (giá trị "1", "2", ...): số dương nhỏ nhất chưa dùng. Chrome, Edge đọc từ "1" tới
# chỗ trống đầu tiên nên không lấy "số lớn nhất + 1".
function Get-SoDaDung([string[]]$tenGiaTri) {
    $so = New-Object System.Collections.Generic.List[int]
    foreach ($ten in @($tenGiaTri)) {
        if ([string]$ten -cmatch '^[1-9][0-9]{0,8}\z') { $so.Add([int]$ten) }
    }
    return $so.ToArray()
}

function Get-SoGiaTriTiepTheo([string[]]$tenGiaTri) {
    $daDung = @(Get-SoDaDung $tenGiaTri)
    $so = 1
    while ($daDung -contains $so) { $so++ }
    return $so
}

# Các số trình duyệt bỏ qua vì đứng sau chỗ trống đầu tiên.
function Get-SoBiBoQua([string[]]$tenGiaTri) {
    $trong = Get-SoGiaTriTiepTheo $tenGiaTri
    return @(@(Get-SoDaDung $tenGiaTri) | Where-Object { $_ -gt $trong } | Sort-Object)
}

# Chuỗi JSON chỉ có ký tự ASCII: dấu ", \ và ký tự ngoài ASCII in được viết dạng thoát.
function ConvertTo-ChuoiJson([string]$giaTri) {
    $kq = New-Object System.Text.StringBuilder
    [void]$kq.Append('"')
    foreach ($kyTu in $giaTri.ToCharArray()) {
        $ma = [int]$kyTu
        if ($ma -eq 0x22) { [void]$kq.Append('\"') }
        elseif ($ma -eq 0x5C) { [void]$kq.Append('\\') }
        elseif ($ma -lt 0x20 -or $ma -gt 0x7E) { [void]$kq.Append(('\u{0:x4}' -f $ma)) }
        else { [void]$kq.Append($kyTu) }
    }
    [void]$kq.Append('"')
    return $kq.ToString()
}

# Số nguyên trong mục SecuGen của appsettings.json của gói; không có thì lấy mặc định như chương trình điểm chỉ; sai thì gói hỏng.
function Get-SoNguyenCauHinh($nhom, [string]$ten, [int]$macDinh, [int]$nhoNhat, [int]$lonNhat) {
    $thuocTinh = $null
    if ($null -ne $nhom) { $thuocTinh = $nhom.PSObject.Properties[$ten] }
    if ($null -eq $thuocTinh -or $null -eq $thuocTinh.Value -or ([string]$thuocTinh.Value).Trim() -eq '') { return $macDinh }
    $chuoi = ([string]$thuocTinh.Value).Trim()
    if ($chuoi -cmatch '^[+-]?[0-9]{1,9}\z') {
        $so = [int]$chuoi
        if ($so -ge $nhoNhat -and $so -le $lonNhat) { return $so }
    }
    throw "SecuGen:$ten trong appsettings.json của gói phải là số nguyên từ $nhoNhat đến $($lonNhat): gói hỏng, tải lại gói."
}

# Nội dung appsettings.json ghi vào thư mục cài: appsettings.json của gói với Helper:AllowedOrigin, Reader:Kind,
# SecuGen:LibraryPath thay bằng giá trị của kiosk, giữ QualityMinimum và FakeDetectionLevel của gói. Gói có mục hay khóa khác
# ($KhoaCauHinh) thì dừng: script và thư mục KioskFingerprintHelper\ không cùng một gói.
function New-NoiDungCauHinh([string]$jsonCuaGoi, [string]$diaChi, [string]$thuVien) {
    $goc = $null
    try {
        $goc = $jsonCuaGoi | ConvertFrom-Json
    }
    catch {
        $goc = $null
    }
    if ($goc -isnot [System.Management.Automation.PSCustomObject]) {
        throw 'appsettings.json trong gói không phải JSON hợp lệ: gói hỏng, tải lại gói.'
    }
    foreach ($muc in @($goc.PSObject.Properties)) {
        if (-not $KhoaCauHinh.Contains($muc.Name)) {
            throw "appsettings.json của gói có mục $($muc.Name) mà script không biết: dùng cai-dat-diem-chi.ps1 và thư mục $TenThuMucChuongTrinh\ của cùng một gói."
        }
        if ($muc.Value -isnot [System.Management.Automation.PSCustomObject]) {
            throw "Mục $($muc.Name) trong appsettings.json của gói không đúng dạng: gói hỏng, tải lại gói."
        }
        foreach ($khoa in @($muc.Value.PSObject.Properties)) {
            if ($KhoaCauHinh[$muc.Name] -notcontains $khoa.Name) {
                throw "appsettings.json của gói có khóa $($muc.Name):$($khoa.Name) mà script không biết: dùng cai-dat-diem-chi.ps1 và thư mục $TenThuMucChuongTrinh\ của cùng một gói."
            }
        }
    }
    $nhom = $null
    if ($null -ne $goc.PSObject.Properties['SecuGen']) { $nhom = $goc.SecuGen }
    $chatLuong = Get-SoNguyenCauHinh $nhom 'QualityMinimum' 50 1 100
    $chongGia = Get-SoNguyenCauHinh $nhom 'FakeDetectionLevel' 0 0 9
    $n = "`r`n"
    return '{' + $n +
        '  "Helper": {' + $n +
        '    "AllowedOrigin": ' + (ConvertTo-ChuoiJson $diaChi) + $n +
        '  },' + $n +
        '  "Reader": {' + $n +
        '    "Kind": "SecuGen"' + $n +
        '  },' + $n +
        '  "SecuGen": {' + $n +
        '    "LibraryPath": ' + (ConvertTo-ChuoiJson $thuVien) + ',' + $n +
        '    "QualityMinimum": ' + $chatLuong + ',' + $n +
        '    "FakeDetectionLevel": ' + $chongGia + $n +
        '  }' + $n +
        '}' + $n
}

function New-MoTaTrangThai([bool]$sanSang, [bool]$ban, [string]$cau) {
    return [pscustomobject]@{ SanSang = $sanSang; Ban = $ban; Cau = $cau }
}

# Diễn giải trả lời của GET /v1/status (giao kèo 1, docs/api.md mục 6g1) thành câu tiếng Việt kèm cách sửa; phần đầu câu giống câu
# nút "Kiểm tra" trên kiosk báo. Ban: máy đọc đang bận lấy dấu (hỏi lại sau vài giây).
function Get-MoTaTrangThai([int]$maHttp, [string]$noiDung) {
    if ($maHttp -eq 403) {
        return (New-MoTaTrangThai $false $false 'Chương trình điểm chỉ từ chối yêu cầu (HTTP 403): địa chỉ trang trong appsettings.json đã cài khác -DiaChiKiosk, hoặc một chương trình khác đang nghe cổng 18130. Chạy lại script.')
    }
    if ($maHttp -ne 200) {
        return (New-MoTaTrangThai $false $false "Chương trình điểm chỉ trả lời lạ (HTTP $maHttp): xem nhật ký (docs/trien-khai.md, mục 11).")
    }
    $trangThai = $null
    try {
        $trangThai = $noiDung | ConvertFrom-Json
    }
    catch {
        $trangThai = $null
    }
    if ($trangThai -isnot [System.Management.Automation.PSCustomObject] -or $null -eq $trangThai.contract) {
        return (New-MoTaTrangThai $false $false 'Chương trình điểm chỉ trả lời sai dạng: chạy lại cai-dat-diem-chi.ps1 của đúng gói đã cài lên máy chủ.')
    }
    if ([string]$trangThai.contract -ne '1') {
        return (New-MoTaTrangThai $false $false "Chương trình điểm chỉ khác phiên bản (giao kèo $($trangThai.contract), trang kiosk cần 1): chạy lại cai-dat-diem-chi.ps1 của đúng gói đã cài lên máy chủ.")
    }
    if ($trangThai.busy -eq $true) {
        return (New-MoTaTrangThai $false $true 'Máy đọc đang bận (đang lấy dấu): chờ vài giây rồi bấm "Kiểm tra" trên kiosk.')
    }
    if ($trangThai.ready -eq $true -and $null -ne $trangThai.reader) {
        return (New-MoTaTrangThai $true $false "Sẵn sàng ($($trangThai.reader.model)).")
    }
    switch ([string]$trangThai.problem) {
        'reader_missing' {
            return (New-MoTaTrangThai $false $false 'Chưa cắm máy đọc: cắm máy đọc vào cổng USB của kiosk (thử cổng khác), xem Device Manager, cài driver của SecuGen; rồi bấm "Kiểm tra" trên kiosk.')
        }
        'sdk_missing' {
            return (New-MoTaTrangThai $false $false 'Chưa cài thư viện SecuGen: chương trình không nạp được sgfplib.dll (file bị xóa hoặc chuyển chỗ, bản x86 thay vì x64, thiếu thư viện đi kèm của SDK). Cài lại FDx SDK Pro bản x64 rồi chạy lại script với đúng -ThuMucSecuGen.')
        }
        'reader_error' {
            return (New-MoTaTrangThai $false $false 'Máy đọc báo lỗi: rút máy đọc ra cắm lại, khởi động lại kiosk; máy đọc nằm ở Biometric devices trong Device Manager thì cài lại driver của SecuGen; xem nhật ký (docs/trien-khai.md, mục 11).')
        }
    }
    return (New-MoTaTrangThai $false $false "Chưa sẵn sàng (problem = $($trangThai.problem)): xem nhật ký (docs/trien-khai.md, mục 11).")
}

# Diễn giải LastTaskResult của tác vụ \BTH-DOP\DiemChi (mã thoát của chương trình: 2 cấu hình, 3 cổng, 4 canh giờ).
function Get-MoTaMaThoat($ma) {
    if ($null -eq $ma) { return 'chưa có kết quả' }
    $so = [int64]$ma -band [int64]4294967295
    switch ($so) {
        0 { return 'mã 0: chương trình đã dừng bình thường' }
        2 { return 'mã 2: cấu hình sai, chương trình không chạy (appsettings.json thiếu, không đọc được hoặc sai; chạy lại script)' }
        3 { return 'mã 3: không mở được 127.0.0.1:18130 (chương trình khác đang nghe cổng, hoặc cổng nằm trong dải Windows giữ riêng)' }
        4 { return 'mã 4: máy đọc treo, chương trình tự thoát; Task Scheduler chạy lại trong vòng 1 phút' }
        267009 { return 'mã 267009: đang chạy' }
        267011 { return 'mã 267011: chưa chạy lần nào' }
        267014 { return 'mã 267014: tác vụ bị dừng (script hoặc người dùng dừng)' }
    }
    if ($so -eq [Convert]::ToInt64('8004131F', 16)) { return 'mã 0x8004131F: lần chạy mới bị bỏ qua vì chương trình đang chạy' }
    if ($so -eq [Convert]::ToInt64('E0434352', 16)) { return 'mã 0xE0434352: .NET báo lỗi không xử lý được (xem nhật ký)' }
    if ($so -eq [Convert]::ToInt64('80070002', 16)) { return 'mã 0x80070002: không thấy file (dotnet.exe hoặc chương trình); chạy lại script' }
    return ('mã 0x{0:X8}' -f $so)
}

# CSP của trang kiosk có cho trang gọi chương trình điểm chỉ không: 'khong-co' (không có header), 'cho-phep' (mọi chính sách có
# http://127.0.0.1:18130 trong connect-src, hoặc default-src khi không có connect-src), 'chan'.
function Test-CspChoPhep([string]$csp) {
    if ([string]::IsNullOrWhiteSpace($csp)) { return 'khong-co' }
    foreach ($chinhSach in ($csp -split ',')) {
        $nguon = $null
        $macDinh = $null
        foreach ($chiThi in ($chinhSach -split ';')) {
            $phan = @($chiThi.Trim() -split '\s+' | Where-Object { $_ })
            if ($phan.Count -eq 0) { continue }
            $tenChiThi = $phan[0].ToLowerInvariant()
            if ($tenChiThi -eq 'connect-src' -and $null -eq $nguon) { $nguon = @($phan | Select-Object -Skip 1) }
            elseif ($tenChiThi -eq 'default-src' -and $null -eq $macDinh) { $macDinh = @($phan | Select-Object -Skip 1) }
        }
        if ($null -eq $nguon) { $nguon = $macDinh }
        if ($null -eq $nguon) { continue }
        if (@($nguon | Where-Object { ([string]$_).TrimEnd('/') -eq $DiaChiDiemChi }).Count -eq 0) { return 'chan' }
    }
    return 'cho-phep'
}

# Tiến trình chương trình điểm chỉ của mình: chỉ dotnet.exe có KioskFingerprint.Helper.dll trong dòng lệnh.
function Select-TienTrinhDiemChi($tienTrinh) {
    return @(@($tienTrinh) | Where-Object {
            $null -ne $_ -and [string]$_.Name -eq 'dotnet.exe' -and
            ([string]$_.CommandLine).IndexOf($TenDll, [System.StringComparison]::OrdinalIgnoreCase) -ge 0
        })
}

function Get-TienTrinhDiemChi {
    return @(Select-TienTrinhDiemChi @(Get-CimInstance -ClassName Win32_Process -Filter "Name = 'dotnet.exe'"))
}

function Stop-TienTrinhDiemChi {
    foreach ($tienTrinh in @(Get-TienTrinhDiemChi)) {
        Write-Host "Dừng chương trình điểm chỉ đang chạy (dotnet.exe, PID $($tienTrinh.ProcessId))."
        Stop-Process -Id $tienTrinh.ProcessId -Force -ErrorAction SilentlyContinue
    }
    for ($i = 0; $i -lt 30; $i++) {
        $conLai = @(Get-TienTrinhDiemChi)
        if ($conLai.Count -eq 0) { return }
        Start-Sleep -Seconds 1
    }
    throw "Chương trình điểm chỉ không dừng sau 30 giây (dotnet.exe, PID $((@($conLai | ForEach-Object { $_.ProcessId })) -join ', ')): khởi động lại kiosk rồi chạy lại script."
}

# Lệnh của các module ScheduledTasks, NetTCPIP, PnpDevice là hàm của module (CDXML): chúng đọc $ErrorActionPreference của phạm vi
# toàn cục, không phải của script (chạy script bằng ".\cai-dat-diem-chi.ps1" hay "&" thì lỗi của chúng không làm script dừng). Mỗi
# lần gọi ghi rõ -ErrorAction: Stop khi lỗi phải làm script dừng; SilentlyContinue khi không có kết quả là bình thường (tác vụ chưa
# có, cổng không ai nghe) và kết quả rỗng được xử lý.
function Get-TacVuDiemChi {
    return (Get-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction SilentlyContinue)
}

function Test-TacVuDangBat {
    $tacVu = Get-TacVuDiemChi
    return ($null -ne $tacVu -and [string]$tacVu.State -ne 'Disabled')
}

# Tắt rồi dừng tác vụ: tắt trước để lần lặp mỗi phút không chạy lại chương trình trong lúc chép file.
function Stop-TacVuDiemChi {
    $tacVu = Get-TacVuDiemChi
    if ($null -eq $tacVu) { return }
    if ([string]$tacVu.State -ne 'Disabled') { Disable-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction Stop | Out-Null }
    Stop-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction Stop
    for ($i = 0; $i -lt 30; $i++) {
        if ([string](Get-TacVuDiemChi).State -ne 'Running') { return }
        Start-Sleep -Seconds 1
    }
    throw "Tác vụ $ThuMucTacVu$TenTacVu không dừng sau 30 giây: khởi động lại kiosk rồi chạy lại script."
}

# Dừng ở bước 2 (chưa chép gì): bật lại và chạy tác vụ đang bật trước khi chạy script, kiosk như cũ.
function Restore-TacVuDiemChi {
    try {
        Enable-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction Stop | Out-Null
        Start-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction Stop
        Write-Host "Đã bật lại tác vụ $ThuMucTacVu$TenTacVu như trước khi chạy script."
    }
    catch {
        $script:DaThayDoi = $true
        Write-CanhBao "Không bật lại được tác vụ $ThuMucTacVu$TenTacVu ($($_.Exception.Message)): sửa lỗi bên dưới rồi chạy lại script."
    }
}

# Sau khi dừng chương trình của mình: cổng 18130 không có chương trình nào nghe và không nằm trong dải cổng Windows giữ riêng.
function Assert-CongTrong {
    $loi = $null
    $netsh = Invoke-LenhNgoai 'netsh.exe' @('int', 'ipv4', 'show', 'excludedportrange', 'protocol=tcp')
    if ($netsh.MaThoat -ne 0) {
        $loi = "Không đọc được dải cổng Windows giữ riêng (netsh int ipv4 show excludedportrange protocol=tcp, mã $($netsh.MaThoat))."
    }
    else {
        $dai = @(Get-DaiChuaCong $CongDiemChi @(Get-DaiCongGiuRieng $netsh.Dong))
        if ($dai.Count -gt 0) {
            $loi = "Cổng $CongDiemChi nằm trong dải cổng Windows giữ riêng $($dai[0].Dau)-$($dai[0].Cuoi) (thường do Hyper-V, WSL hoặc Docker): chương trình điểm chỉ không mở được cổng. Báo lập trình viên (cổng cố định trong giao kèo)."
        }
    }
    if ($null -eq $loi) {
        $nghe = @()
        for ($i = 0; $i -lt 10; $i++) {
            $nghe = @(Get-NetTCPConnection -State Listen -LocalPort $CongDiemChi -ErrorAction SilentlyContinue)
            if ($nghe.Count -eq 0) { return }
            Start-Sleep -Seconds 1
        }
        $moTa = @($nghe | ForEach-Object {
                $tenTienTrinh = (Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName
                "$($_.LocalAddress):$($_.LocalPort) (PID $($_.OwningProcess) $tenTienTrinh)"
            }) -join '; '
        $loi = "Cổng $CongDiemChi đang có chương trình khác nghe: $moTa. Tắt chương trình đó (Get-NetTCPConnection -LocalPort $CongDiemChi -State Listen) rồi chạy lại."
    }
    throw $loi
}

# Các mục ngay trong một thư mục, kể cả file ẩn, file hệ thống (chỉ chạy trên Windows): đường dẫn đầy đủ, là thư mục không, là
# liên kết (reparse point) không.
function Get-MucCon([string]$thuMuc) {
    return @(Get-ChildItem -LiteralPath $thuMuc -Force | ForEach-Object {
            [pscustomobject]@{
                DuongDan = [string]$_.FullName
                LaThuMuc = [bool]$_.PSIsContainer
                LienKet  = (($_.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0)
            }
        })
}

# Quyền của một file hoặc thư mục cho Get-ViPhamQuyen (chỉ chạy trên Windows): loại ổ đĩa, có phải liên kết không, chủ sở hữu và
# mọi quy tắc truy cập (quy tắc riêng và kế thừa) theo SID. Không đọc được thì ghi vào Loi: Get-ViPhamQuyen báo, không bỏ qua.
function Get-ThongTinQuyen([string]$duongDan, [string]$loai) {
    $thongTin = [pscustomobject]@{ DuongDan = $duongDan; Loai = $loai; LoaiODia = ''; LienKet = $false; ChuSoHuu = $null; QuyTac = @(); Loi = $null }
    try {
        $goc = Get-GocDuongDan $duongDan
        if ($goc -cmatch '^[A-Za-z]:\\\z') { $thongTin.LoaiODia = [string](New-Object System.IO.DriveInfo $goc).DriveType }
        $muc = Get-Item -LiteralPath $duongDan -Force
        $thongTin.LienKet = (($muc.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0)
        $acl = Get-Acl -LiteralPath $duongDan
        $chu = $acl.GetOwner([System.Security.Principal.SecurityIdentifier])
        if ($null -ne $chu) { $thongTin.ChuSoHuu = $chu.Value }
        $thongTin.QuyTac = @(@($acl.GetAccessRules($true, $true, [System.Security.Principal.SecurityIdentifier])) | ForEach-Object {
                [pscustomobject]@{
                    Sid       = [string]$_.IdentityReference.Value
                    Quyen     = ConvertTo-SoQuyen $_.FileSystemRights
                    Kieu      = [string]$_.AccessControlType
                    ChiKeThua = (($_.PropagationFlags -band [System.Security.AccessControl.PropagationFlags]::InheritOnly) -ne 0)
                }
            })
    }
    catch {
        $thongTin.Loi = "không đọc được quyền ($($_.Exception.Message))"
    }
    return $thongTin
}

# Đối tượng báo lỗi khi không liệt kê được một thư mục (Get-ViPhamQuyen báo).
function New-LoiLietKe([string]$thuMuc, $loi) {
    return [pscustomobject]@{ DuongDan = $thuMuc; Loai = 'thu-muc'; Loi = "không liệt kê được các file trong thư mục ($($loi.Exception.Message))" }
}

# Các file, thư mục phải kiểm tra khi chương trình điểm chỉ nạp thư viện SecuGen: sgfplib.dll, mọi DLL khác trong cùng thư mục
# (sgfplib.dll nạp các DLL đi kèm từ thư mục của nó), chính thư mục đó (quy tắc thư mục chứa file) và mọi thư mục chứa nó tới gốc ổ
# đĩa (quy tắc thư mục cha).
function Get-DoiTuongThuVien([string]$dll) {
    $doiTuong = New-Object System.Collections.Generic.List[object]
    $doiTuong.Add((Get-ThongTinQuyen $dll 'file'))
    $cha = @(Get-ThuMucCha $dll)
    if ($cha.Count -eq 0) { return $doiTuong.ToArray() }
    try {
        $mucCon = @(Get-MucCon $cha[0])
    }
    catch {
        $mucCon = @()
        $doiTuong.Add((New-LoiLietKe $cha[0] $_))
    }
    foreach ($muc in $mucCon) {
        $duongDan = [string]$muc.DuongDan
        if (-not $muc.LaThuMuc -and $duongDan -like '*.dll' -and -not [string]::Equals($duongDan, $dll, [System.StringComparison]::OrdinalIgnoreCase)) {
            $doiTuong.Add((Get-ThongTinQuyen $duongDan 'file'))
        }
    }
    $doiTuong.Add((Get-ThongTinQuyen $cha[0] 'thu-muc'))
    foreach ($thuMuc in @($cha | Select-Object -Skip 1)) { $doiTuong.Add((Get-ThongTinQuyen $thuMuc 'thu-muc-cha')) }
    return $doiTuong.ToArray()
}

# Các file, thư mục phải kiểm tra của một thư mục chương trình (KioskFingerprintHelper\ của gói, thư mục cài): mọi file (quy tắc file)
# và thư mục con (quy tắc thư mục chứa file) bên trong, không đi vào liên kết (liên kết bị báo); chính thư mục đó; mọi thư mục chứa nó
# tới gốc ổ đĩa (quy tắc thư mục cha).
function Get-DoiTuongThuMucChuongTrinh([string]$thuMuc) {
    $doiTuong = New-Object System.Collections.Generic.List[object]
    $canXem = New-Object System.Collections.Generic.Queue[string]
    $canXem.Enqueue($thuMuc)
    while ($canXem.Count -gt 0) {
        $hienTai = $canXem.Dequeue()
        try {
            $mucCon = @(Get-MucCon $hienTai)
        }
        catch {
            $doiTuong.Add((New-LoiLietKe $hienTai $_))
            continue
        }
        foreach ($muc in $mucCon) {
            $duongDan = [string]$muc.DuongDan
            if ($muc.LaThuMuc) {
                $doiTuong.Add((Get-ThongTinQuyen $duongDan 'thu-muc'))
                if (-not $muc.LienKet) { $canXem.Enqueue($duongDan) }
            }
            else {
                $doiTuong.Add((Get-ThongTinQuyen $duongDan 'file'))
            }
        }
    }
    $doiTuong.Add((Get-ThongTinQuyen $thuMuc 'thu-muc'))
    foreach ($cha in @(Get-ThuMucCha $thuMuc)) { $doiTuong.Add((Get-ThongTinQuyen $cha 'thu-muc-cha')) }
    return $doiTuong.ToArray()
}

# sgfplib.dll trong thư mục SDK: phải có, theo quy tắc D5 (ổ đĩa của kiosk, không phải thư mục mạng), trên ổ đĩa trong (không
# phải ổ mạng hay ổ rời: tài khoản LOCAL SERVICE không thấy ổ mạng đã gắn, ổ rời thay được).
function Get-ThuVienSecuGen([string]$thuMuc) {
    if (Test-Path -LiteralPath $thuMuc -PathType Leaf) {
        throw "-ThuMucSecuGen là thư mục chứa sgfplib.dll, không phải chính file: ghi -ThuMucSecuGen '$(Split-Path -Parent $thuMuc)'."
    }
    if (-not (Test-Path -LiteralPath $thuMuc -PathType Container)) {
        throw "Không thấy thư mục $thuMuc. -ThuMucSecuGen là thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro, ví dụ $env:ProgramFiles\SecuGen\SDK."
    }
    $thuMucDayDu = (Resolve-Path -LiteralPath $thuMuc).ProviderPath
    $dll = Join-Path $thuMucDayDu 'sgfplib.dll'
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
        throw "Không có sgfplib.dll trong $($thuMucDayDu): cài FDx SDK Pro bản x64, ghi -ThuMucSecuGen là thư mục chứa sgfplib.dll bản x64."
    }
    if (-not (Test-DuongDanSecuGen $dll)) {
        throw "Thư viện SecuGen phải ở ổ đĩa của kiosk (dạng C:\...\sgfplib.dll), không dùng thư mục mạng (\\...) hay đường dẫn thiết bị: $dll"
    }
    $oDia = New-Object System.IO.DriveInfo ($dll.Substring(0, 1))
    if ([string]$oDia.DriveType -ne 'Fixed') {
        throw "Thư viện SecuGen phải ở ổ đĩa trong của kiosk, không dùng ổ mạng hay ổ rời ($($oDia.Name) là $($oDia.DriveType)): $dll"
    }
    return $dll
}

# Chỉ quản trị sửa được sgfplib.dll, các DLL cùng thư mục, thư mục đó và mọi thư mục chứa nó (Get-ViPhamQuyen); sai thì dừng, báo mọi
# vấn đề một lần.
function Assert-QuyenThuVien([string]$dll) {
    $doiTuong = @(Get-DoiTuongThuVien $dll)
    $viPham = @(Get-ViPhamQuyen $doiTuong)
    if ($viPham.Count -gt 0) {
        throw ('Thư viện SecuGen chưa an toàn (chương trình điểm chỉ chạy bằng LOCAL SERVICE nạp sgfplib.dll và các DLL cùng thư mục: chỉ quản trị được sửa các file đó và mọi thư mục chứa chúng): ' +
            ($viPham -join '; ') + '. Chép (không di chuyển: file di chuyển giữ chủ sở hữu, quyền cũ) các file của SDK vào một thư mục thuộc ' + $env:ProgramFiles + ' mà chỉ quản trị sửa được (ví dụ ' +
            $env:ProgramFiles + '\SecuGen\SDK) bằng Windows PowerShell mở bằng "Run as administrator", rồi chạy lại với -ThuMucSecuGen là thư mục đó.' + (Get-GoiYChuSoHuu $doiTuong))
    }
}

# Trước khi chép: chỉ quản trị sửa được thư mục KioskFingerprintHelper\ của gói (mọi file, thư mục con) và mọi thư mục chứa nó. Thư mục
# giải nén như C:\Setup\... nhận quyền "Authenticated Users: Modify" của C:\: ai cũng thay được file trước khi quản trị chạy script.
function Assert-QuyenThuMucGoi([string]$thuMuc) {
    $doiTuong = @(Get-DoiTuongThuMucChuongTrinh $thuMuc)
    $viPham = @(Get-ViPhamQuyen $doiTuong)
    if ($viPham.Count -gt 0) {
        throw ('Thư mục gói chưa an toàn (chương trình điểm chỉ chép từ thư mục ' + $TenThuMucChuongTrinh + '\ của gói sẽ chạy bằng LOCAL SERVICE: chỉ quản trị được sửa các file đó và mọi thư mục chứa chúng): ' +
            ($viPham -join '; ') + '. Giải nén gói vào một thư mục chỉ quản trị sửa được, ví dụ ' + $env:ProgramFiles + '\BTH-DOP\Goi\<mã gói>, bằng Expand-Archive trong Windows PowerShell mở bằng "Run as administrator", rồi chạy script trong thư mục đó.' +
            (Get-GoiYChuSoHuu $doiTuong))
    }
}

# Sau khi chép, trước khi đăng ký và bật tác vụ: thư mục cài cũng phải chỉ quản trị sửa được (thư mục %ProgramFiles%\BTH-DOP hay thư
# mục cài có từ trước với quyền lỏng: robocopy không đổi quyền của thư mục đã có). Sai thì dừng, tác vụ chưa có hoặc vẫn tắt.
function Assert-QuyenThuMucCai([string]$thuMuc) {
    $doiTuong = @(Get-DoiTuongThuMucChuongTrinh $thuMuc)
    $viPham = @(Get-ViPhamQuyen $doiTuong)
    if ($viPham.Count -gt 0) {
        throw ('Thư mục cài chưa an toàn (chương trình điểm chỉ chạy bằng LOCAL SERVICE từ thư mục này: chỉ quản trị được sửa các file trong đó và mọi thư mục chứa nó): ' +
            ($viPham -join '; ') + '. Chương trình điểm chỉ chưa chạy (tác vụ chưa đăng ký hoặc đang tắt). Chạy script với -GoCaiDat (xóa thư mục cài) rồi cài lại; vẫn báo ở ' +
            @(Get-ThuMucCha $thuMuc)[0] + ' thì xem docs/trien-khai.md, mục 11.' + (Get-GoiYChuSoHuu $doiTuong))
    }
}

function Assert-DotnetRuntime([string]$dotnet) {
    $cach = "Cài .NET Runtime 10 và ASP.NET Core Runtime 10 bản Windows x64 vào thư mục mặc định $env:ProgramFiles\dotnet (không cần Hosting Bundle) rồi chạy lại."
    if (-not (Test-Path -LiteralPath $dotnet -PathType Leaf)) { throw "Không thấy $($dotnet): $cach" }
    $ketQua = Invoke-LenhNgoai $dotnet @('--list-runtimes')
    $thieu = @(Get-ThieuRuntime $ketQua.Dong)
    if ($ketQua.MaThoat -ne 0 -or $thieu.Count -gt 0) {
        throw "`"$dotnet --list-runtimes`" không có $(($thieu | ForEach-Object { "$_ 10.*" }) -join ' và ') (mã thoát $($ketQua.MaThoat)): $cach"
    }
}

function Get-DuongDanUngDung([string]$tenFile) {
    $ketQua = New-Object System.Collections.Generic.List[string]
    foreach ($cheDo in @([Microsoft.Win32.RegistryView]::Registry64, [Microsoft.Win32.RegistryView]::Registry32)) {
        $goc = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, $cheDo)
        try {
            $khoa = $goc.OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\' + $tenFile)
            if ($null -ne $khoa) {
                $giaTri = [string]$khoa.GetValue('')
                $khoa.Close()
                if ($giaTri) { $ketQua.Add($giaTri.Trim().Trim('"')) }
            }
        }
        finally {
            $goc.Close()
        }
    }
    return $ketQua.ToArray()
}

# Chrome, Edge đã cài trên kiosk (cài cho cả máy, hoặc Chrome cài riêng cho từng tài khoản), kèm phiên bản.
function Get-DanhSachTrinhDuyet {
    $thuMucChuongTrinh = @(@($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ })
    $thuMucNguoiDung = @()
    try {
        $thuMucNguoiDung = @(Get-CimInstance -ClassName Win32_UserProfile | Where-Object { -not $_.Special -and $_.LocalPath } | ForEach-Object { $_.LocalPath })
    }
    catch {
        $thuMucNguoiDung = @()
    }
    $chrome = @(Get-DuongDanUngDung 'chrome.exe')
    foreach ($goc in $thuMucChuongTrinh) { $chrome += Join-Path $goc 'Google\Chrome\Application\chrome.exe' }
    foreach ($goc in $thuMucNguoiDung) { $chrome += Join-Path $goc 'AppData\Local\Google\Chrome\Application\chrome.exe' }
    $edge = @(Get-DuongDanUngDung 'msedge.exe')
    foreach ($goc in $thuMucChuongTrinh) { $edge += Join-Path $goc 'Microsoft\Edge\Application\msedge.exe' }

    $daThay = @{}
    $ketQua = New-Object System.Collections.Generic.List[object]
    foreach ($muc in @(@{ Ten = 'Chrome'; DuongDan = $chrome }, @{ Ten = 'Edge'; DuongDan = $edge })) {
        foreach ($exe in $muc.DuongDan) {
            if (-not $exe -or $daThay.ContainsKey($exe)) { continue }
            $daThay[$exe] = $true
            try {
                if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { continue }
                $phienBan = [string](Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
            }
            catch {
                continue
            }
            $ketQua.Add([pscustomobject]@{ Ten = $muc.Ten; DuongDan = $exe; PhienBan = $phienBan })
        }
    }
    return $ketQua.ToArray()
}

function Assert-TrinhDuyet {
    $danhSach = @(Get-DanhSachTrinhDuyet)
    foreach ($t in $danhSach) { Write-Host "$($t.Ten) $($t.PhienBan): $($t.DuongDan)" }
    $ketLuan = Get-KetLuanTrinhDuyet $danhSach $PhienBanTrinhDuyetToiThieu
    if ($ketLuan.Loi) { throw $ketLuan.Loi }
    foreach ($canhBao in @($ketLuan.CanhBao)) { Write-CanhBao $canhBao }
}

function Write-CanhBaoThietBi([string]$dll) {
    try {
        $thietBi = @(Get-PnpDevice -PresentOnly -ErrorAction Stop)
        foreach ($canhBao in @(Get-CanhBaoMayDoc $thietBi)) { Write-CanhBao $canhBao }
    }
    catch {
        Write-CanhBao "Không kiểm tra được máy đọc trong danh sách thiết bị ($($_.Exception.Message))."
    }
    try {
        $chuKy = Get-AuthenticodeSignature -LiteralPath $dll
        if ([string]$chuKy.Status -ne 'Valid') {
            Write-CanhBao "Chữ ký số (Authenticode) của $dll không hợp lệ ($($chuKy.Status)): cài lại FDx SDK Pro từ bản SecuGen cấp; vẫn vậy thì báo lập trình viên."
        }
    }
    catch {
        Write-CanhBao "Không kiểm tra được chữ ký số của $dll ($($_.Exception.Message))."
    }
}

# Thư mục KioskFingerprintHelper\ của gói, phải có đủ file của chương trình. Trả đường dẫn đầy đủ (Assert-QuyenThuMucGoi kiểm cả các
# thư mục chứa nó tới gốc ổ đĩa).
function Get-ThuMucChuongTrinhTrongGoi([string]$goi) {
    $nguon = Join-Path $goi $TenThuMucChuongTrinh
    foreach ($ten in $FileChuongTrinh) {
        if (-not (Test-Path -LiteralPath (Join-Path $nguon $ten) -PathType Leaf)) {
            throw "Gói thiếu $TenThuMucChuongTrinh\$ten (thư mục gói: $goi). Chép cả thư mục $TenThuMucChuongTrinh\ của gói cạnh script, hoặc ghi đúng -ThuMucGoi."
        }
    }
    return (Resolve-Path -LiteralPath $nguon).ProviderPath
}

function Get-SoGoi([string]$thuMuc) {
    $file = Join-Path $thuMuc 'version.json'
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return $null }
    try {
        return [string]([System.IO.File]::ReadAllText($file) | ConvertFrom-Json).package
    }
    catch {
        return $null
    }
}

# Địa chỉ trang kiosk ghi trong appsettings.json đã cài (đã chuẩn hóa); không có hoặc sai thì $null.
function Get-DiaChiDaCai([string]$thuMucCai) {
    $file = Join-Path $thuMucCai 'appsettings.json'
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return $null }
    try {
        $cauHinh = [System.IO.File]::ReadAllText($file, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        return (ConvertTo-DiaChiKiosk ([string]$cauHinh.Helper.AllowedOrigin))
    }
    catch {
        return $null
    }
}

# robocopy: mã 0-7 là thành công, từ 8 trở lên là lỗi (in kèm các dòng lỗi robocopy báo). /MIR: thư mục cài giống hệt thư mục
# của gói (xóa file cũ thừa); không chép quyền (file mới theo quyền của thư mục cài).
function Copy-ChuongTrinh([string]$nguon, [string]$dich) {
    $ketQua = Invoke-LenhNgoai 'robocopy.exe' @($nguon, $dich, '/MIR', '/R:2', '/W:2', '/NFL', '/NDL', '/NJH', '/NJS', '/NP')
    if ($ketQua.MaThoat -ge 8) {
        $chiTiet = @($ketQua.Dong | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Select-Object -First 6) -join ' | '
        throw "Chép $nguon sang $dich lỗi (robocopy mã $($ketQua.MaThoat)): $chiTiet"
    }
}

function New-QuyTacTruyCap([string]$sid, [System.Security.AccessControl.FileSystemRights]$quyen) {
    $taiKhoan = New-Object System.Security.Principal.SecurityIdentifier $sid
    return (New-Object System.Security.AccessControl.FileSystemAccessRule($taiKhoan, $quyen, [System.Security.AccessControl.AccessControlType]::Allow))
}

# Ghi appsettings.json (UTF-8 không BOM) rồi khóa quyền: bỏ kế thừa; Administrators, SYSTEM toàn quyền; LOCAL SERVICE chỉ đọc.
function Set-CauHinhDiemChi([string]$thuMucCai, [string]$noiDung) {
    $file = Join-Path $thuMucCai 'appsettings.json'
    [System.IO.File]::WriteAllText($file, $noiDung, (New-Object System.Text.UTF8Encoding($false)))
    $acl = New-Object System.Security.AccessControl.FileSecurity
    $acl.SetAccessRuleProtection($true, $false)
    $acl.AddAccessRule((New-QuyTacTruyCap 'S-1-5-32-544' 'FullControl'))
    $acl.AddAccessRule((New-QuyTacTruyCap 'S-1-5-18' 'FullControl'))
    $acl.AddAccessRule((New-QuyTacTruyCap $SidLocalService 'Read'))
    Set-Acl -LiteralPath $file -AclObject $acl
    $sau = Get-Acl -LiteralPath $file
    $loi = @(Get-LoiQuyenCauHinh $sau.AreAccessRulesProtected @($sau.GetAccessRules($true, $true, [System.Security.Principal.SecurityIdentifier])))
    if ($loi.Count -gt 0) { throw "Không khóa được quyền của $($file): $($loi -join '; ')." }
}

# Tên tài khoản LOCAL SERVICE theo ngôn ngữ của Windows (New-ScheduledTaskPrincipal nhận tên tài khoản, không nhận SID).
function Get-TenLocalService {
    return (New-Object System.Security.Principal.SecurityIdentifier $SidLocalService).Translate([System.Security.Principal.NTAccount]).Value
}

# Tác vụ \BTH-DOP\DiemChi: LOCAL SERVICE (tài khoản dịch vụ, quyền thường); đang chạy thì bỏ qua lần mới; không giới hạn thời
# gian chạy; chạy cả khi dùng pin; chạy bù khi lỡ lịch. Hai lịch, mỗi lịch lặp lại mỗi phút không hạn (chương trình thoát vì lỗi
# thì chạy lại trong vòng 1 phút): khi khởi động máy, và từ lúc cài (lịch khởi động máy chỉ bắt đầu lặp từ lần khởi động sau).
function Register-TacVuDiemChi([string]$thuMucCai, [string]$dotnet) {
    $dll = Join-Path $thuMucCai $TenDll
    $hanhDong = New-ScheduledTaskAction -Execute $dotnet -Argument ('"' + $dll + '"') -WorkingDirectory $thuMucCai -ErrorAction Stop
    # Không ghi -RepetitionDuration: Windows 10, 11 hiểu là lặp không hạn.
    $tuLucCai = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 1) -ErrorAction Stop
    $khoiDong = New-ScheduledTaskTrigger -AtStartup -ErrorAction Stop
    $khoiDong.Repetition = $tuLucCai.Repetition
    $taiKhoan = Get-TenLocalService
    $chuThe = New-ScheduledTaskPrincipal -UserId $taiKhoan -LogonType ServiceAccount -RunLevel Limited -ErrorAction Stop
    $caiDat = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Seconds 0) `
        -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ErrorAction Stop
    $moTa = 'BTH-DOP: chương trình điểm chỉ trên kiosk (quyết định 130), nghe tại http://127.0.0.1:18130. Cài bằng cai-dat-diem-chi.ps1.'
    if ($MayNhanVien) {
        $moTa = 'BTH-DOP: chương trình điểm chỉ trên máy nhân viên (quyết định 132), nghe tại http://127.0.0.1:18130. Cài bằng cai-dat-diem-chi.ps1 -MayNhanVien.'
    }
    $tacVu = New-ScheduledTask -Action $hanhDong -Trigger @($khoiDong, $tuLucCai) -Principal $chuThe -Settings $caiDat `
        -Description $moTa -ErrorAction Stop
    Register-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -InputObject $tacVu -Force -ErrorAction Stop | Out-Null

    $daDangKy = Get-TacVuDiemChi
    if ($null -eq $daDangKy) {
        throw "Đã đăng ký mà không thấy tác vụ $ThuMucTacVu$($TenTacVu): chạy lại script; vẫn vậy thì mở Task Scheduler xem tác vụ, báo lập trình viên."
    }
    $khongLap = @(@($daDangKy.Triggers) | Where-Object { [string]$_.Repetition.Interval -ne 'PT1M' -or [string]$_.Repetition.Duration })
    if (@($daDangKy.Triggers).Count -ne 2 -or $khongLap.Count -gt 0) {
        Write-CanhBao "Tác vụ $ThuMucTacVu$TenTacVu không có đủ hai lịch lặp lại mỗi phút không hạn: chương trình dừng thì có thể không tự chạy lại. Mở Task Scheduler xem tác vụ, báo lập trình viên."
    }
}

function Open-KhoaMay64 {
    return [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64)
}

# Giá trị chuỗi bằng địa chỉ trang kiosk (không phân biệt hoa thường: trình duyệt so scheme và tên máy chủ không phân biệt).
function Test-GiaTriLaDiaChi($khoa, [string]$ten, [string]$diaChi) {
    $giaTri = $khoa.GetValue($ten)
    return ($giaTri -is [string] -and [string]::Equals($giaTri, $diaChi, [System.StringComparison]::OrdinalIgnoreCase))
}

function Write-CanhBaoChoTrong([string]$trinhDuyet, [string[]]$tenGiaTri) {
    $boQua = @(Get-SoBiBoQua $tenGiaTri)
    if ($boQua.Count -gt 0) {
        Write-CanhBao "LoopbackNetworkAllowedForUrls của $trinhDuyet có giá trị $($boQua -join ', ') đứng sau chỗ trống số $(Get-SoGiaTriTiepTheo $tenGiaTri): trình duyệt chỉ đọc liền từ 1 nên bỏ qua các giá trị này. Đổi tên cho liền số (regedit) nếu còn dùng."
    }
}

# Thêm đúng địa chỉ trang kiosk vào LoopbackNetworkAllowedForUrls của Chrome và Edge nếu chưa có; không đổi giá trị nào khác.
function Add-ChinhSachTrinhDuyet([string]$diaChi) {
    $goc = Open-KhoaMay64
    try {
        foreach ($trinhDuyet in @($KhoaChinhSach.Keys)) {
            $duongDan = $KhoaChinhSach[$trinhDuyet]
            $khoa = $goc.CreateSubKey($duongDan)
            try {
                $tenGiaTri = @($khoa.GetValueNames())
                $daCo = @($tenGiaTri | Where-Object { Test-GiaTriLaDiaChi $khoa $_ $diaChi })
                if ($daCo.Count -gt 0) {
                    Write-Host "$($trinhDuyet): HKLM\$duongDan đã có $diaChi (giá trị $($daCo -join ', '))."
                }
                else {
                    $so = Get-SoGiaTriTiepTheo $tenGiaTri
                    $khoa.SetValue([string]$so, $diaChi, [Microsoft.Win32.RegistryValueKind]::String)
                    Write-Host "$($trinhDuyet): đã thêm giá trị $so = $diaChi vào HKLM\$duongDan."
                    $tenGiaTri += [string]$so
                }
                Write-CanhBaoChoTrong $trinhDuyet $tenGiaTri
            }
            finally {
                $khoa.Close()
            }
        }
    }
    finally {
        $goc.Close()
    }
}

# Xóa khỏi LoopbackNetworkAllowedForUrls của Chrome và Edge chỉ các giá trị bằng địa chỉ trang kiosk.
function Remove-ChinhSachTrinhDuyet([string]$diaChi) {
    $goc = Open-KhoaMay64
    try {
        foreach ($trinhDuyet in @($KhoaChinhSach.Keys)) {
            $duongDan = $KhoaChinhSach[$trinhDuyet]
            $khoa = $goc.OpenSubKey($duongDan, $true)
            if ($null -eq $khoa) {
                Write-Host "$($trinhDuyet): không có HKLM\$duongDan."
                continue
            }
            try {
                $xoa = @(@($khoa.GetValueNames()) | Where-Object { Test-GiaTriLaDiaChi $khoa $_ $diaChi })
                foreach ($ten in $xoa) { $khoa.DeleteValue($ten, $false) }
                if ($xoa.Count -gt 0) { Write-Host "$($trinhDuyet): đã xóa giá trị $($xoa -join ', ') ($diaChi) khỏi HKLM\$duongDan." }
                else { Write-Host "$($trinhDuyet): HKLM\$duongDan không có $diaChi." }
                Write-CanhBaoChoTrong $trinhDuyet @($khoa.GetValueNames())
            }
            finally {
                $khoa.Close()
            }
        }
    }
    finally {
        $goc.Close()
    }
}

function Get-NoiDungPhanHoi($noiDung) {
    if ($noiDung -is [byte[]]) { return [System.Text.Encoding]::UTF8.GetString($noiDung) }
    return [string]$noiDung
}

# Hỏi GET /v1/status như trang kiosk (header Origin là địa chỉ trang kiosk), không qua proxy. Chưa kết nối được thì $null.
function Invoke-HoiTrangThai([string]$diaChi) {
    $ProgressPreference = 'SilentlyContinue'
    $phien = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    $phien.Proxy = New-Object System.Net.WebProxy
    try {
        $phanHoi = Invoke-WebRequest -Uri ($DiaChiDiemChi + '/v1/status') -UseBasicParsing -Headers @{ Origin = $diaChi } -WebSession $phien -TimeoutSec 10
        return [pscustomobject]@{ MaHttp = [int]$phanHoi.StatusCode; NoiDung = (Get-NoiDungPhanHoi $phanHoi.Content) }
    }
    catch {
        $traLoi = $_.Exception.Response
        if ($null -ne $traLoi -and $null -ne $traLoi.StatusCode) {
            return [pscustomobject]@{ MaHttp = [int]$traLoi.StatusCode; NoiDung = [string]$_.ErrorDetails.Message }
        }
        return $null
    }
}

# Hỏi trạng thái tới khi có trả lời (máy đọc bận thì hỏi lại), tối đa khoảng 15 giây, rồi in kết quả.
function Show-TrangThaiDiemChi([string]$diaChi) {
    $dongHo = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $ketQua = Invoke-HoiTrangThai $diaChi
        $moTa = $null
        if ($null -ne $ketQua) { $moTa = Get-MoTaTrangThai $ketQua.MaHttp $ketQua.NoiDung }
        if (($null -ne $moTa -and -not $moTa.Ban) -or $dongHo.Elapsed.TotalSeconds -ge 15) { break }
        Start-Sleep -Seconds 1
    }
    if ($null -eq $moTa) {
        Write-Host "Kiểm tra chương trình điểm chỉ: không kết nối được tại $DiaChiDiemChi sau 15 giây." -ForegroundColor Red
        $thongTin = Get-ScheduledTaskInfo -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction SilentlyContinue
        if ($null -ne $thongTin) {
            Write-Host "Tác vụ $ThuMucTacVu$($TenTacVu): LastTaskResult $(Get-MoTaMaThoat $thongTin.LastTaskResult)." -ForegroundColor Red
        }
        Write-Host 'Xem nhật ký: Event Viewer → Windows Logs → Application, nguồn .NET Runtime, mã sự kiện 1000, lời nhắn bắt đầu bằng "BTH-DOP DiemChi:" (docs/trien-khai.md, mục 11).' -ForegroundColor Yellow
        return
    }
    if ($moTa.SanSang) { Write-Host "Kiểm tra chương trình điểm chỉ: $($moTa.Cau)" -ForegroundColor Green }
    else { Write-Host "Kiểm tra chương trình điểm chỉ: $($moTa.Cau)" -ForegroundColor Yellow }
}

# Windows PowerShell 5.1 có thể chưa bật TLS 1.2 cho Invoke-WebRequest: thêm TLS 1.2 (giữ cài đặt của hệ thống nếu đang theo hệ thống).
function Enable-Tls12 {
    $hienTai = [System.Net.ServicePointManager]::SecurityProtocol
    if ([int]$hienTai -ne 0) {
        [System.Net.ServicePointManager]::SecurityProtocol = $hienTai -bor [System.Net.SecurityProtocolType]::Tls12
    }
}

function Show-CspTrangKiosk([string]$diaChi) {
    $ProgressPreference = 'SilentlyContinue'
    $trang = $diaChi + '/kiosk'
    try {
        Enable-Tls12
        $phanHoi = Invoke-WebRequest -Uri $trang -UseBasicParsing -TimeoutSec 15
    }
    catch {
        Write-CanhBao "Không mở được $trang từ $(Get-TenMay) ($($_.Exception.Message)): chưa kiểm tra được CSP. Kiểm tra lại theo docs/trien-khai.md, mục 5.56."
        return
    }
    $csp = @(@($phanHoi.Headers.Keys) | Where-Object { [string]$_ -eq 'Content-Security-Policy' } | ForEach-Object { @($phanHoi.Headers[$_]) -join ',' }) -join ','
    switch (Test-CspChoPhep $csp) {
        'cho-phep' {
            Write-Host "CSP của $trang có $DiaChiDiemChi trong connect-src." -ForegroundColor Green
        }
        'khong-co' {
            Write-CanhBao "$trang không gửi header Content-Security-Policy: kiểm tra web.config của site ConsentWeb trên máy chủ (docs/trien-khai.md, mục 5.56)."
        }
        default {
            $noiKy = 'kiosk'
            if ($MayNhanVien) { $noiKy = 'màn hình ký' }
            Write-Host "CSP của $trang chưa có $DiaChiDiemChi trong connect-src: web.config của site ConsentWeb trên máy chủ cần sửa một lần theo docs/trien-khai.md, mục 5.56 (chưa sửa thì $noiKy không có nút điểm chỉ, người bệnh ký tay như cũ)." -ForegroundColor Yellow
        }
    }
}

function Invoke-CaiDat {
    if ($MayNhanVien) {
        Write-Host 'Cài trên máy nhân viên (-MayNhanVien): trong các câu báo bên dưới, "kiosk" là máy này, "trang kiosk" là trang phiếu mà trình duyệt của máy này mở, -DiaChiKiosk là -DiaChiTrang.'
    }
    $diaChi = ConvertTo-DiaChiKiosk $DiaChiKiosk
    if (-not $ThuMucSecuGen) {
        throw "Thiếu -ThuMucSecuGen: thư mục chứa sgfplib.dll bản x64 của FDx SDK Pro trên kiosk, ví dụ -ThuMucSecuGen '$env:ProgramFiles\SecuGen\SDK'."
    }

    Write-Buoc "1. Kiểm tra $(Get-TenMay) (sai một điều thì dừng, chưa đổi gì)"
    $may = Get-ThongTinHeDieuHanh
    $loi = @(Get-LoiHeDieuHanh $may)
    if ($loi.Count -gt 0) { throw ($loi -join ' ') }
    foreach ($canhBao in @(Get-CanhBaoHeDieuHanh $may)) { Write-CanhBao $canhBao }
    if (-not (Test-QuanTri)) { throw 'Mở Windows PowerShell bằng "Run as administrator" rồi chạy lại.' }
    $dotnet = Get-DuongDanDotnet
    Assert-DotnetRuntime $dotnet
    $thuVien = Get-ThuVienSecuGen $ThuMucSecuGen
    Assert-QuyenThuVien $thuVien
    $nguon = Get-ThuMucChuongTrinhTrongGoi $ThuMucGoi
    Assert-QuyenThuMucGoi $nguon
    $noiDung = New-NoiDungCauHinh ([System.IO.File]::ReadAllText((Join-Path $nguon 'appsettings.json'), [System.Text.Encoding]::UTF8)) $diaChi $thuVien
    Assert-TrinhDuyet
    Write-CanhBaoThietBi $thuVien

    $thuMucCai = Get-ThuMucCai
    $diaChiCu = Get-DiaChiDaCai $thuMucCai
    $goiMoi = Get-SoGoi $nguon
    $goiCu = Get-SoGoi $thuMucCai
    Write-Host ''
    Write-Host "Máy             : $env:COMPUTERNAME"
    if ($MayNhanVien) { Write-Host "Trang phiếu     : $diaChi" } else { Write-Host "Trang kiosk     : $diaChi" }
    Write-Host "Thư viện SecuGen: $thuVien"
    Write-Host "Gói             : $nguon$(if ($goiMoi) { " (gói $goiMoi)" })"
    Write-Host "Thư mục cài     : $thuMucCai$(if ($goiCu) { " (đang cài gói $goiCu)" })"
    Write-Host "Tác vụ          : $ThuMucTacVu$TenTacVu (LOCAL SERVICE)"

    Write-Buoc '2. Dừng chương trình điểm chỉ đang chạy, kiểm tra cổng 18130'
    $tacVuDangBat = Test-TacVuDangBat
    try {
        Stop-TacVuDiemChi
        Stop-TienTrinhDiemChi
        Assert-CongTrong
    }
    catch {
        if ($tacVuDangBat) { Restore-TacVuDiemChi }
        throw
    }

    $script:DaThayDoi = $true
    Write-Buoc "3. Chép chương trình vào $thuMucCai, kiểm tra quyền thư mục cài"
    Copy-ChuongTrinh $nguon $thuMucCai
    Assert-QuyenThuMucCai $thuMucCai

    Write-Buoc '4. Ghi appsettings.json, khóa quyền file'
    Set-CauHinhDiemChi $thuMucCai $noiDung

    Write-Buoc "5. Đăng ký tác vụ $ThuMucTacVu$TenTacVu"
    Register-TacVuDiemChi $thuMucCai $dotnet

    Write-Buoc '6. Chính sách trình duyệt LoopbackNetworkAllowedForUrls (Chrome, Edge)'
    Add-ChinhSachTrinhDuyet $diaChi
    if ($diaChiCu -and $diaChiCu -ne $diaChi) {
        Write-Host "Lưu ý: địa chỉ cài trước đây $diaChiCu vẫn còn trong LoopbackNetworkAllowedForUrls (script không xóa giá trị khác). Không dùng nữa thì xóa giá trị đó bằng regedit." -ForegroundColor Yellow
    }

    Write-Buoc '7. Chạy chương trình điểm chỉ và kiểm tra'
    Start-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -ErrorAction Stop
    Show-TrangThaiDiemChi $diaChi
    Show-CspTrangKiosk $diaChi

    Write-Host ''
    Write-Host "Đã cài chương trình điểm chỉ cho trang $diaChi." -ForegroundColor Green
    if ($MayNhanVien) { Write-Host 'Việc còn lại trên máy này:' } else { Write-Host 'Việc còn lại trên kiosk:' }
    Write-Host '  1. Khởi động lại Chrome, Edge (hoặc mở chrome://policy, edge://policy → Reload policies): LoopbackNetworkAllowedForUrls có địa chỉ trên, trạng thái OK.'
    if ($MayNhanVien) {
        Write-Host '  2. Mở trang phiếu bằng Chrome hoặc Edge, đăng nhập, mở một phiếu đang chờ người bệnh ký → "Ký trên điện thoại" → trong hộp "Chuyển sang chế độ ký", dòng "Máy đọc vân tay" → "Kiểm tra": phải báo "Sẵn sàng (…)". Không có dòng "Máy đọc vân tay" là máy chủ chưa bật điểm chỉ ở chế độ ký (SigningMode__Fingerprint__Enabled=true, docs/trien-khai.md mục 5.57) hoặc trang chưa tải lại.'
        Write-Host '  3. Máy thuộc miền (domain) mà Group Policy đã đặt chính sách LoopbackNetworkAllowedForUrls của Chrome, Edge: giá trị script vừa ghi sẽ bị xóa ở lần làm mới chính sách, CNTT thêm địa chỉ trên vào chính sách đó trong GPO.'
        return
    }
    Write-Host '  2. Mở trang kiosk → giữ biểu tượng bệnh viện 3 giây → "Dành cho nhân viên" → "Máy đọc vân tay" → "Kiểm tra": phải báo "Sẵn sàng (…)". Không có mục "Máy đọc vân tay" là máy chủ chưa bật điểm chỉ (Kiosk__Fingerprint__Enabled=true, docs/trien-khai.md mục 5.56) hoặc kiosk chưa tải lại trang.'
}

function Invoke-GoCaiDat {
    Write-Buoc "Gỡ chương trình điểm chỉ trên $(Get-TenMay)"
    if (-not (Test-QuanTri)) { throw 'Mở Windows PowerShell bằng "Run as administrator" rồi chạy lại.' }
    if (-not [Environment]::Is64BitProcess) {
        throw 'Đang chạy Windows PowerShell (x86): mở "Windows PowerShell" bản 64-bit (không phải bản x86) bằng "Run as administrator" rồi chạy lại.'
    }
    $thuMucCai = Get-ThuMucCai
    if ($DiaChiKiosk) { $diaChi = ConvertTo-DiaChiKiosk $DiaChiKiosk }
    else { $diaChi = Get-DiaChiDaCai $thuMucCai }

    $script:DaThayDoi = $true
    Write-Buoc "1. Dừng và xóa tác vụ $ThuMucTacVu$TenTacVu"
    if ($null -ne (Get-TacVuDiemChi)) {
        Stop-TacVuDiemChi
        Unregister-ScheduledTask -TaskPath $ThuMucTacVu -TaskName $TenTacVu -Confirm:$false -ErrorAction Stop
        Write-Host "Đã xóa tác vụ $ThuMucTacVu$TenTacVu."
    }
    else {
        Write-Host "Không có tác vụ $ThuMucTacVu$TenTacVu."
    }

    Write-Buoc '2. Dừng chương trình điểm chỉ'
    Stop-TienTrinhDiemChi

    Write-Buoc '3. Gỡ địa chỉ trang kiosk khỏi LoopbackNetworkAllowedForUrls (Chrome, Edge)'
    if ($diaChi) {
        Remove-ChinhSachTrinhDuyet $diaChi
    }
    else {
        Write-CanhBao "Không biết địa chỉ trang kiosk (không có -DiaChiKiosk, không đọc được $thuMucCai\appsettings.json): chưa gỡ chính sách trình duyệt. Chạy lại với -GoCaiDat -DiaChiKiosk <địa chỉ trang kiosk>."
    }

    Write-Buoc "4. Xóa $thuMucCai"
    if (Test-Path -LiteralPath $thuMucCai) {
        Remove-Item -LiteralPath $thuMucCai -Recurse -Force
        Write-Host "Đã xóa $thuMucCai."
    }
    else {
        Write-Host "Không có $thuMucCai."
    }

    Write-Host ''
    $may = 'kiosk'
    if ($MayNhanVien) { $may = 'máy này' }
    Write-Host "Đã gỡ chương trình điểm chỉ: $may chỉ ký tay. Không gỡ .NET, driver hay SDK của SecuGen. Khởi động lại Chrome, Edge để trình duyệt đọc lại chính sách." -ForegroundColor Green
}

# Chạy khi gọi script; khi nạp bằng dot-source (kiểm thử các hàm) thì không chạy.
if ($MyInvocation.InvocationName -ne '.') {
    try {
        if ($GoCaiDat) { Invoke-GoCaiDat } else { Invoke-CaiDat }
    }
    catch {
        Write-Host ''
        Write-Host "Lỗi: $($_.Exception.Message)" -ForegroundColor Red
        if ($script:DaThayDoi) {
            Write-Host 'Script dừng giữa chừng: sửa lỗi trên rồi chạy lại script (chạy lại nhiều lần được).' -ForegroundColor Yellow
        }
        else {
            Write-Host "Chưa thay đổi gì trên $(Get-TenMay)." -ForegroundColor Yellow
        }
        exit 1
    }
    exit 0
}
