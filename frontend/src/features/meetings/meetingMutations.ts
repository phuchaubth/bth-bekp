import { useQueryClient } from '@tanstack/react-query'
import type { FormInstance } from 'antd'
import { ApiError } from '../../api/http'
import { meetingKeys, type Meeting } from '../../api/meetings'
import { errorMessage } from '../../utils/formErrors'

/** Sau một thao tác: lưu chi tiết cuộc họp nhận về, tải lại danh sách, lịch phòng, số việc cần chú ý. */
export function useMeetingSaved() {
  const queryClient = useQueryClient()
  return (saved?: Meeting) => {
    if (saved) {
      queryClient.setQueryData(meetingKeys.detail(saved.summary.id), saved)
    }
    void queryClient.invalidateQueries({ queryKey: meetingKeys.all })
  }
}

/**
 * Gắn lỗi theo từng ô từ máy chủ vào form (`aliases`: tên ô của máy chủ → tên ô trên form, ví dụ giờ bắt đầu, giờ kết thúc → ô
 * Giờ họp); trả về các lỗi không thuộc ô nào (hiện ở đầu biểu mẫu).
 */
export function meetingFormErrors(form: FormInstance, error: unknown, aliases: Record<string, string> = {}): string[] {
  if (!(error instanceof ApiError) || !error.fieldErrors) {
    return [errorMessage(error)]
  }
  const names = new Set(Object.keys((form.getFieldsValue() as Record<string, unknown> | undefined) ?? {}))
  const fields = new Map<string, string[]>()
  const unmapped: string[] = []
  for (const [serverName, errors] of Object.entries(error.fieldErrors)) {
    const name = aliases[serverName] ?? serverName
    if (names.has(name)) {
      fields.set(name, [...(fields.get(name) ?? []), ...errors])
    } else {
      unmapped.push(...errors)
    }
  }
  form.setFields([...fields].map(([name, errors]) => ({ name, errors })))
  return unmapped
}
