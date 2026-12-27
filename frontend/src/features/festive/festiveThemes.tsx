import type { ReactNode } from 'react'

/**
 * Bộ màu và hình của từng dịp lễ (quyết định 159). Hình vẽ bằng SVG trong giao diện, không lấy từ nguồn ngoài. Màu menu đều đậm để chữ
 * menu vẫn đọc rõ (có test tương phản). Không đổi màu nút, màu cảnh báo, màu trạng thái: đỏ vẫn chỉ có nghĩa là khẩn.
 */
export interface FestiveTheme {
  /** Nền menu bên trái, nền nhóm con, nền mục đang chọn (chữ trắng). */
  sidebar: string
  sidebarDeep: string
  selected: string
  /** Nền dải chào mừng và trang đăng nhập, từ đậm sang nhạt. */
  from: string
  to: string
  greeting: string
  /** Hình chính và các hình nhỏ, khung vẽ 48 × 48. */
  main: ReactNode
  small: ReactNode[]
}

const petals = (n: number, fill: string, rx: number, ry: number, cy: number) =>
  Array.from({ length: n }, (_, i) => <ellipse key={i} cx="24" cy={cy} rx={rx} ry={ry} fill={fill} transform={`rotate(${(360 / n) * i} 24 24)`} />)

const flower = (petal: string, core: string) => (
  <>
    {petals(5, petal, 7.5, 9, 13)}
    <circle cx="24" cy="24" r="5" fill={core} />
    {petals(5, core, 0.8, 4, 17)}
  </>
)

const STAR = 'M24 5 29.6 17.6 43 19 33 28 35.8 41.4 24 34.6 12.2 41.4 15 28 5 19 18.4 17.6Z'
const star = (fill: string) => <path d={STAR} fill={fill} strokeLinejoin="round" />

const snowflake = (
  <g stroke="#ffffff" strokeWidth="2.6" strokeLinecap="round" fill="none">
    {[0, 60, 120, 180, 240, 300].map((a) => (
      <path key={a} d="M24 24V6M24 12l-4.5-4M24 12l4.5-4" transform={`rotate(${a} 24 24)`} />
    ))}
  </g>
)

const tree = (
  <>
    <rect x="21" y="39" width="6" height="6" rx="1" fill="#8a5a33" />
    <path d="M24 9 33 21H15Z M24 16 36 30H12Z M24 24 39 40H9Z" fill="#2fa866" />
    <path d="M17 21c5 3 9 3 14 0M14 30c7 4 13 4 20 0" stroke="#ffe08a" strokeWidth="1.8" fill="none" strokeLinecap="round" />
    <circle cx="20" cy="26" r="2" fill="#ff5a5f" />
    <circle cx="28" cy="35" r="2.2" fill="#ffd23f" />
    <circle cx="18" cy="36" r="2.2" fill="#6ecbff" />
    <circle cx="30" cy="27" r="1.8" fill="#ff8fb1" />
    <path d={STAR} fill="#ffd23f" transform="translate(17.5 2) scale(.27)" />
  </>
)

const gift = (
  <>
    <rect x="9" y="22" width="30" height="20" rx="2" fill="#e5383b" />
    <rect x="7" y="16" width="34" height="8" rx="2" fill="#ff5a5f" />
    <rect x="21" y="16" width="6" height="26" fill="#ffd23f" />
    <path d="M24 16c-3-9-13-8-10-2 1 2 6 2 10 2Zm0 0c3-9 13-8 10-2-1 2-6 2-10 2Z" fill="#ffd23f" />
  </>
)

const lantern = (
  <>
    <path d="M24 2v7M24 37v8M20 38v6M28 38v6" stroke="#ffcf5c" strokeWidth="2" strokeLinecap="round" />
    <ellipse cx="24" cy="23" rx="16" ry="13" fill="#ff4d3d" />
    <path d="M24 10v26M16 12c-5 7-5 15 0 22M32 12c5 7 5 15 0 22" stroke="#ffb199" strokeWidth="1.6" fill="none" />
    <rect x="16" y="8" width="16" height="4" rx="2" fill="#ffcf5c" />
    <rect x="16" y="34" width="16" height="4" rx="2" fill="#ffcf5c" />
  </>
)

