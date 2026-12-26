import { describe, expect, it } from 'vitest'
import { MACHINE_REPORT_LABELS, machineToolBlob, parseMachineReport } from './machineReport'
import toolScript from './tools/lay-cau-hinh-may.ps1?raw'

/** Kết quả công cụ trên một máy giả lập (Windows 10, chép từ lần chạy thử công cụ với dữ liệu WMI giả lập). */
const NEW_MACHINE = [
  'CẤU HÌNH MÁY TÍNH',
  'Lấy lúc: 01/12/2026 11:36 bằng công cụ lay-cau-hinh-may.ps1',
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
  'Khe RAM: 2/4 khe đã lắp',
  'Card mạng: VirtualBox Host-Only Ethernet Adapter, IP 172.16.5.1, MAC 0A:00:27:00:00:05',
  'Card mạng: Intel(R) Ethernet Connection I219-LM, IP 10.20.1.11, MAC AA:BB:CC:DD:EE:01',
].join('\r\n')

describe('Đọc kết quả công cụ lấy cấu hình máy', () => {
  it('điền các ô cấu hình theo nhãn, hãng/model/serial riêng, Chi tiết cấu hình là cả kết quả', () => {
    const report = parseMachineReport(`\uFEFF${NEW_MACHINE}\r\n`)

    expect(report).toEqual({
      configuration: {
        hostname: 'PC-NOI-01',
        ipAddress: '10.20.1.11',
        macAddress: 'AA:BB:CC:DD:EE:01',
        cpu: 'Intel(R) Core(TM) i5-10500 CPU @ 3.10GHz (6 nhân, 12 luồng)',
        ram: '16 GB DDR4 (2 x 8 GB, 2666 MHz)',
        storage: 'SSD NVMe 512 GB + HDD 1 TB',
        operatingSystem: 'Windows 10 Pro 22H2 (64-bit), bản dựng 19045',
        detail: NEW_MACHINE.replace(/\r\n/g, '\n'),
      },
      asset: { manufacturer: 'Dell Inc.', model: 'OptiPlex 3080', serialNumber: 'GL3080A1' },
      truncated: false,
    })
  })

  it('máy cũ thiếu ô thì chỉ điền ô có; chữ tổ hợp (NFD), khoảng trắng thừa được chuẩn hóa; ô dài cắt theo độ dài tối đa', () => {
    const report = parseMachineReport(
      ['Tên máy:   MAY-CU  ', 'Địa chỉ IP: 10.20.3.40', `CPU: ${'x'.repeat(200)}`, 'Hệ điều hành: Windows 7 Professional (32-bit)']
        .join('\n')
        .normalize('NFD'),
    )

    expect(report?.configuration).toMatchObject({
      hostname: 'MAY-CU',
      ipAddress: '10.20.3.40',
      cpu: 'x'.repeat(150),
      operatingSystem: 'Windows 7 Professional (32-bit)',
    })
    expect(report?.configuration).not.toHaveProperty('ram')
    expect(report?.asset).toEqual({})
  })

  it('kết quả dài hơn 4.000 ký tự thì Chi tiết cấu hình cắt bớt; nội dung khác (ít hơn 2 nhãn) không nhận', () => {
    const long = parseMachineReport(`${NEW_MACHINE}\n${'Card mạng: card ảo giả lập\n'.repeat(200)}`)
    expect(long?.truncated).toBe(true)
    expect(long?.configuration.detail).toHaveLength(4000)

    expect(parseMachineReport('')).toBeNull()
    expect(parseMachineReport('Xin chào: đây không phải kết quả\nGhi chú: không có nhãn nào')).toBeNull()
    expect(parseMachineReport('Tên máy: PC-01')).toBeNull()
    expect(parseMachineReport('Tên máy: PC-01\nRAM:   ')).toBeNull()
  })
})

