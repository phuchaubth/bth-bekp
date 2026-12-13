<#
.SYNOPSIS
  Dựng máy chủ ứng dụng Prod (chạy thật) mới trên Windows Server + IIS cho phần mềm BTH-DOP: IIS, ARR, thư mục,
  Application Pool, site, biến môi trường; tùy chọn cài luôn gói đầu tiên và bật thông báo đẩy (quyết định 99).

.DESCRIPTION
  Dùng khi chuyển Prod sang máy chủ mới (mô hình 1 máy ứng dụng + 1 máy SQL Server). Chạy lại nhiều lần được: phần nào đã có thì
  giữ nguyên, không tạo khóa mới đè khóa cũ. Script làm theo thứ tự:
    1. Kiểm tra tham số, quyền quản trị; bật các thành phần IIS (Install-WindowsFeature, không tải gì từ Internet).
    2. Kiểm tra phần phải cài tay trước: ASP.NET Core Hosting Bundle 10, URL Rewrite 2.1, ARR 3.0. Thiếu thì dừng, chỉ cách cài.
    3. Cấu hình ARR cấp máy chủ: bật proxy, giữ Host gốc, cho phép biến HTTP_X_FORWARDED_PROTO.
    4. Tạo thư mục ứng dụng, sao lưu, thư mục PDF; cấp quyền cho tài khoản của Application Pool.
    5. Tạo Application Pool ConsentApi, ConsentWeb (No Managed Code, AlwaysRunning, không tự tắt, không tự khởi động lại định kỳ),
       site ConsentApi (http 127.0.0.1:5080) và ConsentWeb (https 443, tên miền, SNI, chứng chỉ tìm theo tên miền).
    6. Biến môi trường của Application Pool ConsentApi:
       - Khóa Jwt__SigningKey, DataProtection__FieldEncryptionKey, DataProtection__BlindIndexKey: đã có thì giữ; chưa có thì tạo
         mới (bộ sinh số ngẫu nhiên an toàn), hiện MỘT lần để cất vào kho mật khẩu; dựng lại máy sau sự cố thì dùng -NhapKhoaCo
         để gõ khóa cũ (khóa mới không đọc được dữ liệu cũ).
       - Chuỗi kết nối: hỏi mật khẩu tài khoản SQL của ứng dụng (không hiện, không ghi ra file), thử kết nối rồi mới lưu.
       - Cài mới: hỏi mật khẩu khởi tạo của tài khoản admin (kiểm tra đúng chính sách mật khẩu của phần mềm).
       - Các biến không bí mật (môi trường Production, tên miền, thư mục PDF, Seed...).
    7. Tùy chọn -NhatKyUat: chép dòng "cài UAT thành công" của gói từ nhật ký máy chủ UAT sang nhật ký máy này (UAT, Prod khác
       máy), để cap-nhat-moi-truong.ps1 vẫn kiểm tra được gói đã qua UAT. Nhật ký UAT được đọc và kiểm tra trước khi đổi gì trên
       máy: không đọc được hoặc không có dòng cài UAT thành công của gói thì dừng ngay.
    8. Tùy chọn -Goi, -Sha256: gọi cap-nhat-moi-truong.ps1 -MoiTruong Prod cài gói (cùng thư mục với script này).
    9. Tùy chọn -EmailLienHe: tạo cặp khóa thông báo đẩy bằng Consent.Api.dll (khi đã cài gói), đặt biến, khởi động lại API.
   10. In các việc còn làm tay (DNS, tường lửa, đăng nhập lần đầu, xóa mật khẩu khởi tạo).
  Tên miền là tham số, không ghi sẵn trong script. Script không ghi bí mật ra file hay nhật ký.
  Chạy trong Windows PowerShell mở bằng "Run as Administrator". Hướng dẫn: docs/trien-khai.md, mục 5.47.

.EXAMPLE
  .\dung-may-chu-prod.ps1 -TenMien phanmem.benhvien.example -MayChuSql 'tcp:SQL01,1433' -ThuMucPdf D:\ConsentDocuments

.EXAMPLE
  .\dung-may-chu-prod.ps1 -TenMien phanmem.benhvien.example -MayChuSql 'tcp:SQL01,1433' -ThuMucPdf D:\ConsentDocuments `
    -NhatKyUat \\MAY-UAT\C$\Apps\lich-su-cai-dat.csv -Goi C:\Setup\goi-trien-khai-iis-1a2b3c4.zip -Sha256 <64 ký tự> `
    -EmailLienHe cntt@benhvien.example

.EXAMPLE
  .\dung-may-chu-prod.ps1 -XoaMatKhauKhoiTao
  Sau khi đăng nhập admin lần đầu và đổi mật khẩu: xóa biến Seed__AdminPassword, khởi động lại API.
