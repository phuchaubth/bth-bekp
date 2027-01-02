import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { criticalKeys, type CriticalResult } from '../../api/critical'
import { readAutoRefresh, writeAutoRefresh } from './criticalUtils'

/** Cập nhật hồ sơ vừa đổi vào bộ nhớ đệm và làm mới các danh sách, cảnh báo, sổ, dashboard. */
export function useCriticalSaved() {
  const queryClient = useQueryClient()
  return (result: CriticalResult) => {
    queryClient.setQueryData(criticalKeys.detail(result.id), result)
    void queryClient.invalidateQueries({ queryKey: criticalKeys.records })
  }
}

/** Công tắc tự cập nhật của máy này, dùng chung cho các trang kết quả nguy cấp (quyết định 139). */
export function useAutoRefresh() {
  const [on, setOn] = useState(readAutoRefresh)
  const change = (next: boolean) => {
    writeAutoRefresh(next)
    setOn(next)
  }
  return [on, change] as const
}
