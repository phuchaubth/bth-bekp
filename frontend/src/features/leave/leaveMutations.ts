import { useQueryClient } from '@tanstack/react-query'
import type { FormInstance } from 'antd'
import { ApiError } from '../../api/http'
import { leaveKeys, type LeaveRequest } from '../../api/leave'
import { errorMessage } from '../../utils/formErrors'

/** Sau một thao tác trên đơn: lưu đơn mới nhận về, tải lại danh sách, số đơn chờ duyệt, số phép (của tôi, của Phòng TCCB). */
export function useLeaveSaved() {
  const queryClient = useQueryClient()
  return (saved?: LeaveRequest) => {
    if (saved) {
      queryClient.setQueryData(leaveKeys.detail(saved.id), saved)
    }
    void queryClient.invalidateQueries({ queryKey: leaveKeys.all })
  }
}

/**
 * Gắn lỗi theo từng ô từ máy chủ vào form; trả về các lỗi không thuộc ô nào (hiện ở đầu hộp thoại). Lỗi không có lỗi theo ô thì trả về
 * thông báo chung.
 */
export function leaveFormErrors(form: FormInstance, error: unknown): string[] {
  if (!(error instanceof ApiError) || !error.fieldErrors) {
    return [errorMessage(error)]
  }
  const names = new Set(Object.keys((form.getFieldsValue() as Record<string, unknown> | undefined) ?? {}))
  const fields: { name: string; errors: string[] }[] = []
  const unmapped: string[] = []
  for (const [name, errors] of Object.entries(error.fieldErrors)) {
    if (names.has(name)) {
      fields.push({ name, errors })
    } else {
      unmapped.push(...errors)
    }
  }
  form.setFields(fields)
  return unmapped
}
