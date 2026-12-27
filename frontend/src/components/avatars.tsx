import type { ReactNode } from 'react'

/**
 * Bộ hình đại diện vẽ sẵn (quyết định 157): không dùng ảnh người thật. Tự vẽ bằng SVG nên không tải file, không vướng bản quyền. Mã được lưu
 * ở máy chủ (`User.AvatarCode`): không đổi mã đã có; thêm hình thì thêm mã mới, dạng `nam-13`, `thu-13` (2–5 chữ thường, gạch nối, 2 số).
 */
export interface Avatar {
  code: string
  label: string
  background: string
  /** Con vật: vẽ trọn hình, không dùng khuôn mặt người. */
  animal?: ReactNode
  skin?: string
  shirt?: string
  /** Vẽ sau đầu: tóc dài, búi tóc, mũ phi hành gia. */
  back?: ReactNode
  eyes?: ReactNode
  mouth?: ReactNode
  /** Vẽ trên mặt: tóc, kính, mũ, phụ kiện. */
  front?: ReactNode
}

export const INK = '#2b2230'
const line = { fill: 'none', stroke: INK, strokeWidth: 1.6, strokeLinecap: 'round' as const }

const happy = <path {...line} d="M24 31.5q2.5-3.5 5 0M35 31.5q2.5-3.5 5 0" />
const wink = (
  <>
    <circle cx="26.5" cy="31" r="1.9" fill={INK} />
    <path {...line} d="M35 31.500q2.5-3 5 0" />
  </>
)
const smile = <path {...line} d="M27.5 37.500q4.5 4 9 0" />
const grin = (
  <>
    <path d="M26 36.500h12q-1 7-6 7t-6-7z" fill="#8f2436" />
    <path d="M27 36.500h10v2h-10z" fill="#fff" />
  </>
)
const tongue = (
  <>
    <path {...line} d="M26.5 37q5.5 3.5 11 0" />
    <path d="M31 39h5v3.500a2.5 2.5 0 0 1-5 0z" fill="#f0647c" />
  </>
)
const oh = <ellipse cx="32" cy="39" rx="2.2" ry="2.8" fill="#8f2436" />

const roundGlasses = (
  <g fill="#ffffff" fillOpacity=".35" stroke={INK} strokeWidth="1.5">
    <circle cx="26" cy="31" r="4.6" />
    <circle cx="38" cy="31" r="4.6" />
    <path d="M30.6 31h2.8" />
  </g>
)
const sunglasses = <path d="M19.5 28h25v2.500q-.5 5-5.5 5t-6-5h-2q-1 5-6 5t-5.5-5z" fill="#1c1c28" />
const stethoscope = (
  <>
    <path d="M24 47v6q0 5 5 5t5-5M40 47v5" fill="none" stroke="#33475b" strokeWidth="1.8" strokeLinecap="round" />
    <circle cx="40" cy="54" r="2.6" fill="#8fa3b5" stroke="#33475b" strokeWidth="1.2" />
  </>
)
const headphones = (color: string) => (
  <>
    <path d="M17 30q0-16 15-16t15 16" fill="none" stroke={color} strokeWidth="3" />
    <rect x="14" y="27" width="6" height="10" rx="3" fill={color} />
    <rect x="44" y="27" width="6" height="10" rx="3" fill={color} />
  </>
)
const leafHat = (
  <>
    <path d="M32 5 8 24q24 7 48 0z" fill="#ecd08a" />
    <path d="M20 14.500q12 4 24 0M14 19.500q18 5.5 36 0" fill="none" stroke="#c9a550" strokeWidth="1.2" />
  </>
)
const astronautBack = <circle cx="32" cy="29" r="22" fill="#e9eef5" />
const astronautFront = (accent: string) => (
  <>
    <circle cx="32" cy="30" r="17.5" fill="#bfe3ff" fillOpacity=".25" stroke="#aab8c8" strokeWidth="3" />
    <path d="M21 22q3-6 9-7" fill="none" stroke="#fff" strokeWidth="2.2" strokeLinecap="round" />
    <rect x="28" y="52" width="8" height="6" rx="1.5" fill={accent} />
  </>
)
const shortHair = (color: string) => <path d="M18 30q-2-16 14-16t14 16q-2-6-5-8-8 3-18 0-4 2-5 8z" fill={color} />
const fringe = (color: string) => <path d="M18.5 30q-2-16.5 13.5-16.500T45.5 30q-1.5-5-4.5-7-10 1-13-3-3 6-9.5 10z" fill={color} />
const longBack = (color: string) => <path d="M15 52q-1-20 1-27 3-13 16-13t16 13q2 7 1 27z" fill={color} />
const heroMask = (color: string) => <path d="M18.5 27.500q6.5-2.5 13.5 0 7-2.5 13.5 0 0 9-6.5 9-5 0-7-4-2 4-7 4-6.5 0-6.5-9z" fill={color} />
const heroEyes = (
  <g fill="#fff">
    <ellipse cx="26.5" cy="31" rx="3" ry="2.3" />
    <ellipse cx="37.5" cy="31" rx="3" ry="2.3" />
    <circle cx="27" cy="31" r="1.3" fill={INK} />
    <circle cx="37" cy="31" r="1.3" fill={INK} />
  </g>
)

