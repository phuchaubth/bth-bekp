/**
 * Tên phần mềm (quyết định 121). Phần mềm là nền tảng nhiều phân hệ (phiếu đồng thuận, báo cáo điều dưỡng, kết quả nguy cấp,
 * chấm công, phòng họp, thiết bị CNTT, gửi mẫu cận lâm sàng…): "Phiếu đồng thuận" chỉ còn là tên một phân hệ. Tên kỹ thuật trên
 * máy chủ (Application Pool ConsentApi, ConsentWeb, CSDL ConsentManagement, tài khoản SQL) không đổi.
 * index.html và public/manifest.json ghi cùng tên (installable.node.test.ts kiểm tra).
 */
export const APP_NAME = 'BTH-DOP'

/** Tên đầy đủ tiếng Anh. */
export const APP_NAME_EN = 'Digital Operations Platform'

/** Tên đầy đủ tiếng Việt (trang đăng nhập in hoa bằng CSS). */
export const APP_TAGLINE = 'Nền tảng quản trị và vận hành số bệnh viện'
