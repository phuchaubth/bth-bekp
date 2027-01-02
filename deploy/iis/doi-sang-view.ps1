<#
.SYNOPSIS
  Đổi PatientInfoApi sang đọc VIEW trên CSDL chung (CSDL trung gian bệnh viện tạo view đọc sang HIS) thay vì đọc thẳng bảng HIS
  (quyết định 102).

.DESCRIPTION
  Không sửa phần mềm: chuỗi kết nối và mọi câu truy vấn của PatientInfoApi nằm trong biến môi trường của Application Pool.
  Script làm theo thứ tự:
    1. Đọc chuỗi kết nối và các câu truy vấn đang dùng (PatientInfo__Query, EncounterQuery, DailyStatisticsQuery,
       DepartmentQuery, TreatmentOrderQuery).
    2. Dựng chuỗi kết nối mới: giữ các tùy chọn (Encrypt, ApplicationIntent...), thay máy chủ, CSDL, tài khoản; mật khẩu hỏi ẩn.
    3. Lấy danh sách view và synonym của CSDL chung; với mỗi bảng sau FROM/JOIN tìm view tương ứng: theo -GanTay, rồi cùng tên,
       rồi V_/VW_/V + tên, tên + _V/_VIEW. Bỏ qua CTE, bảng tạm.
    4. Thay tên bảng (cả dạng CSDL.lược đồ.bảng, có [ ]) bằng tên view; chạy thử từng câu trên CSDL chung, chỉ đếm số dòng.
    5. Còn câu nào lỗi hoặc bảng nào không có view: dừng, không ghi gì.
    6. Có -Luu: sao lưu các câu cũ ra truy-van-cu-<ngày giờ>.json cạnh script (không có mật khẩu), hỏi gõ DOI, ghi chuỗi
       kết nối và các câu mới, khởi động lại PatientInfoApi. Chuỗi kết nối cũ chỉ giữ trong biến $global:ChuoiKetNoiCu của cửa
       sổ đang mở để quay lại.
  Có -DocTrucTiep (quyết định 103, cùng một máy, bỏ PatientInfoApi): các bước 1–5 như trên; khi -Luu thì ghi chuỗi kết nối và
  các câu đã đổi sang view vào Application Pool của phần mềm phiếu (PatientSource__Provider = Database,
  PatientSource__ConnectionString, PatientSource__Query…, giữ giá trị giới tính và thời gian chờ), bỏ PatientSource__BaseUrl và
  PatientSource__ApiKey, khởi động lại phần mềm phiếu, dừng PatientInfoApi và tắt tự khởi động của nó. Sao lưu cấu hình
  PatientSource__* cũ (không có khóa API) ra nguon-cu-<ngày giờ>.json; khóa API cũ chỉ giữ trong $global:KhoaApiCu.
  Không in mật khẩu, không in dữ liệu người bệnh. Chạy trong Windows PowerShell mở bằng "Run as Administrator".
  Hướng dẫn: docs/trien-khai.md, mục 5.49 và 5.50.

.EXAMPLE
  .\doi-sang-view.ps1 -MayChu 'MAY_SQL_CHUNG' -Csdl 'CSDL_CHUNG' -TaiKhoan 'patientinfo_reader'
  Chạy thử, không ghi gì.

.EXAMPLE
  .\doi-sang-view.ps1 -MayChu 'MAY_SQL_CHUNG' -Csdl 'CSDL_CHUNG' -TaiKhoan 'patientinfo_reader' -GanTay @{ 'BANG_A' = 'dbo.VIEW_A' } -Luu
  View đặt tên khác bảng; lưu sau khi chạy thử đạt.

.EXAMPLE
  .\doi-sang-view.ps1 -MayChu 'MAY_SQL_CHUNG' -Csdl 'CSDL_CHUNG' -TaiKhoan 'patientinfo_reader' -DocTrucTiep -Luu
  Phần mềm phiếu đọc thẳng view, bỏ PatientInfoApi (quyết định 103).
#>
param(
  [string]$MayChu,
  [string]$Csdl,
  [string]$TaiKhoan,
  [int]$Cong = 1433,
  [hashtable]$GanTay = @{},
  [switch]$Luu,
  [string]$Pool = 'PatientInfoApi',
  [switch]$DocTrucTiep,
  [string]$PoolPhieu = 'ConsentApi'
)

$TenTruyVan = 'Query','EncounterQuery','DailyStatisticsQuery','DepartmentQuery','TreatmentOrderQuery'