const MALE: Avatar[] = [
  { code: 'nam-01', label: 'Bác sĩ đeo kính', background: '#bfe6df', shirt: '#ffffff', mouth: grin, front: <>{shortHair('#2a2024')}{roundGlasses}{stethoscope}</> },
  {
    code: 'nam-02', label: 'Phẫu thuật viên', background: '#cfe3ff', skin: '#e9b48c', shirt: '#2f9e8f', eyes: happy, mouth: grin,
    front: (
      <>
        <path d="M17.5 26q-1-15 14.5-15t14.5 15q-14.5-4-29 0z" fill="#2f9e8f" />
        <path d="M46 24l6-3-1 7z" fill="#23786d" />
        <path d="M24 17l3 3m0-3-3 3M36 15l3 3m0-3-3 3" stroke="#bff0e8" strokeWidth="1.3" />
      </>
    ),
  },
  {
    code: 'nam-03', label: 'Tóc xoăn', background: '#ffe0b8', skin: '#d99c70', shirt: '#e4572e', mouth: smile,
    front: (
      <g fill="#3a2418">
        {[[19, 24], [22, 18], [28, 14.5], [35, 14.5], [41, 18], [45, 24], [32, 19], [26, 20.5], [38, 20.5]].map(([x, y]) => (
          <circle key={`${x}-${y}`} cx={x} cy={y} r="5" />
        ))}
      </g>
    ),
  },
  {
    code: 'nam-04', label: 'Ria mép', background: '#e6d9f7', shirt: '#5a4fcf', mouth: null,
    front: (
      <>
        {shortHair('#5b3a1e')}
        <path d="M32 36.500q-3-2.5-6 0-3 2-6-.5 1 5.5 6 5.5 4 0 6-2.5 2 2.5 6 2.5 5 0 6-5.5-3 2.5-6 .5-3-2.5-6 0z" fill="#5b3a1e" />
        <path d="M22 26.500l6-1.500M42 26.500l-6-1.5" {...line} strokeWidth="2.2" />
      </>
    ),
  },
  {
    code: 'nam-05', label: 'Râu quai nón', background: '#d6ecc4', skin: '#f0bd94', shirt: '#b8433b', eyes: happy, mouth: null,
    front: (
      <>
        <path d="M18.5 32q2 4 7 3 6.5-2 13 0 5 1 7-3-.5 17-13.5 17T18.5 32z" fill="#8a4a20" />
        <path d="M27 40q5 4 10 0z" fill="#fff" />
        {shortHair('#8a4a20')}
      </>
    ),
  },
  { code: 'nam-06', label: 'Siêu nhân', background: '#ffd2d2', shirt: '#d62839', back: <path d="M14 64q-2-14 8-18h20q10 4 8 18z" fill="#1d3f8f" />, eyes: null, mouth: grin, front: <>{shortHair('#22222e')}{heroMask('#1d3f8f')}{heroEyes}<path d="M32 50l5 3-5 7-5-7z" fill="#ffd23f" /></> },
  { code: 'nam-07', label: 'Đội nón lá', background: '#c8ecd0', skin: '#d99c70', shirt: '#6b4f3a', mouth: grin, front: leafHat },
  { code: 'nam-08', label: 'Nghe nhạc', background: '#ffe89a', shirt: '#22333b', mouth: smile, front: <>{fringe('#1f1f2b')}{sunglasses}{headphones('#ef476f')}</> },
  { code: 'nam-09', label: 'Phi hành gia', background: '#2d3561', shirt: '#e9eef5', back: astronautBack, mouth: oh, front: <>{shortHair('#3a2418')}{astronautFront('#ef476f')}</> },
  {
    code: 'nam-10', label: 'Đầu bếp', background: '#ffd9c2', shirt: '#ffffff', eyes: wink, mouth: smile,
    front: (
      <>
        <path d="M20 24V15q-6-1-5-6.500T22 5q3-4 10-4t10 4q6-1 7 3.500T44 15v9q-12-3-24 0z" fill="#ffffff" stroke="#d8dee6" />
        <path d="M27 47l5 3 5-3v6l-5-3-5 3z" fill="#e63946" />
      </>
    ),
  },
  { code: 'nam-11', label: 'Tóc dựng lè lưỡi', background: '#c9f0ff', shirt: '#ff9f1c', eyes: wink, mouth: tongue, front: <path d="M18 29l-2-10 6 3 1-10 6 7 4-10 4 9 6-6 0 9 5-2-2 10q-4-6-7-6-7 2-14 0-4 1-7 6z" fill="#6a4c93" /> },
  { code: 'nam-12', label: 'Đầu trọc vui tính', background: '#f6d5ec', skin: '#f0bd94', shirt: '#118ab2', eyes: happy, mouth: grin, front: <><path d="M32 15.500q-1-5 3-6M33 15.500q2-4 5-3" {...line} /><path d="M24 20q2-2.5 5-3" stroke="#fff" strokeWidth="2" strokeLinecap="round" fill="none" /></> },
]

const FEMALE: Avatar[] = [
  { code: 'nu-01', label: 'Bác sĩ tóc dài', background: '#ffd9e6', shirt: '#ffffff', back: longBack('#3a2024'), mouth: grin, front: <>{fringe('#3a2024')}{stethoscope}</> },
  {
    code: 'nu-02', label: 'Điều dưỡng', background: '#c9e8ff', shirt: '#5ab0e0', back: <circle cx="32" cy="14" r="7" fill="#4a2c20" />, eyes: happy, mouth: smile,
    front: (
      <>
        {fringe('#4a2c20')}
        <path d="M20 19q12-6 24 0l1-9q-13-5-26 0z" fill="#ffffff" stroke="#c4d3e0" />
        <path d="M32 16l-3.6-3.6a2.1 2.1 0 0 1 3.6-2.6 2.1 2.1 0 0 1 3.6 2.6z" fill="#e63946" />
      </>
    ),
  },
  { code: 'nu-03', label: 'Hai búi tóc', background: '#fff0a8', shirt: '#ef476f', back: <g fill="#2a2024"><circle cx="18" cy="15" r="7.5" /><circle cx="46" cy="15" r="7.5" /></g>, mouth: grin, front: <>{fringe('#2a2024')}<g fill="#ef476f"><circle cx="21" cy="19" r="2" /><circle cx="43" cy="19" r="2" /></g></> },
  { code: 'nu-04', label: 'Đuôi ngựa đeo kính', background: '#dccff8', shirt: '#7048c8', back: <path d="M42 12q15 0 13 17-1 9-7 12 2-14-8-20z" fill="#7a3e1d" />, mouth: smile, front: <>{shortHair('#7a3e1d')}{roundGlasses}</> },
  { code: 'nu-05', label: 'Tóc ngắn mái bằng', background: '#c4efe0', shirt: '#f4a259', back: <path d="M16 40q-2-27 16-27t16 27z" fill="#1f1f2b" />, eyes: wink, mouth: tongue, front: <path d="M18.5 28q-1-14.5 13.5-14.500T45.5 28q-13.5-3-27 0z" fill="#1f1f2b" /> },
  { code: 'nu-06', label: 'Nữ siêu nhân', background: '#cfd8ff', shirt: '#7b2cbf', back: <>{longBack('#a4341f')}<path d="M12 64q0-14 10-18h20q10 4 10 18z" fill="#f72585" /></>, eyes: null, mouth: grin, front: <>{fringe('#a4341f')}{heroMask('#f72585')}{heroEyes}<path d="M32 50l1.7 3.3 3.7.5-2.7 2.6.6 3.7-3.3-1.8-3.3 1.8.6-3.7-2.7-2.6 3.7-.5z" fill="#ffd23f" /></> },
  { code: 'nu-07', label: 'Cô gái nón lá', background: '#ffe3c4', shirt: '#8e44ad', back: longBack('#241a1e'), eyes: happy, mouth: smile, front: <>{leafHat}<path d="M19 25q0 22 13 23 13-1 13-23" fill="none" stroke="#f06292" strokeWidth="1.6" /></> },
  { code: 'nu-08', label: 'Cô gái nghe nhạc', background: '#b9f3ee', skin: '#e9b48c', shirt: '#ffca3a', back: longBack('#d9608f'), eyes: happy, mouth: grin, front: <>{fringe('#d9608f')}{headphones('#5e60ce')}</> },
  { code: 'nu-09', label: 'Nữ phi hành gia', background: '#3d2c5e', shirt: '#e9eef5', back: astronautBack, eyes: happy, mouth: grin, front: <>{fringe('#5b2c1a')}{astronautFront('#4cc9f0')}</> },
  { code: 'nu-10', label: 'Công chúa', background: '#fbd0f3', shirt: '#f06292', back: longBack('#e0a030'), mouth: smile, front: <>{fringe('#e0a030')}<path d="M21 17l-1-10 6 4 6-7 6 7 6-4-1 10q-11-3-22 0z" fill="#ffd23f" stroke="#d99e0b" /><circle cx="32" cy="12" r="1.8" fill="#e63946" /></> },
  {
    code: 'nu-11', label: 'Tóc xoăn cài hoa', background: '#d3f2b8', skin: '#d99c70', shirt: '#e76f51', mouth: grin,
    back: <g fill="#3a1f14">{[[16, 25], [14, 34], [17, 42], [48, 25], [50, 34], [47, 42], [22, 16], [32, 13], [42, 16]].map(([x, y]) => <circle key={`${x}-${y}`} cx={x} cy={y} r="7" />)}</g>,
    front: (
      <>
        {fringe('#3a1f14')}
        <g fill="#ff5d8f"><circle cx="43" cy="16" r="2.8" /><circle cx="47" cy="19" r="2.8" /><circle cx="45.5" cy="23.5" r="2.8" /><circle cx="40.5" cy="23.5" r="2.8" /><circle cx="39" cy="19" r="2.8" /></g>
        <circle cx="43" cy="20" r="2.6" fill="#ffd23f" />
      </>
    ),
  },
  {
    code: 'nu-12', label: 'Tai mèo', background: '#ffe1cc', shirt: '#4a4e69', back: longBack('#4a4e69'), eyes: wink,
    mouth: <path {...line} d="M27 37q2.5 3 5 0 2.5 3 5 0" />,
    front: (
      <>
        {fringe('#4a4e69')}
        <path d="M18 20l0-14 11 8zM46 20l0-14-11 8z" fill="#4a4e69" />
        <path d="M20.5 15l0-5 4.5 3.500zM43.5 15l0-5-4.5 3.500z" fill="#ff9eb5" />
        <path d="M15 34l6 1M15 39l6-1M49 34l-6 1M49 39l-6-1" {...line} strokeWidth="1.1" />
      </>
    ),
  },
]

