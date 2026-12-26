import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App } from 'antd'
import { depreciationKeys } from '../../api/equipmentDepreciation'
import { equipmentKeys } from '../../api/equipment'
import type { DownloadedFile } from '../../api/http'
import { saveBlob } from '../../utils/download'
import { errorMessage } from '../../utils/formErrors'

/** Thẻ trên địa chỉ trang Hao mòn tài sản (?tab=…): hao mòn năm, số dư, cảnh báo, bộ quy định. */
export type DepreciationTab = 'nam' | 'so-du' | 'canh-bao' | 'quy-dinh'

export const DEPRECIATION_PATH = '/thiet-bi/hao-mon'

/** File nhập (số dư, danh mục) tối đa 1 MB (như máy chủ). */
export const DEPRECIATION_IMPORT_MAX_BYTES = 1024 * 1024

/** Sau một thao tác của Phòng TCKT: tải lại mọi số liệu hao mòn và hồ sơ tài sản (nguyên giá có thể đổi). */
export function useDepreciationSaved() {
  const queryClient = useQueryClient()
  return () => {
    void queryClient.invalidateQueries({ queryKey: depreciationKeys.all })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
  }
}

/** Tải một file (Excel, PDF) rồi lưu về máy; lỗi hiện thành thông báo. */
export function useFileDownload() {
  const { message } = App.useApp()
  return useMutation({
    mutationFn: (load: () => Promise<DownloadedFile>) => load(),
    onSuccess: (file) => saveBlob(file.blob, file.fileName),
    onError: (e) => void message.error(errorMessage(e)),
  })
}

/** Chữ trống hoặc toàn khoảng trắng thành null. */
export const textOrNull = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

/** Đọc file thành chuỗi data URL (máy chủ nhận base64). */
export function readAsDataUrl(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(reader.result as string)
    reader.onerror = () => reject(new Error('Không đọc được file.'))
    reader.readAsDataURL(file)
  })
}
