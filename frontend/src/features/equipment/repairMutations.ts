import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App } from 'antd'
import { equipmentApi, equipmentKeys, type RepairDetail } from '../../api/equipment'
import { errorMessage } from '../../utils/formErrors'

/** Sau một thao tác trên phiếu: lưu phiếu mới nhận về, tải lại danh sách phiếu, dashboard và hồ sơ thiết bị (đổi trạng thái). */
export function useRepairSaved() {
  const queryClient = useQueryClient()
  return (saved: RepairDetail) => {
    queryClient.setQueryData(equipmentKeys.repair(saved.id), saved)
    void queryClient.invalidateQueries({ queryKey: [...equipmentKeys.repairs, 'list'] })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.repairSummary })
    void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
  }
}

/** Bắt đầu xử lý hoặc làm tiếp sau khi chờ linh kiện, gửi hãng (không cần nhập gì). */
export function useStartRepair() {
  const saved = useRepairSaved()
  const { message } = App.useApp()
  return useMutation({
    mutationFn: (id: string) => equipmentApi.start(id),
    onSuccess: (repair) => {
      saved(repair)
      void message.success('Phiếu chuyển sang Đang xử lý.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
}