/** Mắt tròn long lanh của con vật. */
const petEyes = (y = 31, gap = 8) => (
  <>
    <g fill={INK}>
      <circle cx={32 - gap} cy={y} r="2.8" />
      <circle cx={32 + gap} cy={y} r="2.8" />
    </g>
    <g fill="#fff">
      <circle cx={33 - gap} cy={y - 1} r="1" />
      <circle cx={33 + gap} cy={y - 1} r="1" />
    </g>
  </>
)
const blush = (y = 38, gap = 13) => (
  <g fill="#ff7f8f" fillOpacity=".55">
    <circle cx={32 - gap} cy={y} r="3" />
    <circle cx={32 + gap} cy={y} r="3" />
  </g>
)
const catMouth = (y: number) => <path {...line} d={`M27 ${y}q2.5 3 5 0 2.5 3 5 0`} />
const whiskers = <path {...line} strokeWidth="1.1" d="M12 35l7 1.500M12 41l7-1.500M52 35l-7 1.500M52 41l-7-1.5" />

const ZODIAC: Avatar[] = [
  {
    code: 'giap-01', label: 'Tý (chuột)', background: '#d9e4f5',
    animal: (
      <>
        <g fill="#9aa5b8"><circle cx="16" cy="19" r="10" /><circle cx="48" cy="19" r="10" /></g>
        <g fill="#ffc2cf"><circle cx="16" cy="19" r="6" /><circle cx="48" cy="19" r="6" /></g>
        <path d="M32 16q18 0 18 18 0 9-18 19-18-10-18-19 0-18 18-18z" fill="#b4bece" />
        {petEyes(32)}{blush(40, 12)}{whiskers}
        <circle cx="32" cy="41" r="2.8" fill="#f0647c" />
        <path d="M29.5 46h5v5h-5z" fill="#fff" stroke={INK} strokeWidth="1" />
        <path d="M32 46v5" stroke={INK} strokeWidth="1" />
      </>
    ),
  },
  {
    code: 'giap-02', label: 'Sửu (trâu)', background: '#cdeac0',
    animal: (
      <g transform="translate(4.5 7) scale(.86)">
        <path d="M17 24Q3 22 7 6q3 9 14 11zM47 24q14-2 10-18-3 9-14 11z" fill="#f3e3c3" stroke="#cdb58a" />
        <path d="M14 29q-8-1-9 5 6 4 11 1zM50 29q8-1 9 5-6 4-11 1z" fill="#4d5568" />
        <path d="M32 14q17 0 16 18-1 22-16 22T16 32q-1-18 16-18z" fill="#5d667b" />
        <path d="M26 14q6 7 12 0l-2 9-4-3-4 3z" fill="#3b4254" />
        <ellipse cx="32" cy="45" rx="13" ry="9" fill="#d8b9ae" />
        {petEyes(30, 8.5)}
        <g fill={INK}><ellipse cx="27" cy="43" rx="1.8" ry="2.2" /><ellipse cx="37" cy="43" rx="1.8" ry="2.2" /></g>
        <path {...line} d="M28 49q4 3 8 0" />
        <circle cx="32" cy="46" r="3.5" fill="none" stroke="#e8b321" strokeWidth="1.8" />
      </g>
    ),
  },
  {
    code: 'giap-03', label: 'Dần (cọp)', background: '#c8eef5',
    animal: (
      <>
        <g fill="#f59a23"><circle cx="17" cy="18" r="7.5" /><circle cx="47" cy="18" r="7.5" /></g>
        <g fill="#ffe1bd"><circle cx="17" cy="18" r="4" /><circle cx="47" cy="18" r="4" /></g>
        <circle cx="32" cy="34" r="20" fill="#ffab3d" />
        <path d="M26 14.500h3l-1 6zM30.5 14h3L32 23zM35 14.500h3l-2 6zM12.3 31l8 1.5-8 2zM13 38l7-.5-6 4zM51.7 31l-8 1.5 8 2zM51 38l-7-.5 6 4z" fill={INK} />
        <g fill="#fff4e0"><circle cx="27" cy="42" r="6.5" /><circle cx="37" cy="42" r="6.5" /></g>
        {petEyes(31)}
        <path d="M29 37.500h6l-3 3z" fill="#e8566f" />
        {catMouth(41.5)}
        <path d="M27.5 43.500l1.5 3 1.3-2.500zM36.5 43.500l-1.5 3-1.3-2.500z" fill="#fff" stroke={INK} strokeWidth=".6" />
      </>
    ),
  },
  {
    code: 'giap-04', label: 'Mão (mèo)', background: '#ffd9e6',
    animal: (
      <>
        <path d="M14 30V8l14 9zM50 30V8l-14 9z" fill="#fff" />
        <path d="M17 21v-8l7 5zM47 21v-8l-7 5z" fill="#ffaabf" />
        <ellipse cx="32" cy="34" rx="20" ry="18" fill="#fff" />
        <path d="M32 16q18-1 20 17-12 1-14-7-1-6-6-10z" fill="#f2a65a" />
        {petEyes(33)}{blush(40, 13)}{whiskers}
        <path d="M30 38h4l-2 2.500z" fill="#f0647c" />
        {catMouth(41)}
        <path d="M18 50q14 7 28 0" fill="none" stroke="#e63946" strokeWidth="3" />
        <circle cx="32" cy="55" r="3.5" fill="#ffd23f" stroke="#d99e0b" />
      </>
    ),
  },
  {
    code: 'giap-05', label: 'Thìn (rồng)', background: '#ffe8a3',
    animal: (
      <g transform="translate(4.5 7) scale(.86)">
        <path d="M22 17q-9-3-8-13 4 5 8 4 2 4 5 7zM42 17q9-3 8-13-4 5-8 4-2 4-5 7z" fill="#f4b41a" />
        <path d="M15 26l-9-4 3 8-6 4 7 3-2 8 9-4zM49 26l9-4-3 8 6 4-7 3 2 8-9-4z" fill="#e4572e" />
        <path d="M32 12q17 0 17 18 0 10-4 14-4 10-13 10t-13-10q-4-4-4-14 0-18 17-18z" fill="#35b27a" />
        <path d="M32 10l4 7-4 5-4-5z" fill="#e4572e" />
        <ellipse cx="32" cy="43" rx="13" ry="8.5" fill="#a5e3b8" />
        {petEyes(29)}
        <g fill="#1d7a4f"><circle cx="27.5" cy="39.5" r="1.6" /><circle cx="36.5" cy="39.5" r="1.6" /></g>
        <path {...line} d="M24 44q8 6 16 0" />
        <path d="M26.5 45.300l1.3 3.2 1.7-2.400zM37.5 45.300l-1.3 3.2-1.7-2.400z" fill="#fff" />
        <path d="M20 41q-8 1-10 9M44 41q8 1 10 9" fill="none" stroke="#f4b41a" strokeWidth="2" strokeLinecap="round" />
      </g>
    ),
  },
  {
    code: 'giap-06', label: 'Tỵ (rắn)', background: '#e3d7fb',
    animal: (
      <>
        <ellipse cx="32" cy="56" rx="24" ry="9" fill="#5aa832" />
        <ellipse cx="32" cy="49" rx="17" ry="7" fill="#74c247" />
        <path d="M24 50q-1-12 1-18h14q2 6 1 18z" fill="#74c247" />
        <path d="M27.5 41h9M27.5 45.500h9" stroke="#ffe066" strokeWidth="2.5" strokeLinecap="round" />
        <path d="M32 9q17 0 17 15 0 13-17 13T15 24Q15 9 32 9z" fill="#83d153" />
        <g fill="#5aa832"><circle cx="32" cy="14" r="2" /><circle cx="26.5" cy="16" r="1.5" /><circle cx="37.5" cy="16" r="1.5" /></g>
        {petEyes(23, 9)}{blush(29, 12)}
        <path {...line} d="M26 29.500q6 4 12 0" />
        <path d="M32 31.500v7m0 0l-3 4m3-4l3 4" fill="none" stroke="#e63946" strokeWidth="1.8" strokeLinecap="round" />
      </>
    ),
  },
  {
    code: 'giap-07', label: 'Ngọ (ngựa)', background: '#cbe7ff',
    animal: (
      <>
        <path d="M19 22L17 6l10 9zM45 22l2-16-10 9z" fill="#a9683a" />
        <path d="M21.5 16l-1.5-6 4 4zM42.5 16l1.5-6-4 4z" fill="#ffc2cf" />
        <path d="M32 12q14 0 14 15 0 6-2 12-1 17-12 17T20 39q-2-6-2-12 0-15 14-15z" fill="#c07d48" />
        <path d="M30 16h4l2 20h-8z" fill="#fff4e0" />
        <ellipse cx="32" cy="47" rx="12" ry="9" fill="#f0cfa8" />
        <path d="M23 20q2-12 9-14 8 2 9 13-5-3-7-1-3 6-5 1-3-2-6 1z" fill="#4a2c20" />
        {petEyes(30, 9)}
        <g fill={INK}><ellipse cx="27.5" cy="45" rx="1.5" ry="2" /><ellipse cx="36.5" cy="45" rx="1.5" ry="2" /></g>
        <path d="M27 49.500h10q-1 4.5-5 4.500t-5-4.500z" fill="#8f2436" />
        <path d="M28 49.500h8v2h-8z" fill="#fff" />
      </>
    ),
  },
  {
    code: 'giap-08', label: 'Mùi (dê)', background: '#d8f3dc',
    animal: (
      <g transform="translate(4.5 7) scale(.86)">
        <path d="M23 17Q18 2 6 8q9 1 9 14zM41 17Q46 2 58 8q-9 1-9 14z" fill="#c9a26a" />
        <path d="M17 26q-10-2-13 5 7 6 14 2zM47 26q10-2 13 5-7 6-14 2z" fill="#e8dccb" />
        <path d="M27 49q1 11 5 12 4-1 5-12z" fill="#d6c6b0" />
        <path d="M32 14q16 0 15 17-1 22-15 22T17 31q-1-17 15-17z" fill="#fffaf0" />
        <g fill="#efe2cf"><circle cx="26" cy="15" r="5" /><circle cx="32" cy="12.5" r="5.5" /><circle cx="38" cy="15" r="5" /></g>
        {petEyes(30)}{blush(38, 11)}
        <path d="M29 40h6l-3 3.500z" fill="#e58a97" />
        {catMouth(44.5)}
      </g>
    ),
  },
  {
    code: 'giap-09', label: 'Thân (khỉ)', background: '#fff0a8',
    animal: (
      <>
        <g fill="#8a5630"><circle cx="12" cy="32" r="8" /><circle cx="52" cy="32" r="8" /></g>
        <g fill="#ffd9b0"><circle cx="12" cy="32" r="4.5" /><circle cx="52" cy="32" r="4.5" /></g>
        <circle cx="32" cy="32" r="20" fill="#8a5630" />
        <path d="M32 13q-3-6 3-8M34 13q2-4 5-4" fill="none" stroke="#8a5630" strokeWidth="2.5" strokeLinecap="round" />
        <path d="M32 25q4-5 9-4 6 2 5 9-1 4-3 6 1 14-11 14T21 36q-2-2-3-6-1-7 5-9 5-1 9 4z" fill="#ffd9b0" />
        {petEyes(30)}
        <path d="M30.5 36.500l.1.1M33.5 36.500l.1.1" stroke={INK} strokeWidth="1.8" strokeLinecap="round" />
        <path d="M25 40h14q-1 7-7 7t-7-7z" fill="#8f2436" />
        <path d="M30 44h5v4.500a2.5 2.5 0 0 1-5 0z" fill="#f0647c" />
      </>
    ),
  },
  {
    code: 'giap-10', label: 'Dậu (gà)', background: '#ffd8c2',
    animal: (
      <>
        <g fill="#e63946"><circle cx="24" cy="13" r="5.5" /><circle cx="32" cy="9.5" r="6.5" /><circle cx="40" cy="13" r="5.5" /></g>
        <path d="M32 13q17 0 18 22 1 21-18 21T14 35q1-22 18-22z" fill="#fffdf5" />
        <path d="M14 36q-9 1-10 9 6 4 12 0zM50 36q9 1 10 9-6 4-12 0z" fill="#f1e4c8" />
        {petEyes(29, 9)}{blush(37, 13)}
        <path d="M32 32l7 5-7 5-7-5z" fill="#ffb01f" />
        <path d="M25 37h14" stroke="#c97b00" strokeWidth="1.2" />
        <path d="M32 42q-5 4-2.5 9 2.5 2.5 5 0Q37 46 32 42z" fill="#e63946" />
      </>
    ),
  },
  {
    code: 'giap-11', label: 'Tuất (chó)', background: '#bfeee6',
    animal: (
      <>
        <ellipse cx="32" cy="33" rx="19" ry="20" fill="#f3c98b" />
        <path d="M22 14Q8 10 6 26q0 13 7 14 5-4 6-14 1-6 3-12zM42 14q14-4 16 12 0 13-7 14-5-4-6-14-1-6-3-12z" fill="#9c5f2c" />
        <circle cx="40" cy="30" r="7" fill="#9c5f2c" fillOpacity=".55" />
        <ellipse cx="32" cy="42" rx="10" ry="8" fill="#fff8ec" />
        {petEyes(30)}
        <ellipse cx="32" cy="38" rx="3.5" ry="2.5" fill={INK} />
        <path {...line} d="M27 43q2.5 2.5 5 0 2.5 2.5 5 0" />
        <path d="M29.5 45h5v5.500a2.5 2.5 0 0 1-5 0z" fill="#f0647c" />
      </>
    ),
  },
  {
    code: 'giap-12', label: 'Hợi (heo)', background: '#cfe3ff',
    animal: (
      <>
        <path d="M13 28Q9 12 14 9q9 1 13 9zM51 28q4-16-1-19-9 1-13 9z" fill="#f58aa6" />
        <circle cx="32" cy="34" r="20" fill="#ffb3c6" />
        {petEyes(30, 10)}{blush(38, 15)}
        <ellipse cx="32" cy="38" rx="8" ry="6" fill="#f58aa6" />
        <g fill="#a83a58"><ellipse cx="29" cy="38" rx="1.5" ry="2.3" /><ellipse cx="35" cy="38" rx="1.5" ry="2.3" /></g>
        <path {...line} d="M26 47q6 4.5 12 0" />
      </>
    ),
  },
]