/** Bánh chưng xanh. */
const banhChung = (
  <>
    <rect x="7" y="7" width="34" height="34" rx="5" fill="#3f8f3a" />
    <rect x="10" y="10" width="28" height="28" rx="3" fill="#57ad4e" />
    <path d="M18 7v34M30 7v34M7 18h34M7 30h34" stroke="#f3e2ab" strokeWidth="2.4" />
  </>
)

const heart = (fill: string) => <path d="M24 41C8 30 5 21 8 14c3-7 12-7 16 1 4-8 13-8 16-1 3 7 0 16-16 27Z" fill={fill} />

const stethoscope = (
  <>
    {heart('#ff6b81')}
    <path d="M14 8v9a7 7 0 0 0 14 0V8M21 24v6a8 8 0 0 0 16 0v-3" stroke="#12384a" strokeWidth="3" fill="none" strokeLinecap="round" />
    <circle cx="37" cy="24" r="4" fill="#e8f1f5" stroke="#12384a" strokeWidth="2" />
  </>
)

const heartbeat = (
  <>
    {heart('#ffffff')}
    <path d="M10 24h8l3-7 5 13 3-6h9" stroke="#e5476b" strokeWidth="2.6" fill="none" strokeLinecap="round" strokeLinejoin="round" />
  </>
)

/** Mũ điều dưỡng có hình trái tim (không dùng biểu trưng chữ thập đỏ). */
const nurseCap = (
  <>
    <path d="M5 17C16 8 32 8 43 17l-4 20H9Z" fill="#ffffff" />
    <path d="M9 37h30l1-5H8Z" fill="#9ed8f0" />
    <g transform="translate(15.5 13) scale(.36)">{heart('#ff5a7a')}</g>
  </>
)

const rose = (
  <>
    <path d="M24 26v19M24 38c5-1 8-4 9-8-5 0-8 3-9 8Zm0-3c-5-1-8-3-9-7 5 0 8 2 9 7Z" stroke="#3aa35b" strokeWidth="2" fill="#4cbf70" />
    <circle cx="24" cy="16" r="12" fill="#e8315b" />
    <path d="M24 8c6 0 8 5 6 9s-10 5-12 1 2-7 5-6 3 4 1 5M13 18c1 6 8 9 14 7" stroke="#ffb3c6" strokeWidth="2" fill="none" strokeLinecap="round" />
  </>
)

const lotus = (
  <>
    <path d="M24 8c7 7 8 18 0 28-8-10-7-21 0-28Z" fill="#ff9ec0" />
    <path d="M12 13c8 3 12 12 12 23C13 34 9 24 12 13ZM36 13c-8 3-12 12-12 23 11-2 15-12 12-23Z" fill="#ff7cab" />
    <path d="M3 22c10-1 18 4 21 14C13 39 5 33 3 22ZM45 22c-10-1-18 4-21 14 11 3 19-3 21-14Z" fill="#ff5f97" />
    <path d="M10 40c9 3 19 3 28 0" stroke="#6fd08c" strokeWidth="3" fill="none" strokeLinecap="round" />
  </>
)

const flag = (
  <>
    <path d="M8 5v39" stroke="#f3e2ab" strokeWidth="3" strokeLinecap="round" />
    <path d="M10 8c10-4 18 4 32 0v24c-14 4-22-4-32 0Z" fill="#e1251b" />
    <path d={STAR} fill="#ffde00" transform="translate(16.5 10.5) scale(.4)" />
  </>
)

const dove = (
  <path d="M5 22c8 1 11-1 14-6 2-6 8-12 17-12-1 6-3 9-6 12 5-1 8 0 11 3l-6 2c-2 11-10 17-22 15l-7 6 1-9C5 31 4 27 5 22Z" fill="#ffffff" />
)

/** Đèn ông sao. */
const starLantern = (
  <>
    <circle cx="24" cy="24" r="20" fill="none" stroke="#ffd23f" strokeWidth="2.4" />
    {star('#ff4d3d')}
    <path d="M24 5v29.6M5 19l30.8 22.4M43 19 12.2 41.4M24 24 33 28M24 24l-9 4" stroke="#ffd23f" strokeWidth="1.2" />
    <circle cx="24" cy="25" r="5" fill="#ffe89a" />
  </>
)

