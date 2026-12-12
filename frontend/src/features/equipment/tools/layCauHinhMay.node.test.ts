import { spawnSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterAll, describe, expect, it } from 'vitest'

/**
 * Chạy thật công cụ lay-cau-hinh-may.ps1 (quyết định 72) bằng PowerShell với WMI, registry, Clipboard giả lập: hàm cùng tên khai
 * báo trước được PowerShell gọi thay lệnh thật. Máy chạy test không có PowerShell thì bỏ qua (máy CI Ubuntu có pwsh).
 */
const TOOL = join(dirname(fileURLToPath(import.meta.url)), 'lay-cau-hinh-may.ps1')

function findPowerShell(): string | null {
  for (const command of [process.env.PWSH, 'pwsh', 'powershell.exe']) {
    if (!command) continue
    const probe = spawnSync(command, ['-NoProfile', '-NonInteractive', '-Command', '$PSVersionTable.PSVersion.Major'], {
      encoding: 'utf8',
    })
    if (probe.status === 0) return command
  }
  return null
}

const powershell = findPowerShell()
const work = mkdtempSync(join(tmpdir(), 'lay-cau-hinh-'))

/** Máy giả lập: "new" (Windows 10, đủ thông tin) hoặc "old" (Windows 7, thiếu nhiều lớp WMI, không chép được Clipboard). */
const HARNESS = String.raw`
param([string]$Tool, [string]$Out, [string]$Scenario)
$ErrorActionPreference = 'Stop'
function New-Obj($Props) { New-Object PSObject -Property $Props }
$global:Fixtures = @{}
$global:Clip = $null
$global:ClipFails = $false
if ($Scenario -eq 'new') {
    $global:Fixtures['Win32_ComputerSystem'] = @(New-Obj @{ Name = 'PC-NOI-01'; Manufacturer = 'Dell Inc.'; Model = 'OptiPlex 3080'; Domain = 'benhvien.local'; PartOfDomain = $true; TotalPhysicalMemory = 17000000000 })
    $global:Fixtures['Win32_BIOS'] = @(New-Obj @{ Manufacturer = 'Dell Inc.'; SMBIOSBIOSVersion = '2.13.0'; ReleaseDate = '20230512000000.000000+000'; SerialNumber = 'GL3080A1' })
    $global:Fixtures['Win32_BaseBoard'] = @(New-Obj @{ Manufacturer = 'Dell Inc.'; Product = '0J37VM' })
    $global:Fixtures['Win32_OperatingSystem'] = @(New-Obj @{ Caption = 'Microsoft Windows 10 Pro'; OSArchitecture = '64-bit'; BuildNumber = '19045'; InstallDate = '20230115083000.000000+420' })
    $global:Fixtures['Win32_Processor'] = @(New-Obj @{ Name = 'Intel(R) Core(TM) i5-10500 CPU @ 3.10GHz'; NumberOfCores = 6; NumberOfLogicalProcessors = 12 })
    $global:Fixtures['Win32_PhysicalMemory'] = @(
        (New-Obj @{ Capacity = 8589934592; Speed = 2933; ConfiguredClockSpeed = 2666; SMBIOSMemoryType = 26 }),
        (New-Obj @{ Capacity = 8589934592; Speed = 2933; ConfiguredClockSpeed = 2666; SMBIOSMemoryType = 26 }))
    $global:Fixtures['Win32_PhysicalMemoryArray'] = @(New-Obj @{ MemoryDevices = 4 })
    $global:Fixtures['root\Microsoft\Windows\Storage:MSFT_PhysicalDisk'] = @(
        (New-Obj @{ DeviceId = '0'; MediaType = 4; BusType = 17 }),
        (New-Obj @{ DeviceId = '1'; MediaType = 3; BusType = 11 }))
    $global:Fixtures['Win32_DiskDrive'] = @(
        (New-Obj @{ Index = 0; Model = 'NVMe SSD GL-512'; Size = 512110190592; InterfaceType = 'SCSI'; MediaType = 'Fixed hard disk media' }),
        (New-Obj @{ Index = 1; Model = 'HDD GL-1TB'; Size = 1000202273280; InterfaceType = 'IDE'; MediaType = 'Fixed hard disk media' }),
        (New-Obj @{ Index = 2; Model = 'USB Flash GL'; Size = 32000000000; InterfaceType = 'USB'; MediaType = 'Removable Media' }))
    $global:Fixtures['Win32_LogicalDisk'] = @(
        (New-Obj @{ DeviceID = 'C:'; Size = 511000000000; FreeSpace = 300000000000 }),
        (New-Obj @{ DeviceID = 'D:'; Size = 1000000000000; FreeSpace = 900000000000 }))
    $global:Fixtures['Win32_NetworkAdapterConfiguration'] = @(
        (New-Obj @{ Description = 'VirtualBox Host-Only Ethernet Adapter'; IPAddress = @('172.16.5.1', 'fe80::1'); MACAddress = '0A:00:27:00:00:05'; DefaultIPGateway = $null }),
        (New-Obj @{ Description = 'Intel(R) Ethernet Connection I219-LM'; IPAddress = @('10.20.1.11', 'fe80::abcd'); MACAddress = 'AA:BB:CC:DD:EE:01'; DefaultIPGateway = @('10.20.1.1') }))
    $global:Fixtures['Win32_VideoController'] = @((New-Obj @{ Name = 'Intel(R) UHD Graphics 630' }), (New-Obj @{ Name = 'Intel(R) UHD Graphics 630' }))
    $global:Registry = New-Obj @{ DisplayVersion = '22H2'; ReleaseId = '2009' }
}
else {
    $global:Fixtures['Win32_ComputerSystem'] = @(New-Obj @{ Name = 'MAY-CU'; Manufacturer = 'To be filled by O.E.M.'; Model = 'To Be Filled By O.E.M.'; Domain = 'WORKGROUP'; PartOfDomain = $false; TotalPhysicalMemory = 4185079808 })
    $global:Fixtures['Win32_BIOS'] = @(New-Obj @{ Manufacturer = 'American Megatrends Inc.'; SMBIOSBIOSVersion = '1.10'; ReleaseDate = [DateTime]'2015-06-01'; SerialNumber = 'Default string' })
    $global:Fixtures['Win32_BaseBoard'] = @(New-Obj @{ Manufacturer = 'ASUSTeK COMPUTER INC.'; Product = 'H81M-K' })
    $global:Fixtures['Win32_OperatingSystem'] = @(New-Obj @{ Caption = 'Microsoft Windows 7 Professional '; OSArchitecture = '32-bit'; BuildNumber = '7601'; InstallDate = [DateTime]'2016-03-02' })
    $global:Fixtures['Win32_Processor'] = @(New-Obj @{ Name = '  Intel(R) Pentium(R) CPU G3220 @ 3.00GHz' })
    $global:Fixtures['Win32_PhysicalMemory'] = @()
    $global:Fixtures['Win32_PhysicalMemoryArray'] = @(New-Obj @{ MemoryDevices = 2 })
    $global:Fixtures['Win32_DiskDrive'] = @(New-Obj @{ Index = 0; Model = 'ST500DM002'; Size = 500105249280; InterfaceType = 'IDE'; MediaType = 'Fixed hard disk media' })
    $global:Fixtures['Win32_LogicalDisk'] = @(New-Obj @{ DeviceID = 'C:'; Size = 499999997952; FreeSpace = 100000000000 })
    $global:Fixtures['Win32_NetworkAdapterConfiguration'] = @(New-Obj @{ Description = 'Realtek PCIe GBE Family Controller'; IPAddress = @('169.254.10.20', '10.20.3.40'); MACAddress = '00:11:22:33:44:55'; DefaultIPGateway = $null })
    $global:Fixtures['Win32_VideoController'] = @()
    $global:Registry = New-Obj @{ ProductName = 'Windows 7 Professional' }
    $global:ClipFails = $true
}
$global:Calls = @()
function global:Get-WmiObject {
    [CmdletBinding()]
    param([string]$Namespace, [string]$Class, [string]$Filter)
    $key = $Class
    if ($Namespace -and $Namespace -ne 'root\cimv2') { $key = $Namespace + ':' + $Class }
    $global:Calls += , ($key + '|' + $Filter)
    if (-not $global:Fixtures.ContainsKey($key)) { throw "Invalid namespace or class $key" }
    $global:Fixtures[$key]
}
function global:Get-ItemProperty { [CmdletBinding()] param([string]$Path) $global:Registry }
function global:Set-Clipboard {
    [CmdletBinding()]
    param($Value)
    if ($global:ClipFails) { throw 'Clipboard khong dung duoc' }
    $global:Clip = $Value
}
& $Tool -OutFolder $Out -NoPause
[System.IO.File]::WriteAllText((Join-Path $Out 'clip.txt'), [string]$global:Clip, (New-Object System.Text.UTF8Encoding($false)))
[System.IO.File]::WriteAllText((Join-Path $Out 'calls.txt'), ($global:Calls -join "\n"), (New-Object System.Text.UTF8Encoding($false)))
`.replace('"\\n"', '"`n"')