const PETS: Avatar[] = [
  {
    code: 'thu-01', label: 'Gấu trúc', background: '#c9f2c7',
    animal: (
      <>
        <g fill={INK}><circle cx="16" cy="18" r="7.5" /><circle cx="48" cy="18" r="7.5" /></g>
        <ellipse cx="32" cy="35" rx="21" ry="19" fill="#fff" />
        <g fill={INK}><ellipse cx="23" cy="33" rx="6" ry="7" transform="rotate(25 23 33)" /><ellipse cx="41" cy="33" rx="6" ry="7" transform="rotate(-25 41 33)" /></g>
        <g fill="#fff"><circle cx="24" cy="32" r="2.4" /><circle cx="40" cy="32" r="2.4" /></g>
        {blush(43, 14)}
        <ellipse cx="32" cy="40" rx="3" ry="2.2" fill={INK} />
        {catMouth(44)}
      </>
    ),
  },
  {
    code: 'thu-02', label: 'Thỏ', background: '#ffd6ec',
    animal: (
      <>
        <g fill="#fff"><ellipse cx="24" cy="16" rx="5.5" ry="13" /><path d="M36 26q-2-20 4-21 8 1 12 13-6-3-8-4 1 6-1 12z" /></g>
        <ellipse cx="24" cy="17" rx="2.6" ry="9" fill="#ffb3c6" />
        <ellipse cx="32" cy="40" rx="18" ry="16" fill="#fff" />
        {petEyes(37)}{blush(44, 12)}
        <path d="M30 41.500h4l-2 2.500z" fill="#f0647c" />
        {catMouth(45)}
        <path d="M30 47.500h4v4.500h-4z" fill="#fff" stroke={INK} strokeWidth=".9" />
      </>
    ),
  },
  {
    code: 'thu-03', label: 'Cáo', background: '#d2eafc',
    animal: (
      <>
        <path d="M12 32L13 8l15 11zM52 32l-1-24-15 11z" fill="#ef7f2e" />
        <path d="M16 20l0-7 6 5zM48 20l0-7-6 5z" fill="#4a2c20" />
        <path d="M32 16q19 0 20 18-6 12-20 20-14-8-20-20 1-18 20-18z" fill="#f7913d" />
        <path d="M12 34q13-3 20 8 7-11 20-8-6 12-20 20-14-8-20-20z" fill="#fff" />
        {petEyes(31, 9)}
        <circle cx="32" cy="51" r="3" fill={INK} />
        <path {...line} d="M25 43q3.5 3 7 0 3.5 3 7 0" />
      </>
    ),
  },
  {
    code: 'thu-04', label: 'Gấu nâu', background: '#ffe5b8',
    animal: (
      <>
        <g fill="#8d5a34"><circle cx="16" cy="18" r="8" /><circle cx="48" cy="18" r="8" /></g>
        <g fill="#d9a878"><circle cx="16" cy="18" r="4" /><circle cx="48" cy="18" r="4" /></g>
        <circle cx="32" cy="34" r="20" fill="#a56b40" />
        <ellipse cx="32" cy="42" rx="9.5" ry="7.5" fill="#f0d2ad" />
        {petEyes(30)}{blush(38, 15)}
        <ellipse cx="32" cy="39" rx="3.2" ry="2.3" fill={INK} />
        <path {...line} d="M28 44q4 3 8 0" />
        <path d="M32 57l-9-5v9zM32 57l9-5v9z" fill="#e63946" />
      </>
    ),
  },
  {
    code: 'thu-05', label: 'Ếch', background: '#fff3a6',
    animal: (
      <>
        <g fill="#6cc04a"><circle cx="19" cy="20" r="9.5" /><circle cx="45" cy="20" r="9.5" /><ellipse cx="32" cy="37" rx="23" ry="17" /></g>
        <g fill="#fff"><circle cx="19" cy="20" r="6.5" /><circle cx="45" cy="20" r="6.5" /></g>
        <g fill={INK}><circle cx="20.5" cy="20.5" r="3.5" /><circle cx="43.5" cy="20.5" r="3.5" /></g>
        {blush(38, 17)}
        <path d="M18 38q14 5 28 0-2 12-14 12T18 38z" fill="#8f2436" />
        <path d="M27 47q5-5 10 0-5 5-10 0z" fill="#f0647c" />
      </>
    ),
  },
  {
    code: 'thu-06', label: 'Cánh cụt', background: '#bfe8ff',
    animal: (
      <>
        <path d="M32 10q21 0 21 26 0 20-21 20T11 36q0-26 21-26z" fill="#2f3b57" />
        <path d="M32 26q4-8 10-7 7 2 6 15-1 17-16 17T16 34q-1-13 6-15 6-1 10 7z" fill="#fff" />
        {petEyes(30)}{blush(38, 12)}
        <path d="M26 36q6-4 12 0-2 6-6 6t-6-6z" fill="#ffab2e" />
        <path d="M27 36.500h10" stroke="#c97b00" strokeWidth="1.2" />
        <path d="M14 51q18 8 36 0v6q-18 7-36 0z" fill="#e63946" />
        <path d="M40 56l7-1 1 8h-7z" fill="#c42f3c" />
      </>
    ),
  },
  {
    code: 'thu-07', label: 'Cú mèo', background: '#dcd3f7',
    animal: (
      <>
        <path d="M14 8l12 9h12l12-9q4 14 2 28-3 20-20 20T12 36Q10 22 14 8z" fill="#8b6cc4" />
        <path d="M22 44q10 14 20 0l-10-6z" fill="#cbb8ee" />
        <g fill="#fff" stroke="#6c4fa3" strokeWidth="1.5"><circle cx="22.5" cy="29" r="9" /><circle cx="41.5" cy="29" r="9" /></g>
        <g fill={INK}><circle cx="24" cy="29" r="4.5" /><circle cx="40" cy="29" r="4.5" /></g>
        <g fill="#fff"><circle cx="25.5" cy="27.5" r="1.6" /><circle cx="41.5" cy="27.5" r="1.6" /></g>
        <path d="M29 34h6l-3 6z" fill="#ffab2e" />
        <path d="M18 9l14-5 14 5-14 5z" fill="#22283a" />
        <path d="M45 9v8" stroke="#ffd23f" strokeWidth="1.6" /><circle cx="45" cy="18" r="1.8" fill="#ffd23f" />
      </>
    ),
  },
  {
    code: 'thu-08', label: 'Voi con', background: '#ffe0cc',
    animal: (
      <>
        <g fill="#8fa8c4"><ellipse cx="14" cy="30" rx="11" ry="14" /><ellipse cx="50" cy="30" rx="11" ry="14" /></g>
        <g fill="#f7bccb"><ellipse cx="14" cy="31" rx="6.5" ry="9" /><ellipse cx="50" cy="31" rx="6.5" ry="9" /></g>
        <circle cx="32" cy="29" r="17" fill="#a9bfd8" />
        <path d="M27 34h10q0 12 2 14 3 2 5-2l3 2q-3 9-11 7-8-2-9-21z" fill="#a9bfd8" stroke="#7f99b6" strokeWidth="1.2" />
        <path d="M29 41h7M29.5 45.500h8" stroke="#7f99b6" strokeWidth="1.2" strokeLinecap="round" />
        {petEyes(27)}{blush(34, 12)}
      </>
    ),
  },
  {
    code: 'thu-09', label: 'Sư tử', background: '#cdf0e8',
    animal: (
      <>
        <g fill="#c8641c">{[0, 30, 60, 90, 120, 150, 180, 210, 240, 270, 300, 330].map((a) => <circle key={a} cx="32" cy="15" r="7.5" transform={`rotate(${a} 32 34)`} />)}</g>
        <circle cx="32" cy="34" r="18" fill="#ffc04d" />
        <g fill="#fff0cf"><circle cx="28" cy="41" r="5.5" /><circle cx="36" cy="41" r="5.5" /></g>
        {petEyes(31)}{blush(38, 13)}
        <path d="M29 36.500h6l-3 3.500z" fill="#8a3c16" />
        {catMouth(41)}
      </>
    ),
  },
  {
    code: 'thu-10', label: 'Gấu koala', background: '#e8f5b5',
    animal: (
      <>
        <g fill="#8c98a8"><circle cx="14" cy="24" r="11" /><circle cx="50" cy="24" r="11" /></g>
        <g fill="#f3d3dc"><circle cx="14" cy="25" r="6" /><circle cx="50" cy="25" r="6" /></g>
        <ellipse cx="32" cy="34" rx="19" ry="18" fill="#a5b1c0" />
        {petEyes(31, 10)}{blush(40, 13)}
        <ellipse cx="32" cy="36" rx="4.5" ry="6.5" fill={INK} />
        <path {...line} d="M28 46q4 3 8 0" />
        <path d="M42 48q10-6 15 2-9 5-15-2z" fill="#4c9a48" />
      </>
    ),
  },
  {
    code: 'thu-11', label: 'Khủng long con', background: '#ffd3d9',
    animal: (
      <>
        <path d="M18 18l-7-5 0 9-6 1 5 7-5 5 7 3z" fill="#ff9f43" transform="rotate(8 14 25)" />
        <path d="M24 12l3-8 5 6 5-6 3 8z" fill="#ff9f43" />
        <path d="M32 10q19 0 19 20 0 6-3 10-3 13-16 13T16 40q-3-4-3-10 0-20 19-20z" fill="#4cc3b0" />
        <ellipse cx="32" cy="42" rx="14" ry="9" fill="#9be5d6" />
        <g fill="#2f9f8e"><circle cx="24" cy="17" r="2" /><circle cx="40" cy="17" r="2" /><circle cx="32" cy="15" r="1.6" /></g>
        {petEyes(28, 9)}{blush(36, 15)}
        <g fill="#2f9f8e"><circle cx="29" cy="37" r="1.3" /><circle cx="35" cy="37" r="1.3" /></g>
        <path d="M23 42h18q-2 7-9 7t-9-7z" fill="#8f2436" />
        <path d="M25 42l2 3 2-3zM35 42l2 3 2-3z" fill="#fff" />
      </>
    ),
  },
  {
    code: 'thu-12', label: 'Bạch tuộc', background: '#c5e9f7',
    animal: (
      <>
        <g fill="none" stroke="#e2668c" strokeWidth="7" strokeLinecap="round">
          <path d="M18 40q-2 9-10 8M25 44q-1 10-7 14M39 44q1 10 7 14M46 40q2 9 10 8M32 44v13" />
        </g>
        <path d="M32 8q19 0 19 20 0 18-19 18T13 28Q13 8 32 8z" fill="#f2789f" />
        <g fill="#ffb0c8"><circle cx="22" cy="16" r="2.5" /><circle cx="28" cy="13" r="1.6" /></g>
        {petEyes(28)}{blush(35, 13)}
        <circle cx="32" cy="37" r="3" fill="#8f2436" />
      </>
    ),
  },
]