const moon = (
  <>
    <circle cx="24" cy="24" r="18" fill="#ffe89a" />
    <circle cx="17" cy="18" r="3.5" fill="#f6d46b" />
    <circle cx="30" cy="29" r="4.5" fill="#f6d46b" />
    <circle cx="29" cy="15" r="2" fill="#f6d46b" />
  </>
)

const moonCake = (
  <>
    {petals(8, '#c97b2d', 7, 7, 10)}
    <circle cx="24" cy="24" r="15" fill="#e09a45" />
    <g transform="translate(12 12) scale(.5)">{flower('#c97b2d', '#f4c477')}</g>
  </>
)

/** Mặt trống đồng: ngôi sao nhiều cánh, vành hoa văn. */
const bronzeDrum = (
  <>
    <circle cx="24" cy="24" r="21" fill="#8a4f16" />
    <circle cx="24" cy="24" r="19" fill="#e3ab4f" />
    <circle cx="24" cy="24" r="16" fill="none" stroke="#8a4f16" strokeWidth="2.6" strokeDasharray="2.2 2" />
    <circle cx="24" cy="24" r="12.5" fill="none" stroke="#8a4f16" strokeWidth="1.2" />
    {Array.from({ length: 12 }, (_, i) => (
      <path key={i} d="M22 22 24 13.5 26 22Z" fill="#8a4f16" transform={`rotate(${i * 30} 24 24)`} />
    ))}
    <circle cx="24" cy="24" r="4" fill="#ffe3a3" />
  </>
)

/** Nón lá. */
const conicalHat = (
  <>
    <path d="M14 30c-1 7 0 12 3 14M34 30c1 7 0 12-3 14" stroke="#ff7cab" strokeWidth="2.4" fill="none" strokeLinecap="round" />
    <path d="M24 8 45 31c-12 6-30 6-42 0Z" fill="#f6dfa4" />
    <path d="M18.5 14.5c4 2 7 2 11 0M13 20.5c8 3.5 14 3.5 22 0M8 26c11 4.5 21 4.5 32 0" stroke="#c99a45" strokeWidth="1.6" fill="none" />
  </>
)

const firework = (a: string, b: string) => (
  <g strokeLinecap="round" strokeWidth="2.8">
    {Array.from({ length: 12 }, (_, i) => (
      <path key={i} d={i % 2 ? 'M24 14V9' : 'M24 15V4'} stroke={i % 2 ? b : a} transform={`rotate(${i * 30} 24 24)`} />
    ))}
    <circle cx="24" cy="24" r="3" fill={b} />
  </g>
)

const cake = (
  <>
    <path d="M24 4c3 4 3 6 0 8-3-2-3-4 0-8Z" fill="#ffb02e" />
    <rect x="22.5" y="11" width="3" height="9" rx="1" fill="#6ecbff" />
    <rect x="12" y="20" width="24" height="10" rx="2" fill="#fff3d6" />
    <path d="M12 24c4 4 8 4 12 0 4 4 8 4 12 0v-2a2 2 0 0 0-2-2H14a2 2 0 0 0-2 2Z" fill="#ff8fb1" />
    <rect x="6" y="30" width="36" height="13" rx="2" fill="#fff3d6" />
    <path d="M6 35c4 4 8 4 12 0 4 4 8 4 12 0 4 4 8 4 12 0v-3a2 2 0 0 0-2-2H8a2 2 0 0 0-2 2Z" fill="#ffc94d" />
  </>
)

const confetti = (a: string, b: string, c: string) => (
  <>
    <rect x="8" y="10" width="9" height="5" rx="1" fill={a} transform="rotate(25 12 12)" />
    <circle cx="33" cy="13" r="4" fill={b} />
    <rect x="28" y="29" width="10" height="5" rx="1" fill={c} transform="rotate(-35 33 31)" />
    <path d="M11 34c3-5 5 3 8-2" stroke={b} strokeWidth="3" fill="none" strokeLinecap="round" />
  </>
)

