/** Mục hướng dẫn khi trang không có mục riêng: phần chung. */
export const DEFAULT_HELP_TOPIC = '1'

/**
 * Phần hướng dẫn Gửi mẫu cận lâm sàng (quyết định 118). Tài khoản đơn vị gửi mẫu là người ngoài bệnh viện: trang Hỗ trợ chỉ hiện phần
 * này, phần viết đủ để tự dùng (đăng nhập, đổi mật khẩu, lập, in, xuất phiếu).
 */
export const SAMPLE_HELP_SECTION = '18'

/** Mục "Đăng nhập, đổi mật khẩu" của phần Gửi mẫu: mục hướng dẫn của trang Tài khoản của tôi với tài khoản đơn vị gửi mẫu. */
const SAMPLE_ACCOUNT_TOPIC = `${SAMPLE_HELP_SECTION}.1`

interface HelpTopic {
  /** Đường dẫn trang (khớp đúng đường dẫn, hoặc trang con khi có `child`). */
  path: string
  /** Mục hướng dẫn (số mục trong docs/huong-dan-su-dung.md). */
  topic: string
  /** Mục cho trang con (ví dụ chi tiết một phiếu dưới danh sách phiếu); không có thì trang con dùng `topic`. */
  child?: string
}

/**
 * Trang → mục hướng dẫn tương ứng. Chỉ dùng cho test (quyết định 140 bỏ nút Hướng dẫn ở thanh trên): kiểm tra trang nào cũng có mục
 * hướng dẫn riêng và ai mở được trang thì đọc được mục đó. Thêm trang mới, sửa số mục trong hướng dẫn thì sửa ở đây.
 */