function run(scenario: 'new' | 'old') {
  const out = mkdtempSync(join(work, `${scenario}-`))
  const harness = join(work, 'harness.ps1')
  writeFileSync(harness, HARNESS, 'utf8')
  const result = spawnSync(
    powershell as string,
    ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', harness, '-Tool', TOOL, '-Out', out, '-Scenario', scenario],
    { encoding: 'utf8' },
  )
  return { result, out }
}

/** File kết quả: UTF-8 có BOM, xuống dòng CRLF; trả về các dòng (dòng thời điểm lấy thay bằng mẫu cố định). */
function reportLines(path: string) {
  const bytes = readFileSync(path)
  expect([...bytes.subarray(0, 3)]).toEqual([0xef, 0xbb, 0xbf])
  const text = bytes.subarray(3).toString('utf8')
  expect(/[^\r]\n/.test(text)).toBe(false)
  return text
    .split('\r\n')
    .map((line) => line.replace(/^Lấy lúc: \d{2}\/\d{2}\/\d{4} \d{2}:\d{2} /, 'Lấy lúc: (thời điểm) '))
}

afterAll(() => rmSync(work, { recursive: true, force: true }))

describe.skipIf(!powershell)('Chạy thật lay-cau-hinh-may.ps1 bằng PowerShell', () => {
  it('máy đủ thông tin: chép kết quả vào Clipboard, lưu file; chọn IP, MAC của card có cổng mặc định; bỏ ổ USB', { timeout: 60_000 }, () => {
    const { result, out } = run('new')

    expect(result.stderr).toBe('')
    expect(result.status).toBe(0)
    expect(result.stdout).toMatch(/^[\x20-\x7e\r\n]*$/)
    expect(result.stdout).toContain('Da lay cau hinh may PC-NOI-01 (IP 10.20.1.11).')
    expect(result.stdout).toContain('Da chep ket qua vao Clipboard')
    const lines = reportLines(join(out, 'cau-hinh-PC-NOI-01.txt'))
    expect(lines).toEqual([
      'CẤU HÌNH MÁY TÍNH',
      'Lấy lúc: (thời điểm) bằng công cụ lay-cau-hinh-may.ps1',
      'Tên máy: PC-NOI-01',
      'Địa chỉ IP: 10.20.1.11',
      'Địa chỉ MAC: AA:BB:CC:DD:EE:01',
      'CPU: Intel(R) Core(TM) i5-10500 CPU @ 3.10GHz (6 nhân, 12 luồng)',
      'RAM: 16 GB DDR4 (2 x 8 GB, 2666 MHz)',
      'Ổ cứng: SSD NVMe 512 GB + HDD 1 TB',
      'Hệ điều hành: Windows 10 Pro 22H2 (64-bit), bản dựng 19045',
      'Hãng sản xuất: Dell Inc.',
      'Model: OptiPlex 3080',
      'Số serial: GL3080A1',
      '',
      'CHI TIẾT',
      'Bo mạch chủ: Dell Inc. 0J37VM',
      'BIOS: Dell Inc. 2.13.0 (12/05/2023)',
      'Khe RAM: 2/4 khe đã lắp',
      'Card đồ họa: Intel(R) UHD Graphics 630',
      'Ổ đĩa: SSD NVMe 512 GB NVMe SSD GL-512; HDD 1 TB HDD GL-1TB',
      'Phân vùng: C: 475.9 GB, trống 279.4 GB; D: 931.3 GB, trống 838.2 GB',
      'Card mạng: VirtualBox Host-Only Ethernet Adapter, IP 172.16.5.1, MAC 0A:00:27:00:00:05',
      'Card mạng: Intel(R) Ethernet Connection I219-LM, IP 10.20.1.11, MAC AA:BB:CC:DD:EE:01',
      'Miền/nhóm làm việc: miền benhvien.local',
      'Ngày cài Windows: 15/01/2023',
    ])
    const clip = readFileSync(join(out, 'clip.txt'), 'utf8')
    expect(clip).toBe(readFileSync(join(out, 'cau-hinh-PC-NOI-01.txt'), 'utf8').slice(1))
    // Chỉ đọc máy này (không -ComputerName), lọc ổ cứng gắn trong, card mạng đang có IP.
    expect(readFileSync(join(out, 'calls.txt'), 'utf8').split('\n')).toEqual([
      'Win32_ComputerSystem|',
      'Win32_BIOS|',
      'Win32_BaseBoard|',
      'Win32_OperatingSystem|',
      'Win32_Processor|',
      'Win32_PhysicalMemory|',
      'Win32_PhysicalMemoryArray|',
      'root\\Microsoft\\Windows\\Storage:MSFT_PhysicalDisk|',
      'Win32_DiskDrive|',
      'Win32_LogicalDisk|DriveType = 3',
      'Win32_NetworkAdapterConfiguration|IPEnabled = True',
      'Win32_VideoController|',
    ])
  })

  it('máy cũ: bỏ giá trị mặc định vô nghĩa, IP tự cấp 169.254; không chép được Clipboard thì vẫn lưu file và báo', { timeout: 60_000 }, () => {
    const { result, out } = run('old')

    expect(result.status).toBe(0)
    expect(result.stdout).toContain('Da lay cau hinh may MAY-CU (IP 10.20.3.40).')
    expect(result.stdout).toContain('Khong chep duoc vao Clipboard')
    expect(reportLines(join(out, 'cau-hinh-MAY-CU.txt'))).toEqual([
      'CẤU HÌNH MÁY TÍNH',
      'Lấy lúc: (thời điểm) bằng công cụ lay-cau-hinh-may.ps1',
      'Tên máy: MAY-CU',
      'Địa chỉ IP: 10.20.3.40',
      'Địa chỉ MAC: 00:11:22:33:44:55',
      'CPU: Intel(R) Pentium(R) CPU G3220 @ 3.00GHz',
      'RAM: 3.9 GB',
      'Ổ cứng: 500 GB',
      'Hệ điều hành: Windows 7 Professional (32-bit), bản dựng 7601',
      '',
      'CHI TIẾT',
      'Bo mạch chủ: ASUSTeK COMPUTER INC. H81M-K',
      'BIOS: American Megatrends Inc. 1.10 (01/06/2015)',
      'Ổ đĩa: 500 GB ST500DM002',
      'Phân vùng: C: 465.7 GB, trống 93.1 GB',
      'Card mạng: Realtek PCIe GBE Family Controller, IP 10.20.3.40, MAC 00:11:22:33:44:55',
      'Miền/nhóm làm việc: nhóm làm việc WORKGROUP',
      'Ngày cài Windows: 02/03/2016',
    ])
    expect(readFileSync(join(out, 'clip.txt'), 'utf8')).toBe('')
  })
})
