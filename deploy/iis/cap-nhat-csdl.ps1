<#
.SYNOPSIS
  Cập nhật lược đồ CSDL của phần mềm bằng file cap-nhat-csdl.sql đi kèm gói (thay efbundle.exe từ gói 124).

.DESCRIPTION
  cap-nhat-csdl.sql là script SQL idempotent do quy trình "Gói triển khai IIS" sinh từ các migration: mỗi migration chỉ chạy khi
  chưa có trong bảng __EFMigrationsHistory, chạy lại nhiều lần không sao. Script này:
    1. đọc danh sách migration của gói và các migration CSDL đã có, in các migration sẽ chạy;
    2. dừng nếu CSDL có migration mà gói không có (đang cài gói cũ hơn bản đang chạy);
    3. chạy cap-nhat-csdl.sql từng lô lệnh (tách theo dòng GO) trên một kết nối, mỗi migration trong một giao dịch;
    4. in các migration vừa chạy.
  Chạy bằng tài khoản consent_migrator (quyền tạo, sửa bảng): script hỏi mật khẩu, không in ra, không lưu. Không cần công cụ
  ngoài (dùng thư viện SQL có sẵn của Windows). Gói không còn file .exe để trình duyệt, phần mềm diệt virus không chặn nhầm.
  Hướng dẫn: docs/trien-khai.md, mục 4.2 và 5.10.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File C:\Setup\goi-1a2b3c4\cap-nhat-csdl.ps1

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File C:\Setup\goi-1a2b3c4\cap-nhat-csdl.ps1 -Csdl ConsentManagement_UAT
#>
[CmdletBinding()]
param(
    # Máy chủ SQL Server (như chuỗi kết nối của ứng dụng).
    [string]$MayChu = 'tcp:localhost,1433',
    [string]$Csdl = 'ConsentManagement',
    [string]$TaiKhoan = 'consent_migrator',
    # Chuỗi kết nối đầy đủ (cap-nhat-moi-truong.ps1 truyền vào); bỏ trống thì script hỏi mật khẩu của $TaiKhoan.
    [string]$ChuoiKetNoi,
    # Script SQL của gói; bỏ trống thì dùng cap-nhat-csdl.sql cạnh script này.
    [string]$FileSql
)

$ErrorActionPreference = 'Stop'

# Đường dẫn mặc định tính ở đây, không tính trong param(): Windows PowerShell 5.1 gọi bằng "powershell -File" để trống
# $PSScriptRoot khi tính giá trị mặc định của tham số (gói 131 báo lỗi Join-Path "empty string").
if (-not $FileSql) {
    $thuMucScript = $PSScriptRoot
    if (-not $thuMucScript) { $thuMucScript = Split-Path -Parent $MyInvocation.MyCommand.Path }
    $FileSql = Join-Path $thuMucScript 'cap-nhat-csdl.sql'
}

function Get-LoLenh([string]$noiDung) {
    # Lô lệnh tách theo dòng chỉ có GO (như sqlcmd); bỏ lô rỗng.
    $lo = New-Object System.Collections.Generic.List[string]
    $hienTai = New-Object System.Text.StringBuilder
    foreach ($dong in ($noiDung -split "`r?`n")) {
        if ($dong -match '^\s*GO\s*$') {
            if ($hienTai.ToString().Trim()) { $lo.Add($hienTai.ToString()) }
            [void]$hienTai.Clear()
        }
        else {
            [void]$hienTai.AppendLine($dong)
        }
    }
    if ($hienTai.ToString().Trim()) { $lo.Add($hienTai.ToString()) }
    return , $lo.ToArray()
}

function Get-MigrationCuaGoi([string]$noiDung) {
    $thuTu = New-Object System.Collections.Generic.List[string]
    foreach ($m in [regex]::Matches($noiDung, "\[MigrationId\] = N'([^']+)'")) {
        $ma = $m.Groups[1].Value
        if (-not $thuTu.Contains($ma)) { $thuTu.Add($ma) }
    }
    return , $thuTu.ToArray()
}

function Get-MigrationDaCo($ketNoi) {
    $cmd = $ketNoi.CreateCommand()
    $cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL THEN 0 ELSE 1 END"
    if ([int]$cmd.ExecuteScalar() -eq 0) { return , @() }
    $cmd.CommandText = 'SELECT [MigrationId] FROM [__EFMigrationsHistory] ORDER BY [MigrationId]'
    $doc = $cmd.ExecuteReader()
    $ds = New-Object System.Collections.Generic.List[string]
    try { while ($doc.Read()) { $ds.Add($doc.GetString(0)) } } finally { $doc.Dispose() }
    return , $ds.ToArray()
}

