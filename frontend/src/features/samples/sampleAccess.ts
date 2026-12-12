import { Permissions } from '../../auth/permissions'

/** Danh sách phiếu đăng ký gửi mẫu (quyết định 118): trang đầu của tài khoản đơn vị gửi mẫu. */
export const SAMPLE_LIST_PATH = '/gui-mau-cls/phieu'
export const SAMPLE_CREATE_PATH = `${SAMPLE_LIST_PATH}/tao-moi`
export const SAMPLE_UNITS_PATH = '/gui-mau-cls/don-vi'

export const sampleDetailPath = (id: string) => `${SAMPLE_LIST_PATH}/${id}`
export const sampleEditPath = (id: string) => `${SAMPLE_LIST_PATH}/${id}/sua`

/** Dùng phân hệ gửi mẫu: tài khoản đơn vị gửi mẫu (lập phiếu) và bệnh viện (xem, in, xuất; bộ phận nhận mẫu quản lý). */
export const SAMPLE_PERMISSIONS = [Permissions.SamplesRegister, Permissions.SamplesRead, Permissions.SamplesManage] as const

/** Phía bệnh viện: xem mọi đơn vị, danh mục đơn vị gửi mẫu. */
export const SAMPLE_HOSPITAL_PERMISSIONS = [Permissions.SamplesRead, Permissions.SamplesManage] as const
