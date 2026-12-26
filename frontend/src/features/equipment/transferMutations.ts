import { useQueryClient } from '@tanstack/react-query'
import { equipmentKeys } from '../../api/equipment'
import { transferKeys, type Transfer } from '../../api/equipmentTransfers'

/** Sau một thao tác trên phiếu điều chuyển: lưu phiếu mới nhận về, tải lại danh sách, số phiếu chờ và hồ sơ tài sản (bàn giao đổi khoa). */
export function useTransferSaved() {
  const queryClient = useQueryClient()
  return (saved: Transfer) => {
    queryClient.setQueryData(transferKeys.detail(saved.id), saved)
    void queryClient.invalidateQueries({ queryKey: transferKeys.lists })
    void queryClient.invalidateQueries({ queryKey: transferKeys.counts })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
  }
}