#>
[CmdletBinding(DefaultParameterSetName = 'Dung')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Dung')][string]$TenMien,
    # Máy chủ SQL Server, ví dụ tcp:SQL01,1433 (tên máy hoặc bản ghi DNS, không cần IP).
    [Parameter(Mandatory = $true, ParameterSetName = 'Dung')][string]$MayChuSql,
    [Parameter(ParameterSetName = 'Dung')][string]$Csdl = 'ConsentManagement',
    [Parameter(ParameterSetName = 'Dung')][string]$TaiKhoanSql = 'consent_app',
    [Parameter(ParameterSetName = 'Dung')][string]$ThuMucPdf = 'D:\ConsentDocuments',
    # SQL Server có chứng chỉ do CA tin cậy cấp: kiểm tra chứng chỉ (TrustServerCertificate=False).
    [Parameter(ParameterSetName = 'Dung')][switch]$ChungChiSqlHopLe,
    # Đã có chuỗi kết nối mà muốn đặt lại (đổi máy chủ SQL, đổi mật khẩu).
    [Parameter(ParameterSetName = 'Dung')][switch]$DatLaiKetNoi,
    # Dựng lại máy sau sự cố: gõ khóa đang dùng (lấy từ kho mật khẩu) thay vì tạo khóa mới.
    [Parameter(ParameterSetName = 'Dung')][switch]$NhapKhoaCo,
    [Parameter(ParameterSetName = 'Dung')][string]$NhatKyUat,
    [Parameter(ParameterSetName = 'Dung')][string]$Goi,
    [Parameter(ParameterSetName = 'Dung')][string]$Sha256,
    [Parameter(ParameterSetName = 'Dung')][string]$EmailLienHe,
    [Parameter(Mandatory = $true, ParameterSetName = 'XoaMatKhau')][switch]$XoaMatKhauKhoiTao,
    [string]$ThuMucGoc = 'C:\Apps',
    [Parameter(ParameterSetName = 'Dung')][string]$ThuMucSaoLuu = 'C:\Backup\Consent',
    [Parameter(ParameterSetName = 'Dung')][string]$ThuMucGiaiNen = 'C:\Setup'
)

$ErrorActionPreference = 'Stop'

# Cùng tên, cổng với môi trường Prod trong cap-nhat-moi-truong.ps1.
$PoolApi = 'ConsentApi'
$PoolWeb = 'ConsentWeb'
$CongApi = 5080
$TenKhoa = [ordered]@{
    'Jwt__SigningKey'                    = 48
    'DataProtection__FieldEncryptionKey' = 32
    'DataProtection__BlindIndexKey'      = 32
}
$ThanhPhanIis = @('Web-Server', 'Web-WebServer', 'Web-Static-Content', 'Web-Default-Doc', 'Web-Http-Errors', 'Web-Http-Logging',
    'Web-Request-Monitor', 'Web-Filtering', 'Web-Stat-Compression', 'Web-WebSockets', 'Web-Mgmt-Console', 'Web-Scripting-Tools')

function Write-Buoc([string]$noiDung) {
    Write-Host ''
    Write-Host "== $noiDung" -ForegroundColor Cyan
}