describe('Công cụ lay-cau-hinh-may.ps1', () => {
  it('tải về dạng UTF-8 có BOM, xuống dòng CRLF (Windows PowerShell 5.1 đọc đúng chữ có dấu)', async () => {
    const bytes = new Uint8Array(await machineToolBlob().arrayBuffer())
    expect([...bytes.slice(0, 3)]).toEqual([0xef, 0xbb, 0xbf])
    const text = new TextDecoder().decode(bytes.slice(3))
    expect(text.startsWith('\uFEFF')).toBe(false)
    expect(text).toContain('Get-Info')
    expect(text).toContain('\r\n')
    expect(/[^\r]\n/.test(text)).toBe(false)
  })

  it('ghi đúng các nhãn phần mềm đọc', () => {
    for (const label of MACHINE_REPORT_LABELS) {
      expect(toolScript).toContain(`Add-Line '${label}'`)
    }
  })

  it('chỉ đọc: không gửi gì qua mạng, không sửa máy, không lấy tên người dùng, mật khẩu, khóa bản quyền', () => {
    expect(toolScript).not.toMatch(/Invoke-(WebRequest|RestMethod|Command|WmiMethod|CimMethod)|Net\.(WebClient|Sockets|Http)|Start-BitsTransfer/i)
    expect(toolScript).not.toMatch(/Send-MailMessage|New-PSSession|Enter-PSSession|-ComputerName\b/i)
    expect(toolScript).not.toMatch(/Set-ItemProperty|New-ItemProperty|Remove-ItemProperty|New-Item\b|Set-WmiInstance|Set-CimInstance/i)
    expect(toolScript).not.toMatch(/Set-ExecutionPolicy|Restart-Computer|Stop-Computer|\breg(\.exe)?\s+(add|delete)/i)
    expect(toolScript).not.toMatch(/UserName|Win32_UserAccount|LastLoggedOn|ProductKey|DigitalProductId|SoftwareLicensing|Get-Credential|password/i)
    // Chỉ xóa file tạm của chính công cụ (chép Clipboard trên PowerShell 2.0).
    expect(toolScript.match(/Remove-Item[^\r\n]*/g)).toEqual(['Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue'])
  })

  it('chạy được trên Windows PowerShell 2.0: không dùng cú pháp, lệnh của bản mới hơn', () => {
    const newer = [
      /\[ordered\]/i,
      /\[pscustomobject\]/i,
      /\$PSItem\b/i,
      /\.(ForEach|Where)\(/,
      /\s-(in|notin)\s/i,
      /\$PSScriptRoot/i,
      /-ErrorAction\s+Ignore/i,
      /::new\(/,
      /^\s*(class|enum)\s/im,
      /^\s*using\s+namespace/im,
      /ConvertFrom-Json|ConvertTo-Json/i,
      /Set-StrictMode/i,
    ]
    for (const pattern of newer) {
      expect(toolScript).not.toMatch(pattern)
    }
    // Get-CimInstance chỉ dùng khi không có Get-WmiObject (PowerShell 7).
    const getInfo = toolScript.slice(toolScript.indexOf('function Get-Info'), toolScript.indexOf('function Get-Text'))
    expect(getInfo.indexOf('Get-Command Get-WmiObject')).toBeGreaterThan(-1)
    expect(getInfo.indexOf('Get-Command Get-WmiObject')).toBeLessThan(getInfo.indexOf('Get-CimInstance'))
    expect(toolScript.split('Get-CimInstance').length - 1).toBe(2)
  })

  it('chữ trên cửa sổ PowerShell không dấu (máy cũ hiển thị đúng)', () => {
    const consoleLines = toolScript.split(/\r?\n/).filter((line) => /Write-Host|Read-Host/.test(line))
    expect(consoleLines.length).toBeGreaterThan(5)
    for (const line of consoleLines) {
      expect(line).toMatch(/^[\x20-\x7e]*$/)
    }
  })
})