if (-not (Test-Path -LiteralPath $FileSql)) {
    Write-Host "Không thấy file $FileSql (gói thiếu cap-nhat-csdl.sql)." -ForegroundColor Red
    exit 1
}
$noiDung = [System.IO.File]::ReadAllText($FileSql, [System.Text.Encoding]::UTF8)
$cuaGoi = Get-MigrationCuaGoi $noiDung
$cacLo = Get-LoLenh $noiDung
if ($cuaGoi.Count -eq 0 -or $cacLo.Count -eq 0) {
    Write-Host "File $FileSql không có migration nào: gói hỏng, tải lại gói." -ForegroundColor Red
    exit 1
}

if ($ChuoiKetNoi) {
    try {
        $ketNoi = New-Object System.Data.SqlClient.SqlConnection $ChuoiKetNoi
    }
    catch {
        # Thông báo lỗi chỉ nêu từ khóa sai, không in chuỗi kết nối (có mật khẩu).
        Write-Host "Chuỗi kết nối không hợp lệ: $($_.Exception.GetBaseException().Message)" -ForegroundColor Red
        exit 1
    }
}
else {
    $matKhau = Read-Host "Mật khẩu tài khoản $TaiKhoan (không hiện khi gõ)" -AsSecureString
    $matKhau.MakeReadOnly()
    $chuoi = "Server=$MayChu;Database=$Csdl;Encrypt=True;TrustServerCertificate=True;Application Name=cap-nhat-csdl"
    $ketNoi = New-Object System.Data.SqlClient.SqlConnection($chuoi, (New-Object System.Data.SqlClient.SqlCredential($TaiKhoan, $matKhau)))
}

try {
    try {
        $ketNoi.Open()
    }
    catch {
        Write-Host "Không kết nối được CSDL $($ketNoi.Database) trên $($ketNoi.DataSource): $($_.Exception.GetBaseException().Message)" -ForegroundColor Red
        Write-Host 'Kiểm tra mật khẩu, tên máy chủ, tên CSDL; ứng dụng chưa bị thay đổi gì.'
        exit 1
    }

    # Lỗi ở bất kỳ câu lệnh nào thì dừng lô lệnh và hoàn tác giao dịch của migration đang chạy (mặc định của SQL Server là chạy
    # tiếp câu sau rồi COMMIT). QUOTED_IDENTIFIER bật cho chỉ mục có điều kiện lọc.
    $cmd = $ketNoi.CreateCommand()
    $cmd.CommandText = 'SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;'
    [void]$cmd.ExecuteNonQuery()

    $truoc = Get-MigrationDaCo $ketNoi
    Write-Host "CSDL $($ketNoi.Database) trên $($ketNoi.DataSource): đã có $($truoc.Count) migration; gói này có $($cuaGoi.Count) migration."
    $laCuaCsdl = @($truoc | Where-Object { $cuaGoi -notcontains $_ })
    if ($laCuaCsdl.Count -gt 0) {
        Write-Host 'DỪNG: CSDL có migration mà gói này không có (đang cài gói cũ hơn bản đang chạy?):' -ForegroundColor Red
        foreach ($ma in $laCuaCsdl) { Write-Host "  $ma" -ForegroundColor Red }
        exit 1
    }

    $seChay = @($cuaGoi | Where-Object { $truoc -notcontains $_ })
    if ($seChay.Count -eq 0) {
        Write-Host 'CSDL đã có đủ migration của gói này, không cần cập nhật. Xong.' -ForegroundColor Green
        exit 0
    }

    Write-Host "Sẽ chạy $($seChay.Count) migration:"
    foreach ($ma in $seChay) { Write-Host "  $ma" }
    $so = 0
    foreach ($lo in $cacLo) {
        $so++
        $cmd = $ketNoi.CreateCommand()
        $cmd.CommandText = $lo
        $cmd.CommandTimeout = 1800
        try {
            [void]$cmd.ExecuteNonQuery()
        }
        catch {
            $loi = $_.Exception
            while ($loi.InnerException) { $loi = $loi.InnerException }
            Write-Host "LỖI ở lô lệnh $so/$($cacLo.Count): $($loi.Message)" -ForegroundColor Red
            Write-Host 'Migration đang chạy dở được hoàn tác (giao dịch); các migration chạy xong trước đó vẫn giữ. Gửi nội dung lỗi này cho bộ phận phần mềm.' -ForegroundColor Red
            exit 1
        }
    }

    $sau = Get-MigrationDaCo $ketNoi
    foreach ($ma in @($sau | Where-Object { $truoc -notcontains $_ })) { Write-Host "Đã chạy migration $ma" }
    $thieu = @($cuaGoi | Where-Object { $sau -notcontains $_ })
    if ($thieu.Count -gt 0) {
        Write-Host "LỖI: chưa chạy được: $($thieu -join ', ')" -ForegroundColor Red
        exit 1
    }
    Write-Host 'Xong: CSDL đã cập nhật.' -ForegroundColor Green
    exit 0
}
finally {
    $ketNoi.Dispose()
}