function Test-QuanTri {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Tên miền đầy đủ, chữ thường, không có https:// hay đường dẫn.
function Test-TenMienHopLe([string]$tenMien) {
    if ([string]::IsNullOrWhiteSpace($tenMien) -or $tenMien.Length -gt 253) { return $false }
    return $tenMien -cmatch '^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$'
}

# Chứng chỉ dùng được cho tên miền: trùng tên, hoặc chứng chỉ wildcard *.<phần còn lại> (chỉ thay đúng một nhãn đầu).
function Test-ChungChiKhop([string[]]$tenTrongChungChi, [string]$tenMien) {
    $ten = $tenMien.ToLowerInvariant()
    $cha = $ten.Substring($ten.IndexOf('.') + 1)
    foreach ($t in $tenTrongChungChi) {
        if ([string]::IsNullOrWhiteSpace($t)) { continue }
        $t = $t.Trim().ToLowerInvariant()
        if ($t -eq $ten) { return $true }
        if ($t.StartsWith('*.') -and $t.Substring(2) -eq $cha -and $cha.Contains('.')) { return $true }
    }
    return $false
}

# Khóa ngẫu nhiên base64 từ bộ sinh số ngẫu nhiên an toàn (không dùng Get-Random).
function New-KhoaNgauNhien([int]$soByte) {
    $b = New-Object byte[] $soByte
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($b) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($b)
}

# Khóa gõ tay (-NhapKhoaCo) phải là base64 đủ độ dài như khóa tạo mới; trả câu báo lỗi, $null khi đạt.
function Get-LoiKhoa([string]$ten, [string]$giaTri, [int]$soByte) {
    if ([string]::IsNullOrWhiteSpace($giaTri)) { return "$ten trống." }
    try { $byte = [Convert]::FromBase64String($giaTri.Trim()) } catch { return "$ten không phải chuỗi base64." }
    if ($ten -eq 'Jwt__SigningKey') {
        if ($giaTri.Trim().Length -lt 32) { return "$ten phải dài ít nhất 32 ký tự." }
        return $null
    }
    if ($byte.Length -ne $soByte) { return "$ten phải là $soByte byte (base64 $([Math]::Ceiling($soByte / 3) * 4) ký tự)." }
    return $null
}

# Trạng thái ba khóa trong biến của Application Pool: 'Du' (đủ cả ba), 'Chua' (chưa có khóa nào), 'MotPhan'.
function Get-TrangThaiKhoa([hashtable]$bien) {
    $co = 0
    foreach ($ten in $TenKhoa.Keys) {
        if ($null -ne $bien -and -not [string]::IsNullOrWhiteSpace([string]$bien[$ten])) { $co++ }
    }
    if ($co -eq $TenKhoa.Count) { return 'Du' }
    if ($co -eq 0) { return 'Chua' }
    return 'MotPhan'
}

# Chuỗi kết nối của ứng dụng; dựng bằng DbConnectionStringBuilder nên mật khẩu có ; ' " vẫn đúng.
function New-ChuoiKetNoi([string]$mayChu, [string]$csdl, [string]$taiKhoan, [string]$matKhau, [bool]$kiemTraChungChi) {
    $builder = New-Object System.Data.Common.DbConnectionStringBuilder
    $builder['Server'] = $mayChu
    $builder['Database'] = $csdl
    $builder['User Id'] = $taiKhoan
    $builder['Password'] = $matKhau
    $builder['Encrypt'] = 'True'
    $builder['TrustServerCertificate'] = $(if ($kiemTraChungChi) { 'False' } else { 'True' })
    return $builder.ConnectionString
}

# Cùng chính sách mật khẩu của phần mềm (PasswordPolicy): API không khởi động nếu mật khẩu admin khởi tạo yếu.
function Get-LoiMatKhauAdmin([string]$matKhau, [string]$tenDangNhap = 'admin') {
    $loi = New-Object System.Collections.Generic.List[string]
    if ([string]::IsNullOrEmpty($matKhau)) { $loi.Add('Mật khẩu không được để trống.'); return , $loi.ToArray() }
    if ($matKhau.Length -lt 10) { $loi.Add('Mật khẩu phải có ít nhất 10 ký tự.') }
    if ($matKhau.Length -gt 128) { $loi.Add('Mật khẩu không được dài quá 128 ký tự.') }
    if (-not ($matKhau.ToCharArray() | Where-Object { [char]::IsLower($_) })) { $loi.Add('Mật khẩu phải có ít nhất một chữ thường.') }
    if (-not ($matKhau.ToCharArray() | Where-Object { [char]::IsUpper($_) })) { $loi.Add('Mật khẩu phải có ít nhất một chữ hoa.') }
    if (-not ($matKhau.ToCharArray() | Where-Object { [char]::IsDigit($_) })) { $loi.Add('Mật khẩu phải có ít nhất một chữ số.') }
    if (-not ($matKhau.ToCharArray() | Where-Object { -not [char]::IsLetterOrDigit($_) })) { $loi.Add('Mật khẩu phải có ít nhất một ký tự đặc biệt.') }
    if ($matKhau.IndexOf($tenDangNhap, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $loi.Add('Mật khẩu không được chứa tên đăng nhập.') }
    return , $loi.ToArray()
}

# Biến không bí mật của Application Pool API Prod.
function Get-BienCoDinh([string]$tenMien, [string]$thuMucPdf) {
    return [ordered]@{
        'ASPNETCORE_ENVIRONMENT'        = 'Production'
        'Storage__DocumentsPath'        = $thuMucPdf
        'AllowedHosts'                  = "$tenMien;localhost;127.0.0.1"
        'ReverseProxy__TrustAllProxies' = 'true'
        'Seed__Enabled'                 = 'true'
        'Seed__DemoData'                = 'false'
    }
}

# Đọc nhật ký cài đặt của máy UAT (quyết định 120). Đọc thẳng để báo đúng lý do của Windows: trong Windows PowerShell 5.1,
# Test-Path trả $false cả khi sai tên máy, không có quyền hay chưa đăng nhập vào máy UAT. Giống cap-nhat-moi-truong.ps1.
function Read-NhatKyUat([string]$duongDan) {
    try {
        return @(Import-Csv -LiteralPath $duongDan -Encoding UTF8 -ErrorAction Stop)
    }
    catch {
        throw "Không mở được nhật ký UAT $($duongDan): $($_.Exception.Message) Kiểm tra tên máy UAT và quyền đọc file; hoặc chép file đó sang máy này rồi ghi đường dẫn bản chép."
    }
}

# Dòng nhật ký UAT cần chép sang nhật ký Prod: dòng UAT cài thành công đúng mã SHA256, khi nhật ký Prod chưa có dòng đó.
function Get-DongUatCanChep($dongUat, $dongProd, [string]$sha) {
    $daCo = @($dongProd | Where-Object { $_.MoiTruong -eq 'UAT' -and $_.Sha256 -eq $sha -and $_.KetQua -eq 'ThanhCong' })
    if ($daCo.Count -gt 0) { return $null }
    $khop = @($dongUat | Where-Object { $_.MoiTruong -eq 'UAT' -and $_.Sha256 -eq $sha -and $_.KetQua -eq 'ThanhCong' })
    if ($khop.Count -eq 0) { return $null }
    $dong = $khop[$khop.Count - 1]
    return [pscustomobject]@{
        ThoiGian  = $dong.ThoiGian
        MoiTruong = 'UAT'
        Sha256    = $sha
        MaCommit  = $dong.MaCommit
        NguoiCai  = $dong.NguoiCai
        KetQua    = 'ThanhCong'
        GhiChu    = (@($dong.GhiChu, 'Chep tu nhat ky may chu UAT') | Where-Object { $_ }) -join '; '
    }
}

function Get-MaSha256([string]$ma) {
    $chuan = ($ma -replace '\s', '').ToUpperInvariant()
    if ($chuan -notmatch '^[0-9A-F]{64}$') {
        throw 'Mã SHA256 phải gồm đúng 64 ký tự 0-9, A-F (chép từ dòng "SHA256 digest of uploaded artifact zip is ..." trên GitHub Actions).'
    }
    return $chuan
}

function Read-BiMat([string]$nhan) {
    $an = Read-Host $nhan -AsSecureString
    return (New-Object System.Net.NetworkCredential('', $an)).Password
}

# Biến môi trường của một Application Pool, $null nếu chưa có pool đó (cùng cách đọc với cap-nhat-moi-truong.ps1).
function Get-BienPool([string]$pool) {
    Add-Type -Path (Join-Path $env:SystemRoot 'System32\inetsrv\Microsoft.Web.Administration.dll')
    $quanLy = New-Object Microsoft.Web.Administration.ServerManager
    try {
        $phan = $quanLy.GetApplicationHostConfiguration().GetSection('system.applicationHost/applicationPools')
        foreach ($p in $phan.GetCollection()) {
            if ([string]$p['name'] -ne $pool) { continue }
            $bien = @{}
            foreach ($b in $p.GetCollection('environmentVariables')) { $bien[[string]$b['name']] = [string]$b['value'] }
            return $bien
        }
        return $null
    }
    finally {
        $quanLy.Dispose()
    }
}

function Set-BienPool([string]$pool, [string]$ten, [string]$giaTri) {
    $loc = "system.applicationHost/applicationPools/add[@name='$pool']/environmentVariables"
    try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $loc -Name '.' -AtElement @{ name = $ten } -ErrorAction Stop } catch { $null = $_ }
    Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $loc -Name '.' -Value @{ name = $ten; value = $giaTri }
}

function Remove-BienPool([string]$pool, [string]$ten) {
    $loc = "system.applicationHost/applicationPools/add[@name='$pool']/environmentVariables"
    Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $loc -Name '.' -AtElement @{ name = $ten }
}

function Get-ThieuCaiTay {
    $thieu = New-Object System.Collections.Generic.List[string]
    $schema = Join-Path $env:SystemRoot 'System32\inetsrv\config\schema'
    $ancm = Join-Path $env:ProgramFiles 'IIS\Asp.Net Core Module\V2\aspnetcorev2.dll'
    $runtime = ''
    try { $runtime = (& dotnet --list-runtimes 2>$null) -join "`n" } catch { $null = $_ }
    if (-not (Test-Path -LiteralPath $ancm) -or $runtime -notmatch 'Microsoft\.AspNetCore\.App 10\.') {
        $thieu.Add('ASP.NET Core 10 Hosting Bundle (dotnet.microsoft.com, mục .NET 10 > ASP.NET Core Runtime > Hosting Bundle). Nếu đã cài trước khi bật IIS thì chạy lại file cài, chọn Repair.')
    }
    if (-not (Test-Path -LiteralPath (Join-Path $schema 'rewrite_schema.xml'))) { $thieu.Add('URL Rewrite 2.1 (iis.net/downloads/microsoft/url-rewrite).') }
    if (-not (Test-Path -LiteralPath (Join-Path $schema 'arr_schema.xml'))) { $thieu.Add('Application Request Routing 3.0 (iis.net/downloads/microsoft/application-request-routing).') }
    return , $thieu.ToArray()
}

function Set-CauHinhArr {
    $goc = 'MACHINE/WEBROOT/APPHOST'
    Set-WebConfigurationProperty -PSPath $goc -Filter 'system.webServer/proxy' -Name 'enabled' -Value 'True'
    Set-WebConfigurationProperty -PSPath $goc -Filter 'system.webServer/proxy' -Name 'preserveHostHeader' -Value 'True'
    Set-WebConfigurationProperty -PSPath $goc -Filter 'system.webServer/proxy' -Name 'reverseRewriteHostInResponseHeaders' -Value 'False'
    $coSan = @(Get-WebConfiguration -PSPath $goc -Filter 'system.webServer/rewrite/allowedServerVariables/add' | ForEach-Object { [string]$_.name })
    if ($coSan -notcontains 'HTTP_X_FORWARDED_PROTO') {
        Add-WebConfigurationProperty -PSPath $goc -Filter 'system.webServer/rewrite/allowedServerVariables' -Name '.' -Value @{ name = 'HTTP_X_FORWARDED_PROTO' }
    }
}

function New-PoolNeuChua([string]$ten) {
    $duongDan = "IIS:\AppPools\$ten"
    if (-not (Test-Path $duongDan)) { New-WebAppPool -Name $ten | Out-Null; Write-Host "Tạo Application Pool $ten" }
    Set-ItemProperty $duongDan -Name managedRuntimeVersion -Value ''
    Set-ItemProperty $duongDan -Name startMode -Value 'AlwaysRunning'
    Set-ItemProperty $duongDan -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
    Set-ItemProperty $duongDan -Name recycling.periodicRestart.time -Value ([TimeSpan]::Zero)
}

# New-Website báo lỗi khi IIS chưa có site nào nếu không truyền -Id.
function Get-IdSiteMoi {
    $ids = @(Get-ChildItem IIS:\Sites | ForEach-Object { [int]$_.id })
    if ($ids.Count -eq 0) { return 1 }
    return ($ids | Measure-Object -Maximum).Maximum + 1
}

function Set-QuyenThuMuc([string]$thuMuc, [string]$taiKhoan, [string]$quyen) {
    & icacls.exe $thuMuc /grant "${taiKhoan}:(OI)(CI)$quyen" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Không cấp được quyền $quyen cho $taiKhoan trên $thuMuc (icacls mã $LASTEXITCODE)." }
}

function Find-ChungChi([string]$tenMien) {
    $bayGio = Get-Date
    $hop = @(Get-ChildItem Cert:\LocalMachine\My | Where-Object {
            $_.HasPrivateKey -and $_.NotAfter -gt $bayGio -and $_.NotBefore -le $bayGio -and
            (Test-ChungChiKhop @($_.DnsNameList | ForEach-Object { [string]$_.Unicode }) $tenMien)
        } | Sort-Object NotAfter -Descending)
    if ($hop.Count -eq 0) { return $null }
    return $hop[0]
}

function Wait-SucKhoe([string]$url) {
    for ($i = 0; $i -lt 30; $i++) {
        try {
            $phanHoi = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10
            if ($phanHoi.StatusCode -eq 200 -and $phanHoi.Content -match 'Healthy') { return }
        }
        catch { $null = $_ }
        Start-Sleep -Seconds 2
    }
    throw "Ứng dụng chưa sẵn sàng sau 60 giây: $url"
}

function Test-KetNoiSql([string]$chuoi) {
    $ketNoi = New-Object System.Data.SqlClient.SqlConnection $chuoi
    try {
        $ketNoi.Open()
        $lenh = $ketNoi.CreateCommand()
        $lenh.CommandText = 'SELECT 1'
        [void]$lenh.ExecuteScalar()
    }
    finally {
        $ketNoi.Dispose()
    }
}

function Invoke-XoaMatKhauKhoiTao {
    if (-not (Test-QuanTri)) { throw 'Mở Windows PowerShell bằng "Run as Administrator" rồi chạy lại.' }
    Import-Module WebAdministration
    $bien = Get-BienPool $PoolApi
    if ($null -eq $bien) { throw "Chưa có Application Pool $PoolApi." }
    if (-not $bien.ContainsKey('Seed__AdminPassword')) { Write-Host 'Không còn biến Seed__AdminPassword.'; return }
    Remove-BienPool $PoolApi 'Seed__AdminPassword'
    Restart-WebAppPool -Name $PoolApi
    Write-Host "Đã xóa Seed__AdminPassword và khởi động lại $PoolApi." -ForegroundColor Green
}

function Invoke-DungMayChu {
    if (-not (Test-QuanTri)) { throw 'Mở Windows PowerShell bằng "Run as Administrator" rồi chạy lại.' }
    $TenMien = $TenMien.Trim().ToLowerInvariant()
    if (-not (Test-TenMienHopLe $TenMien)) { throw "Tên miền '$TenMien' không hợp lệ. Ghi dạng phanmem.benhvien.example, không có https:// hay dấu /." }
    if ($EmailLienHe -and $EmailLienHe -notmatch '^[^@\s:]+@[^@\s]+\.[^@\s]+$') { throw 'EmailLienHe phải là địa chỉ email của phòng CNTT.' }
    if ([bool]$Goi -ne [bool]$Sha256) { throw 'Cài gói cần cả -Goi và -Sha256.' }
    $sha = $null
    if ($Sha256) { $sha = Get-MaSha256 $Sha256 }
    if ($NhatKyUat -and -not $sha) { throw '-NhatKyUat dùng cùng -Goi và -Sha256 (chỉ chép dòng nhật ký của đúng gói đó).' }
    $laMang = $ThuMucPdf.StartsWith('\\')
    $thuMucApi = Join-Path $ThuMucGoc 'ConsentApi'
    $thuMucWeb = Join-Path $ThuMucGoc 'ConsentWeb'
    $nhatKy = Join-Path $ThuMucGoc 'lich-su-cai-dat.csv'

    # Quyết định 120: đọc nhật ký UAT trước khi đổi gì trên máy. Không có dòng cài UAT thành công của gói thì dừng ngay, không để
    # máy dựng dở (thành phần IIS, Application Pool, site, khóa đã tạo) rồi mới báo ở bước 7.
    $chepUat = $null
    $daCoUat = $false
    if ($NhatKyUat) {
        $dongProd = @()
        if (Test-Path -LiteralPath $nhatKy) { $dongProd = @(Import-Csv -LiteralPath $nhatKy -Encoding UTF8) }
        $daCoUat = @($dongProd | Where-Object { $_.MoiTruong -eq 'UAT' -and $_.Sha256 -eq $sha -and $_.KetQua -eq 'ThanhCong' }).Count -gt 0
        if (-not $daCoUat) {
            $chepUat = Get-DongUatCanChep (Read-NhatKyUat $NhatKyUat) $dongProd $sha
            if ($null -eq $chepUat) {
                throw "Nhật ký UAT ($NhatKyUat) không có dòng cài thành công của gói này. Cài gói lên máy UAT và kiểm thử trước; gói đang chạy trên máy chạy thử cài kiểu Prod không tính là đã qua UAT (docs/trien-khai.md, mục 5.10). Chưa thay đổi gì."
            }
        }
    }

    Write-Host "Máy chủ   : $env:COMPUTERNAME (Prod)"
    Write-Host "Địa chỉ   : https://$TenMien"
    Write-Host "SQL Server: $MayChuSql, CSDL $Csdl, tài khoản $TaiKhoanSql"
    Write-Host "Thư mục   : $thuMucApi, $thuMucWeb; PDF: $ThuMucPdf"
    if ($null -ne $chepUat) { Write-Host "Nhật ký UAT: có dòng cài thành công ngày $($chepUat.ThoiGian) của gói ($NhatKyUat)" }
    $traLoi = Read-Host 'Gõ DUNG PROD để dựng máy chủ Prod theo thông tin trên (gõ khác để hủy)'
    if ($traLoi -cne 'DUNG PROD') { throw 'Đã hủy, chưa thay đổi gì.' }

    Write-Buoc '1. Thành phần IIS'
    $chuaCo = @($ThanhPhanIis | Where-Object { -not (Get-WindowsFeature -Name $_).Installed })
    if ($chuaCo.Count -gt 0) {
        $kq = Install-WindowsFeature -Name $chuaCo
        if (-not $kq.Success) { throw "Bật thành phần IIS lỗi: $($chuaCo -join ', ')." }
        if ($kq.RestartNeeded -eq 'Yes') { Write-Warning 'Windows cần khởi động lại; khởi động lại rồi chạy lại script.'; return }
        Write-Host "Đã bật: $($chuaCo -join ', ')"
    }
    else { Write-Host 'Đã có đủ.' }

    Write-Buoc '2. Phần cài tay: Hosting Bundle, URL Rewrite, ARR'
    $thieu = Get-ThieuCaiTay
    if ($thieu.Count -gt 0) {
        $thieu | ForEach-Object { Write-Host "  - Chưa cài $_" -ForegroundColor Red }
        throw 'Cài các phần trên (theo thứ tự), mở lại Windows PowerShell rồi chạy lại script.'
    }
    Write-Host 'Đã có đủ.'
    Import-Module WebAdministration

    Write-Buoc '3. Cấu hình ARR'
    Set-CauHinhArr
    Write-Host 'proxy bật, preserveHostHeader = True, cho phép HTTP_X_FORWARDED_PROTO.'

    Write-Buoc '4. Application Pool và thư mục'
    New-PoolNeuChua $PoolApi
    New-PoolNeuChua $PoolWeb
    foreach ($t in @($thuMucApi, $thuMucWeb, $ThuMucSaoLuu, $ThuMucGiaiNen)) {
        if (-not (Test-Path -LiteralPath $t)) { New-Item -ItemType Directory -Path $t | Out-Null; Write-Host "Tạo $t" }
    }
    Set-QuyenThuMuc $thuMucApi "IIS AppPool\$PoolApi" 'RX'
    Set-QuyenThuMuc $thuMucWeb "IIS AppPool\$PoolWeb" 'RX'
    if ($laMang) {
        if (-not (Test-Path -LiteralPath $ThuMucPdf)) {
            Write-Warning "Không mở được $ThuMucPdf. Thư mục mạng phải cấp quyền ghi cho tài khoản máy $env:USERDOMAIN\$env:COMPUTERNAME$ (Application Pool truy cập mạng bằng tài khoản máy)."
        }
        else { Write-Host "Thư mục PDF trên mạng: kiểm tra đã cấp quyền ghi cho $env:USERDOMAIN\$env:COMPUTERNAME$." }
    }
    else {
        if (-not (Test-Path -LiteralPath $ThuMucPdf)) { New-Item -ItemType Directory -Path $ThuMucPdf | Out-Null; Write-Host "Tạo $ThuMucPdf" }
        Set-QuyenThuMuc $ThuMucPdf "IIS AppPool\$PoolApi" 'M'
    }

    Write-Buoc '5. Site'
    if (-not (Test-Path "IIS:\Sites\$PoolApi")) {
        New-Website -Name $PoolApi -Id (Get-IdSiteMoi) -PhysicalPath $thuMucApi -ApplicationPool $PoolApi -IPAddress '127.0.0.1' -Port $CongApi -HostHeader '' | Out-Null
        Write-Host "Tạo site $PoolApi (http 127.0.0.1:$CongApi)"
    }
    if (-not (Test-Path "IIS:\Sites\$PoolWeb")) {
        New-Website -Name $PoolWeb -Id (Get-IdSiteMoi) -PhysicalPath $thuMucWeb -ApplicationPool $PoolWeb -Port 443 -Ssl -HostHeader $TenMien -SslFlags 1 | Out-Null
        Write-Host "Tạo site $PoolWeb (https 443, $TenMien)"
    }
    $binding = Get-WebBinding -Name $PoolWeb -Protocol https -HostHeader $TenMien
    if ($null -eq $binding) {
        New-WebBinding -Name $PoolWeb -Protocol https -Port 443 -HostHeader $TenMien -SslFlags 1
        $binding = Get-WebBinding -Name $PoolWeb -Protocol https -HostHeader $TenMien
        Write-Host "Thêm binding https 443 $TenMien cho $PoolWeb"
    }
    $chungChi = Find-ChungChi $TenMien
    if ($null -eq $chungChi) {
        Write-Warning "Chưa có chứng chỉ còn hạn cho $TenMien trong Local Computer > Personal. Nhập chứng chỉ (.pfx) rồi chạy lại script, hoặc gắn trong IIS Manager > $PoolWeb > Bindings."
    }
    elseif ([string]$binding.certificateHash -ne $chungChi.Thumbprint) {
        if ($binding.certificateHash) { $binding.RemoveSslCertificate() }
        $binding.AddSslCertificate($chungChi.Thumbprint, 'My')
        Write-Host "Gắn chứng chỉ $($chungChi.Subject) (hết hạn $($chungChi.NotAfter.ToString('dd/MM/yyyy')))"
    }
    else { Write-Host "Chứng chỉ đã gắn (hết hạn $($chungChi.NotAfter.ToString('dd/MM/yyyy')))." }

    Write-Buoc "6. Biến môi trường của $PoolApi"
    $bien = Get-BienPool $PoolApi
    if ($null -eq $bien) { $bien = @{} }
    if (-not [string]::IsNullOrWhiteSpace([string]$bien['App__EnvironmentLabel'])) {
        throw 'Application Pool có App__EnvironmentLabel (dải báo môi trường kiểm thử). Máy Prod không đặt biến này; xóa rồi chạy lại.'
    }
    # Hỏi và kiểm tra hết trước, ghi sau: nhập sai hoặc không kết nối được SQL thì chưa đổi biến nào.
    $dll = Join-Path $thuMucApi 'Consent.Api.dll'
    $trangThai = Get-TrangThaiKhoa $bien
    if ($trangThai -eq 'MotPhan') {
        throw 'Application Pool chỉ có một phần trong ba khóa Jwt__SigningKey, DataProtection__*. Không tự tạo khóa (có thể làm mất dữ liệu đã mã hóa); đặt đủ khóa đúng từ kho mật khẩu.'
    }
    $ghi = [ordered]@{}

    if ($bien['ConnectionStrings__Default'] -and -not $DatLaiKetNoi) {
        $cu = New-Object System.Data.Common.DbConnectionStringBuilder
        $cu.set_ConnectionString($bien['ConnectionStrings__Default'])
        Write-Host "Chuỗi kết nối: đã có ($($cu['Server']), $($cu['Database'])), giữ nguyên. Đặt lại thì chạy với -DatLaiKetNoi."
        $cu = $null
    }
    else {
        $matKhauSql = Read-BiMat "Mật khẩu tài khoản SQL $TaiKhoanSql (không hiện khi gõ)"
        $chuoi = New-ChuoiKetNoi $MayChuSql $Csdl $TaiKhoanSql $matKhauSql ([bool]$ChungChiSqlHopLe)
        $matKhauSql = $null
        try { Test-KetNoiSql $chuoi }
        catch { throw "Không kết nối được SQL Server bằng $TaiKhoanSql ($($_.Exception.GetBaseException().Message)). Kiểm tra tên máy chủ, cổng 1433 trên tường lửa, mật khẩu; chưa đổi biến nào." }
        $ghi['ConnectionStrings__Default'] = $chuoi
        $chuoi = $null
        Write-Host 'Chuỗi kết nối: kết nối thử đạt.'
    }

    # Mật khẩu admin chỉ dùng khi CSDL chưa có admin: cài mới (chưa có khóa, hoặc chưa cài gói lần nào), không phải dựng lại máy.
    if (-not $NhapKhoaCo -and -not $bien['Seed__AdminPassword'] -and ($trangThai -eq 'Chua' -or -not (Test-Path -LiteralPath $dll))) {
        do {
            $mkAdmin = Read-BiMat 'Mật khẩu khởi tạo của tài khoản admin (từ 10 ký tự, có chữ hoa, chữ thường, số, ký tự đặc biệt; không hiện khi gõ)'
            $loiMk = Get-LoiMatKhauAdmin $mkAdmin
            $loiMk | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
        } while ($loiMk.Count -gt 0)
        $ghi['Seed__AdminPassword'] = $mkAdmin
        $mkAdmin = $null
    }

    if ($trangThai -eq 'Du') {
        Write-Host 'Khóa: đã có, giữ nguyên.'
    }
    elseif ($NhapKhoaCo) {
        foreach ($ten in $TenKhoa.Keys) {
            $giaTri = (Read-BiMat "$ten (lấy từ kho mật khẩu, không hiện khi gõ)").Trim()
            $loiKhoa = Get-LoiKhoa $ten $giaTri $TenKhoa[$ten]
            if ($loiKhoa) { throw "$loiKhoa Chưa đổi biến nào." }
            $ghi[$ten] = $giaTri
        }
        if ($ghi['DataProtection__FieldEncryptionKey'] -eq $ghi['DataProtection__BlindIndexKey']) { throw 'Hai khóa DataProtection__* phải khác nhau. Chưa đổi biến nào.' }
    }
    else {
        foreach ($ten in $TenKhoa.Keys) { $ghi[$ten] = New-KhoaNgauNhien $TenKhoa[$ten] }
        Write-Host ''
        Write-Host 'BA KHÓA MỚI (chỉ hiện một lần). Chép vào kho mật khẩu của phòng CNTT và một bản niêm phong, TÁCH khỏi bản sao lưu CSDL.' -ForegroundColor Yellow
        Write-Host 'Mất khóa DataProtection__FieldEncryptionKey = mất dữ liệu đã mã hóa. Không gửi khóa qua chat, email.' -ForegroundColor Yellow
        foreach ($ten in $TenKhoa.Keys) { Write-Host "  $ten = $($ghi[$ten])" }
        Write-Host ''
        do { $daLuu = Read-Host 'Gõ DA LUU KHOA sau khi đã cất ba khóa' } while ($daLuu -cne 'DA LUU KHOA')
        Clear-Host
    }

    foreach ($ten in $ghi.Keys) { Set-BienPool $PoolApi $ten $ghi[$ten]; Write-Host "$ten : đã đặt (không in giá trị)" }
    $ghi = $null

    $coDinh = Get-BienCoDinh $TenMien $ThuMucPdf
    foreach ($ten in $coDinh.Keys) {
        if ([string]$bien[$ten] -cne $coDinh[$ten]) { Set-BienPool $PoolApi $ten $coDinh[$ten]; Write-Host "$ten = $($coDinh[$ten])" }
    }

    if ($NhatKyUat) {
        Write-Buoc '7. Chép dòng nhật ký UAT của gói'
        # Đã đọc và kiểm tra nhật ký UAT trước bước 1.
        if ($null -ne $chepUat) {
            $chepUat | Export-Csv -LiteralPath $nhatKy -Append -NoTypeInformation -Encoding UTF8
            Write-Host "Đã chép dòng cài UAT ngày $($chepUat.ThoiGian) của gói vào $nhatKy"
        }
        else { Write-Host 'Nhật ký máy này đã có dòng UAT của gói.' }
    }

    if ($Goi) {
        Write-Buoc '8. Cài gói (cap-nhat-moi-truong.ps1 -MoiTruong Prod)'
        & (Join-Path $script:ThuMucScript 'cap-nhat-moi-truong.ps1') -MoiTruong Prod -Goi $Goi -Sha256 $sha -ThuMucGoc $ThuMucGoc -ThuMucSaoLuu $ThuMucSaoLuu -ThuMucGiaiNen $ThuMucGiaiNen
    }

    if ($EmailLienHe) {
        Write-Buoc '9. Thông báo đẩy'
        $bienMoi = Get-BienPool $PoolApi
        if ($bienMoi['WebPush__PublicKey'] -and $bienMoi['WebPush__PrivateKey']) {
            Write-Host 'Khóa thông báo đẩy: đã có, giữ nguyên.'
            if ($bienMoi['WebPush__Subject'] -ne "mailto:$EmailLienHe") { Set-BienPool $PoolApi 'WebPush__Subject' "mailto:$EmailLienHe"; Restart-WebAppPool -Name $PoolApi }
        }
        elseif (-not (Test-Path -LiteralPath $dll)) {
            Write-Warning 'Chưa cài gói (chưa có Consent.Api.dll): cài gói rồi chạy lại script với -EmailLienHe để bật thông báo đẩy.'
        }
        else {
            Push-Location $thuMucApi
            try { $cap = (& dotnet $dll --tao-khoa-thong-bao) | ConvertFrom-Json } finally { Pop-Location }
            if (-not $cap.publicKey -or -not $cap.privateKey) { throw 'Tạo khóa thông báo đẩy lỗi.' }
            Set-BienPool $PoolApi 'WebPush__PublicKey' $cap.publicKey
            Set-BienPool $PoolApi 'WebPush__PrivateKey' $cap.privateKey
            Set-BienPool $PoolApi 'WebPush__Subject' "mailto:$EmailLienHe"
            $cap = $null
            Restart-WebAppPool -Name $PoolApi
            Wait-SucKhoe "http://127.0.0.1:$CongApi/health/ready"
            Write-Host 'Đã tạo và đặt khóa thông báo đẩy riêng cho Prod, API chạy lại bình thường.'
        }
    }

    Write-Buoc 'Xong. Việc còn làm tay'
    if (-not (Test-Path -LiteralPath $dll)) {
        Write-Host '  - Cài gói đầu tiên: .\cap-nhat-moi-truong.ps1 -MoiTruong Prod -Goi <file zip> -Sha256 <mã> (hoặc chạy lại script này với -Goi, -Sha256).'
    }
    Write-Host "  - DNS: bản ghi $TenMien trỏ về IP máy này; tường lửa mở cổng 443 từ mạng bệnh viện."
    if ($null -eq $chungChi) { Write-Host "  - Chứng chỉ cho $TenMien (cảnh báo ở bước 5)." }
    Write-Host "  - Mở https://$TenMien, đăng nhập admin bằng mật khẩu khởi tạo, đổi mật khẩu, nhập tên đơn vị ở Quản trị > Cấu hình hệ thống."
    Write-Host '  - Sau khi đăng nhập được: .\dung-may-chu-prod.ps1 -XoaMatKhauKhoiTao'
}

# Thư mục chứa script (tính trong thân script: PowerShell 5.1 -File để trống $PSScriptRoot trong param()).
$script:ThuMucScript = Split-Path -Parent $MyInvocation.MyCommand.Path

# Chạy khi gọi script; khi nạp bằng dot-source (kiểm thử các hàm) thì không chạy.
if ($MyInvocation.InvocationName -ne '.') {
    if ($PSCmdlet.ParameterSetName -eq 'XoaMatKhau') { Invoke-XoaMatKhauKhoiTao } else { Invoke-DungMayChu }
}
