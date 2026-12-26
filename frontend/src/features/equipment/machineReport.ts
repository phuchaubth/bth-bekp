import { CONFIGURATION_FIELDS, type AssetConfiguration } from '../../api/equipment'
import toolScript from './tools/lay-cau-hinh-may.ps1?raw'

/**
 * Công cụ lấy cấu hình máy (quyết định 72): trình duyệt không đọc được phần cứng, nên Phòng CNTT tải công cụ PowerShell chỉ đọc
 * (lay-cau-hinh-may.ps1), chạy trên máy cần lấy cấu hình rồi dán kết quả vào phần mềm. Kết quả là các dòng "Nhãn: giá trị" với
 * nhãn đúng như tên ô trên màn hình.
 */
export const MACHINE_TOOL_FILE = 'lay-cau-hinh-may.ps1'

/**
 * File công cụ để tải về: UTF-8 có BOM (Windows PowerShell 5.1 trở về trước chỉ đọc đúng chữ có dấu khi file có BOM) và xuống
 * dòng CRLF như file Windows.
 */
export function machineToolBlob(): Blob {
  const body = toolScript.replace(/^\uFEFF/, '').replace(/\r?\n/g, '\r\n')
  return new Blob(['\uFEFF', body], { type: 'text/plain;charset=utf-8' })
}

/** Ô của hồ sơ tài sản (ngoài cấu hình) mà kết quả công cụ có: chỉ điền khi ô đang trống. */
export interface MachineAssetFields {
  manufacturer?: string
  model?: string
  serialNumber?: string
}

export interface MachineReport {
  /** Ô cấu hình đọc được, cùng ô Chi tiết cấu hình là cả kết quả. */
  configuration: Partial<AssetConfiguration>
  asset: MachineAssetFields
  /** Kết quả dài hơn ô Chi tiết cấu hình nên đã cắt bớt. */
  truncated: boolean
}

/** Ô cấu hình có trong kết quả công cụ (bản quyền, phần mềm cài đặt nhập tay). */
const REPORT_KEYS: (keyof AssetConfiguration)[] = ['hostname', 'ipAddress', 'macAddress', 'cpu', 'ram', 'storage', 'operatingSystem']

const CONFIGURATION_LABELS = CONFIGURATION_FIELDS.filter((f) => REPORT_KEYS.includes(f.key))

export const MACHINE_ASSET_LABELS: { key: keyof MachineAssetFields; label: string; maxLength: number }[] = [
  { key: 'manufacturer', label: 'Hãng sản xuất', maxLength: 100 },
  { key: 'model', label: 'Model', maxLength: 100 },
  { key: 'serialNumber', label: 'Số serial', maxLength: 100 },
]

const DETAIL_MAX_LENGTH = CONFIGURATION_FIELDS.find((f) => f.key === 'detail')?.maxLength ?? 4000

/** Nhãn trên kết quả công cụ mà phần mềm đọc (công cụ phải ghi đúng các nhãn này). */
export const MACHINE_REPORT_LABELS = [...CONFIGURATION_LABELS.map((f) => f.label), ...MACHINE_ASSET_LABELS.map((f) => f.label)]

const key = (label: string) => label.normalize('NFC').toLowerCase().replace(/\s+/g, ' ').trim()

/**
 * Đọc kết quả công cụ lấy cấu hình (dán từ Clipboard hoặc file .txt): ô cấu hình theo nhãn, Chi tiết cấu hình là cả kết quả. Nội
 * dung khác (không thấy ít nhất 2 nhãn) thì trả về null.
 */
export function parseMachineReport(text: string): MachineReport | null {
  const normalized = text.normalize('NFC').replace(/^\uFEFF/, '').replace(/\r\n?/g, '\n').trim()
  if (!normalized) {
    return null
  }

  const values = new Map<string, string>()
  for (const line of normalized.split('\n')) {
    const match = /^([^:]{1,40}):(.*)$/.exec(line.trim())
    const value = match?.[2].replace(/\s+/g, ' ').trim()
    if (match && value && !values.has(key(match[1]))) {
      values.set(key(match[1]), value)
    }
  }

  let found = 0
  const configuration: Partial<AssetConfiguration> = {}
  for (const field of CONFIGURATION_LABELS) {
    const value = values.get(key(field.label))
    if (value) {
      configuration[field.key] = value.slice(0, field.maxLength)
      found++
    }
  }

  const asset: MachineAssetFields = {}
  for (const field of MACHINE_ASSET_LABELS) {
    const value = values.get(key(field.label))
    if (value) {
      asset[field.key] = value.slice(0, field.maxLength)
      found++
    }
  }

  if (found < 2) {
    return null
  }

  configuration.detail = normalized.slice(0, DETAIL_MAX_LENGTH)
  return { configuration, asset, truncated: normalized.length > DETAIL_MAX_LENGTH }
}