export const FESTIVE_THEMES: Record<string, FestiveTheme> = {
  'thanh-lap': {
    sidebar: '#0b3d3a', sidebarDeep: '#072e2c', selected: '#96660a', from: '#0a5550', to: '#b07a14',
    greeting: 'Mừng kỷ niệm ngày thành lập bệnh viện', main: cake, small: [firework('#ffd23f', '#ffffff'), confetti('#ffd23f', '#6ecbff', '#ff8fb1')],
  },
  'tet-duong': {
    sidebar: '#1c1b4b', sidebarDeep: '#13123a', selected: '#6d3fc4', from: '#1c1b4b', to: '#6d3fc4',
    greeting: 'Chúc mừng năm mới', main: firework('#ffd23f', '#ff8fb1'), small: [firework('#6ecbff', '#ffffff'), star('#ffd23f'), confetti('#ff8fb1', '#ffd23f', '#6ecbff')],
  },
  tet: {
    sidebar: '#5c1015', sidebarDeep: '#470b10', selected: '#b3541e', from: '#8f1018', to: '#d1481f',
    greeting: 'Chúc mừng năm mới, an khang thịnh vượng', main: lantern, small: [flower('#ffd23f', '#e0790b'), flower('#ff9ec0', '#d6336c'), banhChung],
  },
  'thay-thuoc': {
    sidebar: '#0b3a4a', sidebarDeep: '#072b38', selected: '#0f7d8c', from: '#0b4a5e', to: '#14919b',
    greeting: 'Chúc mừng Ngày Thầy thuốc Việt Nam 27/2', main: stethoscope, small: [heartbeat, flower('#ffffff', '#ffd23f'), heart('#ff8fa3')],
  },
  'phu-nu-83': {
    sidebar: '#561436', sidebarDeep: '#430e29', selected: '#b83271', from: '#7d1d4f', to: '#cf4a86',
    greeting: 'Chúc mừng ngày Quốc tế Phụ nữ 8/3', main: rose, small: [flower('#ffc2d6', '#ffd23f'), heart('#ffb3c6'), flower('#ffffff', '#ff8fb1')],
  },
  'thong-nhat': {
    sidebar: '#5a1212', sidebarDeep: '#450c0c', selected: '#a8541a', from: '#9a1414', to: '#cf5a1c',
    greeting: 'Chào mừng 30/4 và Quốc tế Lao động 1/5', main: flag, small: [dove, star('#ffde00')],
  },
  'dieu-duong': {
    sidebar: '#123a5e', sidebarDeep: '#0c2c49', selected: '#2874b8', from: '#17507f', to: '#4a86c5',
    greeting: 'Chúc mừng Ngày Quốc tế Điều dưỡng 12/5', main: nurseCap, small: [heart('#ff8fa3'), flower('#ffffff', '#ffd23f'), heartbeat],
  },
  'quoc-khanh': {
    sidebar: '#5a1212', sidebarDeep: '#450c0c', selected: '#a8541a', from: '#a3120f', to: '#d43a1a',
    greeting: 'Chào mừng Quốc khánh 2/9', main: flag, small: [star('#ffde00'), firework('#ffde00', '#ffffff')],
  },
  'trung-thu': {
    sidebar: '#1d2358', sidebarDeep: '#141944', selected: '#a35a12', from: '#1d2358', to: '#8a4a9c',
    greeting: 'Vui Tết Trung thu', main: starLantern, small: [moonCake, moon, star('#ffe89a')],
  },
  'phu-nu-vn': {
    sidebar: '#4a1a52', sidebarDeep: '#39123f', selected: '#a53f97', from: '#6a2272', to: '#c2508f',
    greeting: 'Chúc mừng ngày Phụ nữ Việt Nam 20/10', main: lotus, small: [flower('#ffc2d6', '#ffd23f'), heart('#ff9ec0')],
  },
  'van-hoa': {
    sidebar: '#4a2410', sidebarDeep: '#381a0b', selected: '#a3591a', from: '#6b2f10', to: '#b06a22',
    greeting: 'Chào mừng Ngày Văn hóa Việt Nam 24/11', main: bronzeDrum, small: [conicalHat, lotus, lantern],
  },
  'giang-sinh': {
    sidebar: '#0d3b2a', sidebarDeep: '#082c1f', selected: '#b3262e', from: '#0d4a33', to: '#a3262e',
    greeting: 'Chúc mừng Giáng sinh an lành', main: tree, small: [snowflake, gift, star('#ffd23f')],
  },
}

export function greetingOf(theme: FestiveTheme, years: number | null): string {
  return years ? `Mừng kỷ niệm ${years} năm ngày thành lập bệnh viện` : theme.greeting
}

export const festiveBackground = (theme: FestiveTheme) => `linear-gradient(120deg, ${theme.from} 0%, ${theme.to} 100%)`
