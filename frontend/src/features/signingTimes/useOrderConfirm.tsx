import { App, Flex, Typography } from 'antd'
import { ApiError } from '../../api/http'
import { ORDER_WARNING_CODE } from '../../api/signingTimes'

/**
 * Ký sai thứ tự thời gian mà quản trị đặt “Cảnh báo” (quyết định 186): máy chủ báo chỗ sai, người ký xác nhận chịu trách nhiệm thì gửi lại.
 * Trả về `true` khi lỗi thuộc loại này và đã mở hộp hỏi.
 */
export function useOrderConfirm() {
  const { modal } = App.useApp()
  return (error: unknown, sign: () => void) => {
    if (!(error instanceof ApiError) || error.code !== ORDER_WARNING_CODE) {
      return false
    }
    modal.confirm({
      title: 'Sai thứ tự thời gian',
      content: (
        <Flex vertical gap={8}>
          <Typography.Text strong>{error.message}</Typography.Text>
          <Typography.Text>
            Bạn đồng ý ký và chịu trách nhiệm về việc này? Giờ ký ghi theo giờ thực tế. Tên bạn, giờ ký và chỗ sai được ghi vào nhật ký hệ thống.
          </Typography.Text>
        </Flex>
      ),
      okText: 'Đồng ý, tôi chịu trách nhiệm',
      cancelText: 'Không ký',
      onOk: sign,
    })
    return true
  }
}