# Các tên bảng/view sau FROM, JOIN, APPLY (bỏ bảng tạm, CTE được loại ở dưới).
function Get-TenBang([string]$q) {
  $ds = [regex]::Matches($q, '(?i)(?<![@\w])(?:FROM|JOIN)\s+((?:\[[^\]]+\]|[\w#@]+)(?:\s*\.\s*(?:\[[^\]]+\]|\w+)){0,3})') |
        ForEach-Object { $_.Groups[1].Value }
  $cte = [regex]::Matches($q, '(?i)(?:\bWITH|,)\s*(\w+)\s+AS\s*\(') | ForEach-Object { $_.Groups[1].Value }
  $ds | Where-Object { $_ -notmatch '^[#@]' -and (Get-TenNgan $_) -notin $cte } | Sort-Object -Unique
}

# Tên cuối cùng, bỏ [ ] và phần CSDL/lược đồ: [HIS].[dbo].[BANG] -> BANG
function Get-TenNgan([string]$ten) {
  (($ten -split '\.')[-1]).Trim().Trim('[', ']')
}

# Danh sách view trong CSDL chung: tên ngắn (chữ hoa) -> "[lược đồ].[view]"
function Get-DanhSachView($cn) {
  $cmd = $cn.CreateCommand()
  $cmd.CommandText = "SELECT SCHEMA_NAME(schema_id), name FROM sys.views UNION ALL SELECT SCHEMA_NAME(schema_id), name FROM sys.synonyms"
  $r = $cmd.ExecuteReader(); $kq = @{}
  while ($r.Read()) { $kq[$r.GetString(1).ToUpperInvariant()] = '[' + $r.GetString(0) + '].[' + $r.GetString(1) + ']' }
  $r.Close(); $kq
}

# Bảng -> view: -GanTay trước, rồi cùng tên, rồi V_/VW_/V + tên, tên + _V/_VIEW.
function Find-View([string]$bang, [hashtable]$views, [hashtable]$ganTay) {
  $ngan = Get-TenNgan $bang
  foreach ($k in $ganTay.Keys) {
    if ((Get-TenNgan $k) -ieq $ngan) {
      $v = [string]$ganTay[$k]; $p = $v -split '\.'
      if ($p.Count -ge 2) { return '[' + $p[-2].Trim('[', ']') + '].[' + $p[-1].Trim('[', ']') + ']' }
      return '[dbo].[' + $v.Trim('[', ']') + ']'
    }
  }
  $u = $ngan.ToUpperInvariant()
  foreach ($ung in @($u, "V_$u", "VW_$u", "V$u", "${u}_V", "${u}_VIEW")) {
    if ($views.ContainsKey($ung)) { return $views[$ung] }
  }
  $null
}

# Thay đúng tên bảng (cả dạng có CSDL/lược đồ, có [ ]) bằng tên view. Không đụng tên dài hơn chứa nó.
function Convert-TruyVan([string]$q, [hashtable]$doi) {
  foreach ($bang in $doi.Keys) {
    $ngan = [regex]::Escape((Get-TenNgan $bang))
    $mau = '(?i)((?<![@\w])(?:FROM|JOIN)\s+)(?:(?:\[[^\]]+\]|\w+)\s*\.\s*){0,2}(?:\[' + $ngan + '\]|' + $ngan + ')(?![\w\[])'
    $view = $doi[$bang]
    $q = [regex]::Replace($q, $mau, { param($m) $m.Groups[1].Value + $view }.GetNewClosure())
  }
  $q
}

