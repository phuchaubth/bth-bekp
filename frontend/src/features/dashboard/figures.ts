import type { UseQueryResult } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { formatNumber } from '../../components/chartUtils'
import { errorMessage } from '../../utils/formErrors'

/** Một số liệu trên thẻ chức năng của trang Tổng quan. */
export interface Figure {
  label: string
  value: ReactNode
  /** Việc cần chú ý: số tô màu khi khác 0. */
  attention?: boolean
  /** Trang mở khi bấm vào con số. */
  to?: string
  loading: boolean
  error: string | null
}

type FigureQuery<T> = Pick<UseQueryResult<T>, 'data' | 'error' | 'isPending'>

/** Một số liệu lấy từ kết quả API; `attention`: số khác 0 là việc cần chú ý. */
export function figure<T>(label: string, query: FigureQuery<T>, pick: (data: T) => number | string, attention = false): Figure {
  const raw = query.data === undefined ? null : pick(query.data)
  return {
    label,
    value: raw === null ? '—' : typeof raw === 'number' ? formatNumber(raw) : raw,
    attention: attention && typeof raw === 'number' && raw > 0,
    loading: query.isPending,
    // Đã có số thì giữ số cũ khi một lần tải lại bị lỗi (lần sau tự tải lại).
    error: raw === null && query.error ? errorMessage(query.error) : null,
  }
}