/** Áo blouse trắng, áo trong màu khác. */
const coat = (inner: string) => (
  <>
    <path d="M25 48.500l7 11 7-11-2-1q-5 5-10 0z" fill={inner} />
    <path d="M25 48l-3 5 10 12 10-12-3-5-7 10.500z" fill="#fff" stroke="#b9c7d3" strokeWidth="1" strokeLinejoin="round" />
  </>
)
const vNeck = <path d="M26 48l6 7 6-7" fill="none" stroke="#fff" strokeWidth="1.8" strokeLinejoin="round" />
const nameTag = <><rect x="39" y="53" width="8" height="5" rx="1" fill="#fff" /><path d="M40.5 55h5M40.5 56.700h3" stroke="#7a8a99" strokeWidth=".7" /></>
const heart = (x: number, y: number, color = '#e63946') => <path d="M0 4l-3.6-3.600a2.1 2.1 0 0 1 3.6-2.6 2.1 2.1 0 0 1 3.6 2.600z" fill={color} transform={`translate(${x} ${y})`} />
const headMirror = <><path d="M18.5 22q13.5-5 27 0" fill="none" stroke="#33475b" strokeWidth="2.2" /><circle cx="32" cy="18" r="5" fill="#dfe9f2" stroke="#8fa3b5" strokeWidth="1.5" /><circle cx="32" cy="18" r="1.3" fill="#33475b" /></>
const goggles = <><path d="M18 30h28" stroke="#33475b" strokeWidth="2" /><rect x="20" y="26" width="24" height="9.5" rx="4.7" fill="#c6f1ff" fillOpacity=".35" stroke="#2196b6" strokeWidth="1.8" /><path d="M24 29l3-1.5" stroke="#fff" strokeWidth="1.5" strokeLinecap="round" /></>
const testTube = <g transform="rotate(14 49 47)"><path d="M45.5 37h7v14a3.5 3.5 0 0 1-7 0z" fill="#eefaff" stroke="#6c8ba0" strokeWidth="1.2" /><path d="M46.2 45h5.600v6a2.8 2.8 0 0 1-5.6 0z" fill="#9b5de5" /><rect x="44.5" y="35" width="9" height="2.6" rx="1" fill="#6c8ba0" /></g>
const capsule = <g transform="rotate(35 49 47)"><rect x="45" y="38" width="8" height="18" rx="4" fill="#fff" stroke="#b9c7d3" /><path d="M45 47h8v5a4 4 0 0 1-8 0z" fill="#e63946" /></g>
const laptop = <><rect x="19" y="49" width="26" height="15" rx="2" fill="#3b4254" /><path d="M29 54l-3 3 3 3M35 54l3 3-3 3" fill="none" stroke="#5ff0b0" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" /></>
const guardCap = <><path d="M15 17Q17 6 32 6t17 11l-3 6H18z" fill="#24406b" /><path d="M18 19h28v5H18z" fill="#16294a" /><path d="M18 24q14-4 28 0-3 5-14 5t-14-5z" fill="#0e1a30" /><path d="M32 8.500l1.5 3 3.3.4-2.4 2.3.6 3.3-3-1.6-3 1.6.6-3.3-2.4-2.3 3.3-.4z" fill="#ffd23f" /></>
const guardBadge = <><path d="M12 52l8-3 1 3-8 3zM52 52l-8-3-1 3 8 3z" fill="#ffd23f" /><path d="M27 48.500l5 4 5-4 1.5 4-6.5 4-6.5-4z" fill="#fff" /><path d="M32 53l2 3-2 7-2-7z" fill="#16294a" /></>
const wavingHand = (skin: string) => <><g fill={skin} stroke="#c98d63" strokeWidth=".7"><path d="M48 52q-4-4-3-9 1.5-1 2 1l.7 2.5-.7-7q1.7-1.6 2.5.3l.8 5.7.5-6.700q1.8-1 2.3.8l-.2 6.2 1.5-4.700q1.8-.5 1.7 1.3-1.1 7.6-3.5 10.600z" /></g><path d="M57 37q2 2 2 5M42.5 38q-1.5 1.5-1.7 3.5" fill="none" stroke="#f4a259" strokeWidth="1.4" strokeLinecap="round" /></>
const scarf = (color: string) => <path d="M26 47.500q6 5 12 0l1 4-5 2 3 7-5-2.5-5 2.5 3-7-5-2z" fill={color} />
const headset = <><path d="M17.5 30q0-15.5 14.5-15.500T46.5 30" fill="none" stroke="#33475b" strokeWidth="2.4" /><g fill="#33475b"><rect x="14.5" y="27" width="5.5" height="9" rx="2.7" /><rect x="44" y="27" width="5.5" height="9" rx="2.7" /></g><path d="M17 36q1 9 9 9" fill="none" stroke="#33475b" strokeWidth="1.7" /><circle cx="27" cy="45" r="2" fill="#33475b" /></>
const heartBubble = <g transform="translate(-1.5 5) scale(.88)"><path d="M46 6h10q4 0 4 4v5q0 4-4 4h-5l-5 4 1-4.500q-4-.5-4-4V10q0-4 3-4z" fill="#fff" />{heart(51.5, 12)}</g>
const rescueVest = <><path d="M20 49.500l-2 16M44 49.500l2 16" stroke="#ffe14d" strokeWidth="3.5" /><path d="M23 59h3.500l2-4 3 7 2.5-5 1 2H41" fill="none" stroke="#fff" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" /></>
const rescueCap = <><path d="M18 24q0-13 14-13t14 13z" fill="#d62839" /><path d="M17 23q15-4 30 0 1 3-3 3-12-3-24 0-4 0-3-3z" fill="#a81c2b" />{heart(32, 17, '#ffffff')}</>
const kerchief = (color: string) => <><path d="M17.5 26q-1-14 14.5-14t14.5 14q-14.5-6-29 0z" fill={color} /><g fill="#fff"><circle cx="25" cy="18.5" r="1.2" /><circle cx="32" cy="16" r="1.2" /><circle cx="39" cy="18.5" r="1.2" /></g></>
const mop = <><path d="M52 14l-5 40" stroke="#b98350" strokeWidth="2.2" strokeLinecap="round" /><path d="M42 51l10 1.5 2 9H40z" fill="#fff" stroke="#b9c7d3" /><path d="M9 20l1.2 2.800L13 24l-2.8 1.200L9 28l-1.2-2.800L5 24l2.8-1.200z" fill="#ffd23f" /></>
const tie = (color: string) => <><path d="M26 48l6 5 6-5 1 3-5 4h-4l-5-4z" fill="#fff" stroke="#c4d0da" strokeWidth=".7" /><path d="M30.5 53h3l1.5 9-3 3-3-3z" fill={color} /></>
const folder = <g transform="rotate(-8 47 53)"><rect x="40" y="46" width="15" height="13" rx="1.5" fill="#ffca3a" /><path d="M40 46h6l1.5-2h-7.500z" fill="#e0a800" /><path d="M43 51h9M43 54h6" stroke="#a87b00" strokeWidth="1.1" /></g>
const nurseCap = <><path d="M20 19q12-6 24 0l1-9q-13-5-26 0z" fill="#fff" stroke="#c4d3e0" />{heart(32, 12.5)}</>
const nurseCapMale = <><path d="M17.5 25q-1-14 14.5-14t14.5 14q-14.5-4-29 0z" fill="#8fd0f0" />{heart(32, 16)}</>
const bun = (color: string) => <circle cx="32" cy="13" r="7" fill={color} />
const bob = (color: string) => <path d="M15.5 41q-2-28 16.5-28t16.5 28z" fill={color} />

