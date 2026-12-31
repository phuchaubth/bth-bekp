import type { ThemeConfig } from 'antd'

/** Màu chủ đạo xanh ngọc (phương án giao diện "bố cục C, màu A", 14/11/2026); chữ trắng trên nền này đạt 5:1. */
export const BRAND = '#0d7c74'

/** Nền trang: xám ngả xanh dương rất nhạt, để các thẻ trắng nổi lên (phương án giao diện 3, quyết định 73). */
export const PAGE_BG = '#f3f5f8'

/** Menu bên trái: xanh đậm (quyết định 73); chữ sáng của menu trên nền này đạt trên 10:1. */
export const SIDEBAR_BG = '#0f2741'

/** Chữ phụ: đạt 5:1 trên nền trang và nền trắng. */
export const TEXT_SECONDARY = '#5a6b7d'

/** Viền thẻ, đường kẻ của thanh trên. */
export const BORDER = '#e1e6ec'

/**
 * Viền ô nhập liệu (quyết định 166): xanh dương, đạt trên 3:1 trên nền trắng và nền trang (WCAG 1.4.11) nên thấy rõ trên màn hình
 * máy tính. Khác màu viền khi đang gõ (xanh ngọc) và khi báo lỗi (đỏ). Ô bị khóa giữ viền xám nhạt.
 */
export const FIELD_BORDER = '#4a7fb0'

const field = { colorBorder: FIELD_BORDER }

/** Mục đang chọn trong danh sách trên nền sáng (menu sáng, mục lục hướng dẫn): chữ đậm hơn xanh ngọc để đạt 6:1 trên nền nhạt. */
export const SELECTED_TEXT = '#0a635d'
export const SELECTED_BG = '#e3f2f0'

/** Nền cam của nút Xác nhận trên danh sách phiếu, lần lượt lúc thường, lúc rê chuột, lúc bấm: chữ trắng đạt từ 4,5:1. */
export const CONFIRM_ORANGE = ['#c74d00', '#ad4300', '#8f3700'] as const

/**
 * Nút Xác nhận trên danh sách phiếu (quyết định 199): nền cam để không lẫn với nút Chép thông tin viền xanh dương ngay trên nó. `key` cố
 * định để mọi dòng dùng chung một bộ màu, không tạo lại cho từng dòng.
 */
export const confirmButtonTheme: ThemeConfig = {
  cssVar: { key: 'confirm-button' },
  components: { Button: { colorPrimary: CONFIRM_ORANGE[0], colorPrimaryHover: CONFIRM_ORANGE[1], colorPrimaryActive: CONFIRM_ORANGE[2] } },
}

/**
 * Giao diện chủ đạo (quyết định 73, phương án 3 "Điều hành"): xanh ngọc trên nền sáng, menu bên trái xanh đậm, bo góc gọn,
 * font Be Vietnam Pro (đóng gói kèm ứng dụng, thiết kế cho tiếng Việt).
 */
export const appTheme: ThemeConfig = {
  token: {
    colorPrimary: BRAND,
    colorInfo: BRAND,
    colorLink: BRAND,
    colorSuccess: '#1d7a3a',
    // Nền và viền của thông báo thành công/cảnh báo: nhạt để chữ đen dễ đọc.
    colorSuccessBg: '#ebf6ee',
    colorSuccessBorder: '#b9dfc3',
    colorWarningBg: '#fff6e5',
    colorWarningBorder: '#f3d49a',
    colorInfoBg: '#e8f4f3',
    colorInfoBorder: '#b5dbd7',
    colorWarning: '#b26a00',
    colorBgLayout: PAGE_BG,
    colorBorderSecondary: BORDER,
    colorText: '#1b2a3a',
    colorTextSecondary: TEXT_SECONDARY,
    borderRadius: 6,
    borderRadiusLG: 8,
    controlHeight: 38,
    fontFamily: "'Be Vietnam Pro', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif",
  },
  components: {
    Layout: {
      headerBg: '#ffffff',
      headerHeight: 56,
      headerPadding: '0 24px',
      bodyBg: PAGE_BG,
      footerBg: PAGE_BG,
      siderBg: SIDEBAR_BG,
    },
    Menu: {
      // Menu sáng (danh sách vai trò, …).
      itemSelectedColor: SELECTED_TEXT,
      itemSelectedBg: SELECTED_BG,
      itemHoverColor: '#0b5f59',
      itemBorderRadius: 6,
      // Menu bên trái (nền xanh đậm): mục đang chọn nền xanh ngọc chữ trắng (5:1), mục khác chữ sáng (trên 10:1), nhóm
      // con nền đậm hơn một chút để thấy cấp.
      darkItemBg: SIDEBAR_BG,
      darkPopupBg: SIDEBAR_BG,
      darkSubMenuItemBg: '#0b2036',
      darkItemColor: '#c9d6e4',
      darkItemHoverBg: '#1b3b5e',
      darkItemHoverColor: '#ffffff',
      darkItemSelectedBg: BRAND,
      darkItemSelectedColor: '#ffffff',
      darkGroupTitleColor: '#8ea3bb',
    },
    // Chỉ đổi viền các ô nhập và ô chọn; nút, thẻ, bảng giữ viền chung.
    Input: field,
    InputNumber: field,
    Select: field,
    DatePicker: field,
    Checkbox: field,
    Radio: field,
    Card: {
      headerFontSize: 16,
    },
    Button: {
      fontWeight: 500,
      primaryShadow: 'none',
    },
  },
}
