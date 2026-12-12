import { useQueryClient } from '@tanstack/react-query'
import { equipmentKeys } from '../../api/equipment'
import { disposalKeys, type Disposal } from '../../api/equipmentDisposals'

/** Sau một thao tác trên hồ sơ thanh lý: lưu hồ sơ mới nhận về, tải lại danh sách, ổ thu hồi và hồ sơ tài sản (đổi trạng thái). */
export function useDisposalSaved() {
  const queryClient = useQueryClient()
  return (saved: Disposal) => {
    queryClient.setQueryData(disposalKeys.detail(saved.id), saved)
    void queryClient.invalidateQueries({ queryKey: disposalKeys.lists })
    void queryClient.invalidateQueries({ queryKey: [...disposalKeys.all, 'disks'] })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
  }
}