function Test-TruyVan($cn, [string]$q) {
  $cmd = $cn.CreateCommand(); $cmd.CommandText = $q.Trim().TrimEnd(';'); $cmd.CommandTimeout = 30
  if ($q -match '@PatientCode') { [void]$cmd.Parameters.Add('@PatientCode', [Data.SqlDbType]::NVarChar, 50); $cmd.Parameters['@PatientCode'].Value = '__KIEM_TRA__' }
  if ($q -match '@CitizenId')   { [void]$cmd.Parameters.Add('@CitizenId',   [Data.SqlDbType]::NVarChar, 20); $cmd.Parameters['@CitizenId'].Value   = [DBNull]::Value }
  if ($q -match '@From')        { [void]$cmd.Parameters.Add('@From',        [Data.SqlDbType]::DateTime2);    $cmd.Parameters['@From'].Value        = [datetime]::Today }
  if ($q -match '@To')          { [void]$cmd.Parameters.Add('@To',          [Data.SqlDbType]::DateTime2);    $cmd.Parameters['@To'].Value          = [datetime]::Today.AddDays(1) }
  # Tra luot tiep nhan theo ho ten kem nam sinh (quyet dinh 126): NULL nhu khi phan mem tra theo ma.
  if ($q -match '@FullName')    { [void]$cmd.Parameters.Add('@FullName',    [Data.SqlDbType]::NVarChar, 100); $cmd.Parameters['@FullName'].Value  = [DBNull]::Value }
  if ($q -match '@BirthYear')   { [void]$cmd.Parameters.Add('@BirthYear',   [Data.SqlDbType]::Int);           $cmd.Parameters['@BirthYear'].Value = [DBNull]::Value }
  try { $r = $cmd.ExecuteReader(); $n = 0; while ($r.Read()) { $n++ }; $r.Close(); "DAT ($n dong)" }
  catch { 'LOI - ' + $_.Exception.GetBaseException().Message }
}

# Phần chính: xử lý cấu hình hiện có, trả về các câu đã đổi. $doc/$ghi là hàm đọc/ghi cấu hình.
function Invoke-DoiSangView([scriptblock]$doc, [string]$chuoiMoi, [hashtable]$ganTay) {
  $cn = New-Object System.Data.SqlClient.SqlConnection $chuoiMoi
  try { $cn.Open(); 'Ket noi CSDL chung: DAT' | Out-Host }
  catch { 'Ket noi CSDL chung: LOI - ' + $_.Exception.GetBaseException().Message | Out-Host; return $null }
  $views = Get-DanhSachView $cn
  "So view/synonym trong CSDL chung: $($views.Count)" | Out-Host
  $moi = [ordered]@{}; $datHet = $true
  foreach ($ten in $TenTruyVan) {
    $q = & $doc "PatientInfo__$ten"
    if (-not $q) { "== $ten : khong dung, bo qua" | Out-Host; continue }
    "== $ten" | Out-Host
    $doi = @{}
    foreach ($bang in (Get-TenBang $q)) {
      $v = Find-View $bang $views $ganTay
      if ($v) { "   $bang  ->  $v" | Out-Host; $doi[$bang] = $v }
      else { "   $bang  ->  KHONG TIM THAY VIEW (them vao -GanTay)" | Out-Host; $datHet = $false }
    }
    $q2 = Convert-TruyVan $q $doi
    $kq = Test-TruyVan $cn $q2
    "   Chay thu: $kq" | Out-Host
    if ($kq -notlike 'DAT*') { $datHet = $false }
    $moi[$ten] = $q2
  }
  $cn.Close()
  if (-not $datHet) { 'CHUA DAT HET: chua ghi gi vao cau hinh.' | Out-Host; return $null }
  $moi
}

if ($MyInvocation.InvocationName -eq '.') { return }   # nạp hàm để kiểm thử

if (-not $MayChu -or -not $Csdl -or -not $TaiKhoan) { throw 'Can -MayChu, -Csdl, -TaiKhoan' }
Import-Module WebAdministration
$f = "system.applicationHost/applicationPools/add[@name='$Pool']/environmentVariables"
$docIis = { param($n) (Get-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "$f/add[@name='$n']" -Name value -ErrorAction SilentlyContinue).Value }
function Set-PoolEnv([string]$n, [string]$v) {
  try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$n} -ErrorAction Stop } catch { }
  Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -Value @{name=$n; value=$v}
}

$cu = & $docIis 'PatientInfo__ConnectionString'
if (-not $cu) { throw "Pool $Pool chua co PatientInfo__ConnectionString" }
$b = New-Object System.Data.Common.DbConnectionStringBuilder; $b.set_ConnectionString($cu)
foreach ($k in 'Data Source','Server','Address','Addr','Network Address','Initial Catalog','Database','User Id','UID','User','Password','PWD') { if ($b.ContainsKey($k)) { [void]$b.Remove($k) } }
$b['Server']   = "tcp:$MayChu,$Cong"
$b['Database'] = $Csdl
$b['User Id']  = $TaiKhoan
$b['Password'] = [System.Net.NetworkCredential]::new('', (Read-Host "Mat khau $TaiKhoan" -AsSecureString)).Password
$chuoiMoi = $b.get_ConnectionString()

