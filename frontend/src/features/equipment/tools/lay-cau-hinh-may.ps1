<#
  lay-cau-hinh-may.ps1 - Lấy cấu hình máy tính cho phân hệ Thiết bị CNTT (phần mềm Phiếu đồng thuận, quyết định 72).

  Cách dùng: chép file này vào máy cần lấy cấu hình, bấm chuột phải vào file, chọn "Run with PowerShell".
  Kết quả được chép vào Clipboard và lưu thành file cau-hinh-<tên máy>.txt trên Desktop. Trên phần mềm, mở hộp
  "Lấy cấu hình từ máy" của tài sản rồi dán (Ctrl+V).

  Công cụ chỉ ĐỌC thông tin phần cứng, hệ điều hành, mạng của chính máy này (WMI, registry). Không sửa gì trên máy,
  không gửi gì qua mạng, không lấy tên người dùng, mật khẩu hay khóa bản quyền.

  Chạy được trên Windows 7 trở lên: Windows PowerShell 2.0 đến 5.1 và PowerShell 7. Chữ trên cửa sổ PowerShell
  không dấu để máy cũ hiển thị đúng; kết quả (Clipboard, file .txt) có dấu.
#>
param(
    # Thư mục lưu file kết quả; để trống là Desktop.
    [string]$OutFolder = '',
    # Không chờ bấm Enter trước khi đóng (chạy từ cửa sổ PowerShell đang mở).
    [switch]$NoPause
)

$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

# Đọc một lớp WMI; máy hoặc PowerShell không có lớp đó thì trả về danh sách rỗng.
function Get-Info([string]$Class, [string]$Filter = '', [string]$Namespace = 'root\cimv2') {
    try {
        if (Get-Command Get-WmiObject -ErrorAction SilentlyContinue) {
            if ($Filter) { return @(Get-WmiObject -Namespace $Namespace -Class $Class -Filter $Filter -ErrorAction Stop) }
            return @(Get-WmiObject -Namespace $Namespace -Class $Class -ErrorAction Stop)
        }
        if ($Filter) { return @(Get-CimInstance -Namespace $Namespace -ClassName $Class -Filter $Filter -ErrorAction Stop) }
        return @(Get-CimInstance -Namespace $Namespace -ClassName $Class -ErrorAction Stop)
    }
    catch {
        return @()
    }
}

# Chữ gọn một dòng; bỏ giá trị mặc định vô nghĩa của nhà sản xuất ("To be filled by O.E.M.", "Default string"...).
function Get-Text($Value) {
    if ($null -eq $Value) { return '' }
    $text = (([string]$Value) -replace '\s+', ' ').Trim()
    $junk = @('to be filled by o.e.m.', 'default string', 'system serial number', 'system product name', 'system manufacturer',
        'system version', 'not applicable', 'not specified', 'not available', 'none', 'n/a', 'oem', 'o.e.m.', 'invalid', 'unknown')
    if ($junk -contains $text) { return '' }
    if ($text -match '^[0\s.-]*$') { return '' }
    return $text
}

# Dung lượng ổ ghi như nhãn của hãng (1 GB = 1.000.000.000 byte).
function Format-DiskSize($Bytes) {
    $gb = [double]$Bytes / 1e9
    if ($gb -ge 1000) { return [string]::Format($Invariant, '{0:0.#} TB', $gb / 1000) }
    return [string]::Format($Invariant, '{0:0} GB', $gb)
}

# RAM và phân vùng ghi như Windows hiển thị (1 GB = 1024 x 1024 x 1024 byte).
function Format-MemorySize($Bytes) {
    $gb = [double]$Bytes / 1GB
    if ($gb -ge 1) { return [string]::Format($Invariant, '{0:0.#} GB', $gb) }
    return [string]::Format($Invariant, '{0:0} MB', [double]$Bytes / 1MB)
}

# Ngày dd/MM/yyyy từ ngày của CIM hoặc chuỗi ngày WMI (20230115083000.000000+420).
function Format-Date($Value) {
    if ($Value -is [DateTime]) { return $Value.ToString('dd/MM/yyyy', $Invariant) }
    if ([string]$Value -match '^(\d{4})(\d{2})(\d{2})') { return $matches[3] + '/' + $matches[2] + '/' + $matches[1] }
    return ''
}