/** Mỗi nghề một nam, một nữ. */
const STAFF: Avatar[] = [
  { code: 'yte-01', label: 'Bác sĩ nam', background: '#bfe6df', shirt: '#fff', mouth: grin, front: <>{shortHair('#2a2024')}{headMirror}{coat('#5ab0e0')}{stethoscope}</> },
  { code: 'yte-02', label: 'Bác sĩ nữ', background: '#ffe1ea', shirt: '#fff', back: longBack('#4a2c20'), eyes: happy, mouth: smile, front: <>{fringe('#4a2c20')}{headMirror}{coat('#f2789f')}{stethoscope}</> },
  { code: 'yte-03', label: 'Điều dưỡng nam', background: '#fff0c2', skin: '#f0bd94', shirt: '#5ab0e0', eyes: happy, mouth: grin, front: <>{nurseCapMale}{vNeck}{nameTag}</> },
  { code: 'yte-04', label: 'Điều dưỡng nữ', background: '#d4ecff', shirt: '#f59ab5', back: bun('#2a2024'), mouth: grin, front: <>{fringe('#2a2024')}{nurseCap}{vNeck}{nameTag}</> },
  { code: 'yte-05', label: 'Kỹ thuật viên nam', background: '#e4dbfa', shirt: '#fff', mouth: smile, front: <>{fringe('#5b3a1e')}{goggles}{coat('#9b5de5')}{testTube}</> },
  { code: 'yte-06', label: 'Kỹ thuật viên nữ', background: '#d3f2e4', skin: '#f0bd94', shirt: '#fff', back: <path d="M42 12q15 0 13 17-1 9-7 12 2-14-8-20z" fill="#22222e" />, mouth: grin, front: <>{shortHair('#22222e')}{goggles}{coat('#2f9e8f')}{testTube}</> },
  { code: 'yte-07', label: 'Dược sĩ nam', background: '#d9f0c4', shirt: '#fff', eyes: wink, mouth: smile, front: <>{shortHair('#3a2418')}{coat('#4c9a48')}{capsule}</> },
  { code: 'yte-08', label: 'Dược sĩ nữ', background: '#ffe6cc', shirt: '#fff', back: bob('#7a3e1d'), mouth: grin, front: <>{fringe('#7a3e1d')}{roundGlasses}{coat('#4c9a48')}{capsule}</> },
  { code: 'yte-09', label: 'Cấp cứu nam', background: '#cfe3ff', skin: '#e9b48c', shirt: '#f3722c', mouth: grin, front: <>{rescueCap}{rescueVest}</> },
  { code: 'yte-10', label: 'Cấp cứu nữ', background: '#fff3a6', shirt: '#f3722c', back: <path d="M44 20q13 4 9 24-3 3-6 2 3-14-7-22z" fill="#3a2024" />, eyes: happy, mouth: grin, front: <>{rescueCap}{rescueVest}</> },
  { code: 'yte-11', label: 'Tiếp đón nam', background: '#ffd9c2', shirt: '#0d7c74', eyes: happy, mouth: grin, front: <>{fringe('#22222e')}{tie('#ffb01f')}{wavingHand('#fbd3b0')}</> },
  { code: 'yte-12', label: 'Tiếp đón nữ', background: '#cdf3ee', shirt: '#0d7c74', back: bun('#3a2024'), eyes: happy, mouth: grin, front: <>{fringe('#3a2024')}{scarf('#ffb01f')}{wavingHand('#fbd3b0')}</> },
  { code: 'yte-13', label: 'Chăm sóc khách hàng nam', background: '#ffcfd8', shirt: '#3f7fd6', mouth: grin, front: <>{shortHair('#5b3a1e')}{headset}{vNeck}{heartBubble}</> },
  { code: 'yte-14', label: 'Chăm sóc khách hàng nữ', background: '#d6d9ff', shirt: '#e0568a', back: longBack('#6b3a1e'), eyes: happy, mouth: smile, front: <>{fringe('#6b3a1e')}{headset}{vNeck}{heartBubble}</> },
  { code: 'yte-15', label: 'CNTT nam', background: '#c9f0ff', shirt: '#5a4fcf', mouth: smile, front: <><path d="M18.5 29l-1.5-10 5 1 1-7 6 4 5-6 4 6 6-2 0 6 4 0-2 8q-3-7-8-7-6 3-13 0-5 2-6.5 7z" fill="#22222e" />{roundGlasses}{laptop}</> },
  { code: 'yte-16', label: 'CNTT nữ', background: '#e9f7b8', shirt: '#22577a', back: bob('#d9608f'), mouth: tongue, front: <>{fringe('#d9608f')}{roundGlasses}{laptop}</> },
  { code: 'yte-17', label: 'Bảo vệ nam', background: '#d5dde8', skin: '#d99c70', shirt: '#24406b', mouth: null, front: <><path d="M32 37q-2.5-2-5 0-2.5 1.5-4.5 0 .5 4.5 5 4.5 3 0 4.5-2 1.5 2 4.5 2 4.5 0 5-4.5-2 1.5-4.5 0-2.5-2-5 0z" fill="#22222e" /><path {...line} d="M29 43.500q3 1.5 6 0" />{guardCap}{guardBadge}</> },
  { code: 'yte-18', label: 'Bảo vệ nữ', background: '#ffe0b8', shirt: '#24406b', back: <path d="M44 24q11 5 7 21-3 2-5 1z" fill="#2a2024" />, eyes: wink, mouth: smile, front: <>{guardCap}{guardBadge}</> },
  { code: 'yte-19', label: 'Hộ lý nam', background: '#d8f5d0', skin: '#e9b48c', shirt: '#43aa8b', eyes: happy, mouth: smile, front: <>{shortHair('#2a2024')}{vNeck}{mop}</> },
  { code: 'yte-20', label: 'Hộ lý nữ', background: '#ffdcef', shirt: '#43aa8b', back: bob('#4a2c20'), mouth: grin, front: <>{kerchief('#f3722c')}{vNeck}{mop}</> },
  { code: 'yte-21', label: 'Hành chính nam', background: '#e2e6f3', shirt: '#33475b', mouth: smile, front: <>{fringe('#7a4a22')}{tie('#d62839')}{folder}</> },
  { code: 'yte-22', label: 'Hành chính nữ', background: '#f7e3ff', shirt: '#7048c8', back: longBack('#22222e'), eyes: wink, mouth: grin, front: <>{fringe('#22222e')}{scarf('#fff')}{folder}</> },
]

export const AVATAR_GROUPS = [
  { title: 'Nhân viên y tế', items: STAFF },
  { title: 'Nam', items: MALE },
  { title: 'Nữ', items: FEMALE },
  { title: '12 con giáp', items: ZODIAC },
  { title: 'Thú vui', items: PETS },
] as const

const BY_CODE = new Map([...STAFF, ...MALE, ...FEMALE, ...ZODIAC, ...PETS].map((a) => [a.code, a]))

/** Mã lạ (bản cũ, bản mới hơn) thì undefined. */
export const findAvatar = (code: string | undefined) => BY_CODE.get(code ?? '')