export const HELP_TOPICS: readonly HelpTopic[] = [
  { path: '/', topic: '1.4' },
  { path: '/tai-khoan', topic: '1.5' },
  { path: '/phieu-dong-thuan', topic: '2.14', child: '2.6' },
  { path: '/phieu-dong-thuan/tao-moi', topic: '2.4' },
  { path: '/phieu-nhap-vien', topic: '2.17', child: '2.6' },
  { path: '/phieu-nhap-vien/tao-moi', topic: '2.17' },
  { path: '/duyet-thoi-gian-ky', topic: '1.13' },
  { path: '/nguoi-benh', topic: '2.1', child: '2.3' },
  { path: '/nguoi-benh/tiep-nhan', topic: '2.2' },
  { path: '/mau-phieu', topic: '5.1', child: '5.2' },
  { path: '/mau-phieu/noi-luu-tren-his', topic: '5.8' },
  { path: '/xuat-du-lieu', topic: '6.2' },
  { path: '/xuat-pdf', topic: '6.4' },
  { path: '/day-len-his', topic: '6.5' },
  { path: '/bao-cao', topic: '6.1' },
  { path: '/nhat-ky', topic: '7.1' },
  { path: '/quan-tri/nguoi-dung', topic: '8.1' },
  { path: '/quan-tri/vai-tro', topic: '8.3' },
  { path: '/quan-tri/khoa-phong', topic: '8.4' },
  { path: '/quan-tri/cau-hinh', topic: '8.5' },
  { path: '/quan-tri/bao-tri', topic: '8.7' },
  { path: '/quan-tri/thong-bao', topic: '8.9' },
  { path: '/quan-tri/tai-khoan-his', topic: '8.10' },
  { path: '/dieu-duong/bao-cao-khoa', topic: '9.1' },
  { path: '/dieu-duong/dashboard', topic: '9.6' },
  { path: '/dieu-duong/uy-quyen', topic: '9.7' },
  { path: '/quan-tri/kiem-thu', topic: '10.1' },
  { path: '/kiem-thu', topic: '10.2' },
  { path: '/noi-kiem/danh-muc', topic: '11.1' },
  { path: '/noi-kiem/so', topic: '11.2', child: '11.3' },
  { path: '/noi-kiem/dashboard', topic: '11.8' },
  { path: '/nhan-dinh-ngoai-tru', topic: '19.1', child: '19.4' },
  { path: '/nhan-dinh-ngoai-tru/lap-phieu', topic: '19.2' },
  { path: '/ket-qua-nguy-cap/khoa-bao', topic: '12.1' },
  { path: '/ket-qua-nguy-cap/ghi', topic: '12.2' },
  { path: '/ket-qua-nguy-cap/khoa-nhan', topic: '12.3' },
  { path: '/ket-qua-nguy-cap/ho-so', topic: '12.5' },
  { path: '/ket-qua-nguy-cap/so', topic: '12.8' },
  { path: '/ket-qua-nguy-cap/dashboard', topic: '12.9' },
  { path: '/ket-qua-nguy-cap/danh-muc', topic: '12.10' },
  { path: '/thiet-bi/tai-san', topic: '13.1' },
  // Trang mở khi quét tem QR của thiết bị.
  { path: '/thiet-bi/ma', topic: '13.1' },
  { path: '/thiet-bi/sua-chua', topic: '13.2' },
  { path: '/thiet-bi/bao-tri', topic: '13.3' },
  { path: '/thiet-bi/kiem-ke', topic: '13.4' },
  { path: '/thiet-bi/dieu-chuyen', topic: '13.5' },
  { path: '/thiet-bi/thanh-ly', topic: '13.6' },
  { path: '/thiet-bi/danh-muc', topic: '13.7' },
  { path: '/thiet-bi/kiem-dinh', topic: '13.8' },
  { path: '/thiet-bi/dashboard', topic: '13.9' },
  { path: '/thiet-bi/hao-mon', topic: '13.11' },
  { path: '/nghi-phep/don-cua-toi', topic: '14.1' },
  { path: '/cham-cong/cua-toi', topic: '15.1' },
  { path: '/cham-cong/lich-truc', topic: '15.9' },
  { path: '/cham-cong/lam-them-gio', topic: '15.10' },
  { path: '/cham-cong/thu-nhap-tang-them', topic: '15.11' },
  { path: '/cham-cong/bang', topic: '15.2' },
  { path: '/cham-cong/tong-hop', topic: '15.3' },
  { path: '/cham-cong/danh-muc', topic: '15.4' },
  { path: '/cham-cong/diem-danh', topic: '15.5' },
  { path: '/cham-cong/theo-doi-diem-danh', topic: '15.7' },
  { path: '/cham-cong/cai-dat-diem-danh', topic: '15.8' },
  { path: '/nghi-phep/duyet', topic: '14.2' },
  { path: '/nghi-phep/don', topic: '14.2' },
  { path: '/nghi-phep/phep-nam', topic: '14.3' },
  { path: '/phong-hop/cua-toi', topic: '16.1', child: '16.3' },
  { path: '/phong-hop/viec-sau-hop', topic: '16.12' },
  { path: '/phong-hop/cua-toi/tao-moi', topic: '16.2' },
  { path: '/phong-hop/lich-phong', topic: '16.4' },
  { path: '/phong-hop/diem-danh', topic: '16.7' },
  { path: '/phong-hop/duyet-phong', topic: '16.5' },
  { path: '/phong-hop/danh-muc', topic: '16.6' },
  { path: '/trinh-ky', topic: '17.1', child: '17.3' },
  { path: '/gui-mau-cls/phieu', topic: '18.3', child: '18.4' },
  { path: '/gui-mau-cls/phieu/tao-moi', topic: '18.2' },
  { path: '/gui-mau-cls/nhan-mau', topic: '18.7' },
  { path: '/gui-mau-cls/don-vi', topic: '18.8' },
]

/**
 * Mục hướng dẫn của trang đang mở: mục của đường dẫn dài nhất khớp (đúng đường dẫn, hoặc trang con của nó); trang không có mục riêng
 * dùng phần chung.
 */
export function helpTopicFor(pathname: string): string {
  let best: { length: number; topic: string } | null = null
  for (const entry of HELP_TOPICS) {
    const exact = pathname === entry.path
    const child = pathname.startsWith(`${entry.path}/`)
    if ((exact || child) && (best === null || entry.path.length > best.length)) {
      best = { length: entry.path.length, topic: exact ? entry.topic : (entry.child ?? entry.topic) }
    }
  }
  return best?.topic ?? DEFAULT_HELP_TOPIC
}

/**
 * Mục hướng dẫn của trang đang mở với tài khoản đơn vị gửi mẫu: luôn nằm trong phần Gửi mẫu cận lâm sàng (trang Tài khoản của tôi mở
 * mục đăng nhập, đổi mật khẩu; trang khác ngoài phân hệ mở đầu phần).
 */
export function sampleUnitHelpTopicFor(pathname: string): string {
  if (pathname === '/tai-khoan') {
    return SAMPLE_ACCOUNT_TOPIC
  }
  const topic = helpTopicFor(pathname)
  return topic.startsWith(`${SAMPLE_HELP_SECTION}.`) ? topic : SAMPLE_HELP_SECTION
}