$moi = Invoke-DoiSangView $docIis $chuoiMoi $GanTay
if (-not $moi) { return }
'TAT CA DAT.' | Out-Host
if (-not $Luu) { 'Day la chay thu, chua ghi gi. Chay lai them -Luu de luu.' | Out-Host; return }

if ($DocTrucTiep) {
  # Quyết định 103: phần mềm phiếu đọc thẳng view; PatientInfoApi không dùng nữa.
  $fPhieu = "system.applicationHost/applicationPools/add[@name='$PoolPhieu']/environmentVariables"
  if (-not (Test-Path "IIS:\AppPools\$PoolPhieu")) { throw "Khong thay Application Pool $PoolPhieu" }
  $docPhieu = { param($n) (Get-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter "$fPhieu/add[@name='$n']" -Name value -ErrorAction SilentlyContinue).Value }
  $ghi = [ordered]@{ 'PatientSource__Provider' = 'Database'; 'PatientSource__ConnectionString' = $chuoiMoi }
  foreach ($ten in $TenTruyVan) { $ghi["PatientSource__$ten"] = $moi[$ten] }
  $tg = & $docIis 'PatientInfo__QueryTimeoutSeconds'; if ($tg) { $ghi['PatientSource__QueryTimeoutSeconds'] = $tg }
  foreach ($gt in 'MaleValues','FemaleValues') {
    for ($i = 0; $i -lt 20; $i++) { $v = & $docIis "PatientInfo__${gt}__$i"; if ($null -ne $v) { $ghi["PatientSource__${gt}__$i"] = $v } }
  }
  $bo = @('PatientSource__BaseUrl', 'PatientSource__ApiKey')

  $saoLuu = Join-Path $PSScriptRoot ("nguon-cu-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.json')
  $cuJson = [ordered]@{}
  foreach ($n in @($ghi.Keys) + $bo) { if ($n -notin 'PatientSource__ApiKey','PatientSource__ConnectionString') { $cuJson[$n] = & $docPhieu $n } }
  $cuJson | ConvertTo-Json | Set-Content -Path $saoLuu -Encoding UTF8
  "Da sao luu cau hinh nguon cu cua ${PoolPhieu}: $saoLuu" | Out-Host
  if ((Read-Host "Go DOI de phan mem phieu doc thang view va dung $Pool") -ne 'DOI') { 'Da dung, chua doi gi.' | Out-Host; return }

  $global:KhoaApiCu = & $docPhieu 'PatientSource__ApiKey'   # chỉ giữ trong cửa sổ này để quay lại
  $global:ChuoiNguonCu = & $docPhieu 'PatientSource__ConnectionString'
  $f = $fPhieu
  foreach ($n in $ghi.Keys) {
    if ([string]::IsNullOrWhiteSpace($ghi[$n])) { try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$n} -ErrorAction Stop } catch { } }
    else { Set-PoolEnv $n $ghi[$n] }
  }
  foreach ($n in $bo) { try { Remove-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $f -Name '.' -AtElement @{name=$n} -ErrorAction Stop } catch { } }
  Restart-WebAppPool $PoolPhieu
  if ((Get-WebAppPoolState -Name $Pool).Value -ne 'Stopped') { Stop-WebAppPool -Name $Pool }
  Set-ItemProperty "IIS:\AppPools\$Pool" -Name autoStart -Value $false
  "DA DOI. $PoolPhieu doc thang view tren CSDL chung; $Pool da dung." | Out-Host
  return
}

# Sao lưu các câu cũ (không có mật khẩu) để quay lại khi cần.
$saoLuu = Join-Path $PSScriptRoot ("truy-van-cu-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.json')
$cuJson = [ordered]@{}; foreach ($ten in $TenTruyVan) { $cuJson[$ten] = & $docIis "PatientInfo__$ten" }
$cuJson | ConvertTo-Json | Set-Content -Path $saoLuu -Encoding UTF8
"Da sao luu cac cau truy van cu: $saoLuu" | Out-Host
if ((Read-Host 'Go DOI de luu') -ne 'DOI') { 'Da dung, chua doi gi.' | Out-Host; return }

Set-PoolEnv 'PatientInfo__ConnectionString' $chuoiMoi
foreach ($ten in $moi.Keys) { Set-PoolEnv "PatientInfo__$ten" $moi[$ten] }
Restart-WebAppPool $Pool
$global:ChuoiKetNoiCu = $cu   # chỉ giữ trong cửa sổ này để quay lại, không ghi ra file
'DA DOI. PatientInfoApi dang khoi dong lai.' | Out-Host
