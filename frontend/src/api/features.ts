import { useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/** Tích hợp đang bật trên máy chủ. Hiện chưa kết nối HIS và chưa tích hợp ký số SmartCA. */
export interface Features {
  his: boolean
  smartCa: boolean
  /** Đã cấu hình API thông tin người bệnh: lấy thông tin hành chính theo mã người bệnh hoặc CCCD. */
  patientSource: boolean
  /** Danh mục khoa/phòng lấy từ HIS (quyết định 42): không thêm, sửa, xóa khoa/phòng trong phần mềm. */
  departmentsFromHis: boolean
  /**
   * Máy chủ bật điểm chỉ thay chữ ký ở chế độ ký trên máy tính Windows của nhân viên (quyết định 132; công tắc riêng, mặc định tắt).
   * Máy chủ bản cũ không gửi trường này: coi như chưa bật.
   */
  signingFingerprint?: boolean
  /** Máy chủ đã cấu hình HIS để đẩy PDF phiếu đã ký (quyết định 196). Máy chủ bản cũ không gửi trường này. */
  emrFiling?: boolean
  /**
   * Mẫu giấy cam kết nhập viện nội trú đã được phát hành và tài khoản này dùng được, hoặc tài khoản đang có giấy này để xem (quyết định
   * 202). Máy chủ bản cũ không gửi trường này: coi như chưa có.
   */
  inpatientForms?: boolean
}

// Trong lúc chờ (hoặc lỗi) coi như chưa kết nối: không hiển thị thông tin HIS.
const notConnected: Features = {
  his: false,
  smartCa: false,
  patientSource: false,
  departmentsFromHis: false,
  signingFingerprint: false,
  emrFiling: false,
  inpatientForms: false,
}

export const featuresApi = {
  get: (signal?: AbortSignal) => apiRequest<Features>('/api/v1/features', { signal }),
}

export const featuresKey = ['features'] as const

export function useFeatures(): Features {
  const { data } = useQuery({
    queryKey: featuresKey,
    queryFn: ({ signal }) => featuresApi.get(signal),
    // Cấu hình máy chủ chỉ đổi khi triển khai lại; riêng inpatientForms đổi khi phát hành mẫu hay lập giấy (người khác tải lại trang thì thấy).
    staleTime: Infinity,
  })
  return data ?? notConnected
}

export const dictationFeatureKey = ['features', 'dictation'] as const

/**
 * Quản trị đã bật nhập liệu bằng giọng nói tiếng Việt chưa (quyết định 136; mặc định tắt). Máy chủ bản cũ không có địa chỉ này
 * (404): coi như chưa bật.
 */
export function useDictationEnabled(): boolean {
  const { data } = useQuery({
    queryKey: dictationFeatureKey,
    queryFn: ({ signal }) => apiRequest<{ enabled: boolean }>('/api/v1/features/dictation', { signal }),
    staleTime: 5 * 60_000,
    retry: false,
  })
  return data?.enabled ?? false
}