function Get-MemoryType($Code) {
    switch ([int]$Code) {
        20 { return 'DDR' }
        21 { return 'DDR2' }
        24 { return 'DDR3' }
        26 { return 'DDR4' }
        34 { return 'DDR5' }
        default { return '' }
    }
}

# Phiên bản Windows 10/11 (22H2...) trong registry; máy cũ không có thì để trống.
function Get-WindowsRelease {
    try {
        $key = Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction Stop
        if ($key.DisplayVersion) { return [string]$key.DisplayVersion }
        if ($key.ReleaseId) { return [string]$key.ReleaseId }
    }
    catch {
    }
    return ''
}

# Các mục giống nhau gộp lại: "2 x 8 GB"; khác nhau nối bằng dấu cộng.
function Join-Same($Items, [string]$Separator) {
    $parts = @()
    foreach ($group in @($Items | Group-Object)) {
        if ($group.Count -gt 1) { $parts += ([string]$group.Count + ' x ' + $group.Name) } else { $parts += $group.Name }
    }
    return ($parts -join $Separator)
}

function Copy-ToClipboard([string]$Text) {
    if (Get-Command Set-Clipboard -ErrorAction SilentlyContinue) {
        try {
            Set-Clipboard -Value $Text -ErrorAction Stop
            return $true
        }
        catch {
        }
    }
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
        if ([System.Threading.Thread]::CurrentThread.GetApartmentState() -eq 'STA') {
            [System.Windows.Forms.Clipboard]::SetText($Text)
            return $true
        }
    }
    catch {
    }
    # PowerShell 2.0: clip.exe đọc file UTF-16 có BOM để giữ chữ có dấu.
    if (-not (Get-Command clip.exe -ErrorAction SilentlyContinue)) { return $false }
    try {
        $temp = [System.IO.Path]::GetTempFileName()
        [System.IO.File]::WriteAllText($temp, $Text, [System.Text.Encoding]::Unicode)
        cmd.exe /c "clip < `"$temp`""
        $ok = ($LASTEXITCODE -eq 0)
        Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue
        return $ok
    }
    catch {
        return $false
    }
}

Write-Host 'Dang doc cau hinh may tinh (chi doc, khong sua gi tren may)...'

$system = @(Get-Info 'Win32_ComputerSystem') | Select-Object -First 1
$bios = @(Get-Info 'Win32_BIOS') | Select-Object -First 1
$board = @(Get-Info 'Win32_BaseBoard') | Select-Object -First 1
$os = @(Get-Info 'Win32_OperatingSystem') | Select-Object -First 1

$hostname = Get-Text $system.Name
if (-not $hostname) { $hostname = Get-Text $env:COMPUTERNAME }

# CPU: tên, số nhân, số luồng; máy nhiều CPU giống nhau ghi "2 x ...".
$cpus = @()
foreach ($cpu in @(Get-Info 'Win32_Processor')) {
    $name = Get-Text $cpu.Name
    if (-not $name) { continue }
    $extra = @()
    if ($cpu.NumberOfCores) { $extra += ([string]$cpu.NumberOfCores + ' nhân') }
    if ($cpu.NumberOfLogicalProcessors) { $extra += ([string]$cpu.NumberOfLogicalProcessors + ' luồng') }
    if ($extra.Count -gt 0) { $name += ' (' + ($extra -join ', ') + ')' }
    $cpus += $name
}
$cpuText = Join-Same $cpus '; '

# RAM: tổng dung lượng các thanh, loại, cách lắp, tốc độ; số khe đã dùng trên tổng số khe.
$memoryBytes = 0
$moduleSizes = @()
$speeds = @()
$types = @()
foreach ($module in @(Get-Info 'Win32_PhysicalMemory')) {
    if (-not $module.Capacity) { continue }
    $memoryBytes += [double]$module.Capacity
    $moduleSizes += (Format-MemorySize $module.Capacity)
    $speed = $module.ConfiguredClockSpeed
    if (-not $speed) { $speed = $module.Speed }
    if ($speed) { $speeds += ([string]$speed + ' MHz') }
    $type = Get-MemoryType $module.SMBIOSMemoryType
    if ($type) { $types += $type }
}
$ramText = ''
if ($memoryBytes -gt 0) {
    $ramText = Format-MemorySize $memoryBytes
    $types = @($types | Select-Object -Unique)
    if ($types.Count -eq 1) { $ramText += ' ' + $types[0] }
    $layout = @(Join-Same $moduleSizes ' + ')
    $speeds = @($speeds | Select-Object -Unique)
    if ($speeds.Count -gt 0) { $layout += ($speeds -join '/') }
    $ramText += ' (' + ($layout -join ', ') + ')'
}
elseif ($system.TotalPhysicalMemory) {
    $ramText = Format-MemorySize $system.TotalPhysicalMemory
}
$slots = 0
foreach ($array in @(Get-Info 'Win32_PhysicalMemoryArray')) { if ($array.MemoryDevices) { $slots += [int]$array.MemoryDevices } }
$slotsText = ''
if ($slots -gt 0 -and $moduleSizes.Count -gt 0) { $slotsText = [string]$moduleSizes.Count + '/' + [string]$slots + ' khe đã lắp' }

# Ổ cứng: loại SSD/HDD (Windows 8 trở lên), dung lượng, model; bỏ ổ USB gắn ngoài.
$diskKinds = @{}
foreach ($disk in @(Get-Info 'MSFT_PhysicalDisk' '' 'root\Microsoft\Windows\Storage')) {
    $kind = ''
    if ([int]$disk.MediaType -eq 4) { $kind = 'SSD' }
    elseif ([int]$disk.MediaType -eq 3) { $kind = 'HDD' }
    if ([int]$disk.BusType -eq 17) { $kind = ($kind + ' NVMe').Trim() }
    $diskKinds[[string]$disk.DeviceId] = $kind
}
$disks = @()
$diskDetails = @()
foreach ($disk in @(Get-Info 'Win32_DiskDrive')) {
    if ([string]$disk.InterfaceType -eq 'USB' -or [string]$disk.MediaType -match 'Removable|External') { continue }
    if (-not $disk.Size) { continue }
    $short = ([string]$diskKinds[[string]$disk.Index] + ' ' + (Format-DiskSize $disk.Size)).Trim()
    $disks += $short
    $diskDetails += ($short + ' ' + (Get-Text $disk.Model)).Trim()
}
$volumes = @()
foreach ($volume in @(Get-Info 'Win32_LogicalDisk' 'DriveType = 3')) {
    if (-not $volume.Size) { continue }
    $volumes += ([string]$volume.DeviceID + ' ' + (Format-MemorySize $volume.Size) + ', trống ' + (Format-MemorySize $volume.FreeSpace))
}

# Mạng: IP, MAC của card có cổng mặc định (card đang nối mạng bệnh viện); các card khác ghi ở phần chi tiết.
$mainIp = ''
$mainMac = ''
$best = -1
$adapters = @()
foreach ($adapter in @(Get-Info 'Win32_NetworkAdapterConfiguration' 'IPEnabled = True')) {
    $ipv4 = @(@($adapter.IPAddress) | Where-Object { [string]$_ -match '^\d{1,3}(\.\d{1,3}){3}$' -and [string]$_ -notmatch '^(169\.254|127)\.' })
    $mac = Get-Text $adapter.MACAddress
    $line = Get-Text $adapter.Description
    if ($ipv4.Count -gt 0) { $line += ', IP ' + ($ipv4 -join ', ') }
    if ($mac) { $line += ', MAC ' + $mac }
    $adapters += $line
    $score = 0
    if ($ipv4.Count -gt 0) {
        $score = 1
        if (@(@($adapter.DefaultIPGateway) | Where-Object { $_ }).Count -gt 0) { $score = 2 }
    }
    if ($score -gt $best) {
        $best = $score
        $mainMac = $mac
        if ($ipv4.Count -gt 0) { $mainIp = $ipv4[0] } else { $mainIp = '' }
    }
}

$videos = @(@(Get-Info 'Win32_VideoController') | ForEach-Object { Get-Text $_.Name } | Where-Object { $_ } | Select-Object -Unique)

$osText = (Get-Text $os.Caption) -replace '^Microsoft\s+', ''
$release = Get-WindowsRelease
if ($osText -and $release) { $osText += ' ' + $release }
if ($osText -and $os.OSArchitecture) { $osText += ' (' + (Get-Text $os.OSArchitecture) + ')' }
if ($osText -and $os.BuildNumber) { $osText += ', bản dựng ' + [string]$os.BuildNumber }

$boardText = ((Get-Text $board.Manufacturer) + ' ' + (Get-Text $board.Product)).Trim()
$biosText = ((Get-Text $bios.Manufacturer) + ' ' + (Get-Text $bios.SMBIOSBIOSVersion)).Trim()
$biosDate = Format-Date $bios.ReleaseDate
if ($biosText -and $biosDate) { $biosText += ' (' + $biosDate + ')' }

$domainText = ''
$domain = Get-Text $system.Domain
if ($domain) {
    if ($system.PartOfDomain) { $domainText = 'miền ' + $domain } else { $domainText = 'nhóm làm việc ' + $domain }
}

# Kết quả: phần đầu là các ô của hồ sơ (phần mềm đọc theo nhãn), phần sau là chi tiết ghi vào ô Chi tiết cấu hình.
$lines = New-Object System.Collections.ArrayList
function Add-Line([string]$Label, [string]$Value) {
    if ($Value) { [void]$lines.Add($Label + ': ' + $Value) }
}
[void]$lines.Add('CẤU HÌNH MÁY TÍNH')
Add-Line 'Lấy lúc' ((Get-Date).ToString('dd/MM/yyyy HH:mm', $Invariant) + ' bằng công cụ lay-cau-hinh-may.ps1')
Add-Line 'Tên máy' $hostname
Add-Line 'Địa chỉ IP' $mainIp
Add-Line 'Địa chỉ MAC' $mainMac
Add-Line 'CPU' $cpuText
Add-Line 'RAM' $ramText
Add-Line 'Ổ cứng' ($disks -join ' + ')
Add-Line 'Hệ điều hành' $osText
Add-Line 'Hãng sản xuất' (Get-Text $system.Manufacturer)
Add-Line 'Model' (Get-Text $system.Model)
Add-Line 'Số serial' (Get-Text $bios.SerialNumber)
[void]$lines.Add('')
[void]$lines.Add('CHI TIẾT')
Add-Line 'Bo mạch chủ' $boardText
Add-Line 'BIOS' $biosText
Add-Line 'Khe RAM' $slotsText
Add-Line 'Card đồ họa' ($videos -join '; ')
Add-Line 'Ổ đĩa' ($diskDetails -join '; ')
Add-Line 'Phân vùng' ($volumes -join '; ')
foreach ($adapter in $adapters) { Add-Line 'Card mạng' $adapter }
Add-Line 'Miền/nhóm làm việc' $domainText
Add-Line 'Ngày cài Windows' (Format-Date $os.InstallDate)
$report = ($lines -join "`r`n")

$copied = Copy-ToClipboard $report

$folder = $OutFolder
if (-not $folder) {
    try { $folder = [Environment]::GetFolderPath('Desktop') } catch { $folder = '' }
}
if (-not $folder -or -not (Test-Path -LiteralPath $folder)) { $folder = [System.IO.Path]::GetTempPath() }
$safeName = $hostname -replace '[^A-Za-z0-9_.-]', '_'
if (-not $safeName) { $safeName = 'may-tinh' }
$file = Join-Path $folder ('cau-hinh-' + $safeName + '.txt')
$saved = $true
try {
    [System.IO.File]::WriteAllText($file, $report, (New-Object System.Text.UTF8Encoding($true)))
}
catch {
    $saved = $false
}

Write-Host ''
Write-Host ('Da lay cau hinh may ' + $hostname + ' (IP ' + $mainIp + ').')
if ($copied) {
    Write-Host 'Da chep ket qua vao Clipboard: tren phan mem, mo hop "Lay cau hinh tu may" cua tai san roi bam Ctrl+V.'
}
else {
    Write-Host 'Khong chep duoc vao Clipboard: mo file ket qua ben duoi, chep toan bo noi dung roi dan vao phan mem.'
}
if ($saved) {
    Write-Host ('File ket qua: ' + $file)
}
else {
    Write-Host 'Khong luu duoc file ket qua.'
}
Write-Host 'Cong cu chi doc thong tin, khong sua gi tren may va khong gui gi qua mang.'
if (-not $NoPause) {
    $null = Read-Host 'Bam Enter de dong cua so'
}
