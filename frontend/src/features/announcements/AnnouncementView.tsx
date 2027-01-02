import { Flex, Spin } from 'antd'
import { useEffect, useMemo, type ReactNode } from 'react'
import { useAnnouncementImage, type AnnouncementBlock, type AnnouncementContent } from '../../api/announcements'
import { IMAGE_WIDTHS, runStyle, THEMES } from './announcementStyles'
import './announcements.css'

function AnnouncementImage({ block }: { block: AnnouncementBlock }) {
  const { data, isError } = useAnnouncementImage(block.imageId!)
  const url = useMemo(() => (data ? URL.createObjectURL(data) : null), [data])
  useEffect(
    () => () => {
      if (url) URL.revokeObjectURL(url)
    },
    [url],
  )
  if (isError) return <em>(Không tải được hình)</em>
  return url ? (
    <img src={url} alt="Hình trong thông báo" style={{ width: IMAGE_WIDTHS[block.width ?? 'Full'].css, maxWidth: '100%', borderRadius: 8 }} />
  ) : (
    <Spin />
  )
}

function Runs({ block }: { block: AnnouncementBlock }) {
  if (!block.runs?.length) return <br />
  return block.runs.map((run, i) => (
    <span key={i} style={runStyle(run)}>
      {run.text}
    </span>
  ))
}

/** Nội dung thông báo: dựng từng dòng chữ, hình bằng React (không chèn HTML). */
export function AnnouncementBody({ blocks }: { blocks: AnnouncementBlock[] }) {
  const items: ReactNode[] = []
  for (let i = 0; i < blocks.length; i++) {
    const block = blocks[i]
    const textAlign = block.align === 'Center' ? 'center' : undefined
    if (block.type === 'Bullet') {
      const first = i
      while (i + 1 < blocks.length && blocks[i + 1].type === 'Bullet') i++
      items.push(
        <ul key={first}>
          {blocks.slice(first, i + 1).map((b, k) => (
            <li key={k} style={{ textAlign: b.align === 'Center' ? 'center' : undefined }}>
              <Runs block={b} />
            </li>
          ))}
        </ul>,
      )
    } else if (block.type === 'Image') {
      items.push(
        <p key={i} style={{ textAlign }}>
          <AnnouncementImage block={block} />
        </p>,
      )
    } else {
      const Tag = block.type === 'Heading' ? 'h3' : 'p'
      items.push(
        <Tag key={i} style={{ textAlign }}>
          <Runs block={block} />
        </Tag>,
      )
    }
  }
  return <div className="announcement-content">{items}</div>
}

/** Đầu hộp có màu, biểu tượng lớn và tiêu đề. */
export function AnnouncementHeader({ content }: { content: AnnouncementContent }) {
  const theme = THEMES[content.theme] ?? THEMES.blue
  return (
    <Flex align="center" gap={14} style={{ background: theme.background, color: '#fff', padding: '18px 48px 18px 20px' }}>
      {content.icon && (
        <span aria-hidden style={{ fontSize: 40, lineHeight: 1.1, flex: 'none' }}>
          {content.icon}
        </span>
      )}
      <strong style={{ fontSize: 20, lineHeight: 1.35, overflowWrap: 'anywhere' }}>{content.title || 'Tiêu đề thông báo'}</strong>
    </Flex>
  )
}
