import { Divider, Image, Typography } from 'antd'
import type { CSSProperties, ReactNode } from 'react'
import { Link } from 'react-router'
import { imageSizes } from 'virtual:user-guide'
import { BORDER, TEXT_SECONDARY } from '../../app/theme'
import { GUIDE_IMAGE_DIR, type GuideBlock, type GuideImage, type GuideInline } from './guideParser'
import { helpUrl } from './helpTopics'

/** Ảnh hướng dẫn là file tĩnh đi kèm giao diện (plugins/userGuide.ts). */
const imageSrc = (image: GuideImage) => `${import.meta.env.BASE_URL}${GUIDE_IMAGE_DIR}/${image.file}`

/**
 * Kích thước hiện ảnh: rộng theo thẻ img (nếu có) hoặc rộng thật của ảnh, cao theo đúng tỉ lệ. Ghi sẵn trên thẻ ảnh để trình duyệt
 * chừa chỗ trước khi ảnh tải xong (ảnh vẫn thu nhỏ theo khung khi màn hình hẹp).
 */
function displaySize(image: GuideImage): { width?: number; height?: number } {
  const size = imageSizes[image.file]
  if (!size) {
    return { width: image.width }
  }
  const [width, height] = size
  const shown = image.width ?? width
  return { width: shown, height: Math.round((shown * height) / width) }
}

const cellStyle: CSSProperties = { border: `1px solid ${BORDER}`, padding: '6px 10px', verticalAlign: 'top', textAlign: 'left' }

/** Chữ trong dòng: đậm, nghiêng, mã, liên kết tới mục khác trong hướng dẫn (cùng trang Hỗ trợ) hoặc trang ngoài (thẻ mới). */
function Inlines({ inlines }: { inlines: GuideInline[] }) {
  return (
    <>
      {inlines.map((inline, index) => {
        switch (inline.kind) {
          case 'text':
            return inline.text
          case 'strong':
            return (
              <strong key={index}>
                <Inlines inlines={inline.children} />
              </strong>
            )
          case 'em':
            return (
              <em key={index}>
                <Inlines inlines={inline.children} />
              </em>
            )
          case 'code':
            return (
              <Typography.Text key={index} code>
                {inline.text}
              </Typography.Text>
            )
          case 'image':
            return (
              <img
                key={index}
                src={imageSrc(inline.image)}
                alt={inline.image.alt}
                loading="lazy"
                {...displaySize(inline.image)}
                style={{ maxWidth: '100%', height: 'auto', verticalAlign: 'middle' }}
              />
            )
          case 'link':
            if (inline.target.kind === 'section') {
              return (
                <Link key={index} to={helpUrl(inline.target.anchor)}>
                  <Inlines inlines={inline.children} />
                </Link>
              )
            }
            if (inline.target.kind === 'external') {
              return (
                <a key={index} href={inline.target.href} target="_blank" rel="noopener noreferrer">
                  <Inlines inlines={inline.children} />
                </a>
              )
            }
            return (
              <span key={index}>
                <Inlines inlines={inline.children} />
              </span>
            )
          default:
            return null
        }
      })}
    </>
  )
}

function Images({ images }: { images: GuideImage[] }) {
  return (
    <Image.PreviewGroup>
      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 12, alignItems: 'flex-start', marginBottom: 16 }}>
        {images.map((image) => (
          // Bấm vào ảnh để xem cỡ lớn (phóng to, thu nhỏ, sang ảnh khác cùng nhóm).
          <Image
            key={image.file}
            src={imageSrc(image)}
            alt={image.alt}
            loading="lazy"
            {...displaySize(image)}
            styles={{
              root: { maxWidth: '100%', height: 'auto' },
              image: { width: '100%', height: 'auto', border: `1px solid ${BORDER}`, borderRadius: 6 },
            }}
          />
        ))}
      </div>
    </Image.PreviewGroup>
  )
}

function Block({ block }: { block: GuideBlock }): ReactNode {
  switch (block.kind) {
    case 'heading': {
      const level = block.level === 2 ? 3 : block.level === 3 ? 4 : 5
      return (
        // Thanh trên dính đầu trang: chừa khoảng khi cuộn tới tiêu đề.
        <Typography.Title level={level} id={block.id} style={{ scrollMarginTop: 88, marginTop: block.level === 2 ? 0 : 24 }}>
          {block.number ? `${block.number}. ` : ''}
          <Inlines inlines={block.inlines} />
        </Typography.Title>
      )
    }
    case 'paragraph':
      return (
        <Typography.Paragraph>
          <Inlines inlines={block.inlines} />
        </Typography.Paragraph>
      )
    case 'list': {
      const items = block.items.map((item, index) => (
        // Danh sách có số đã bỏ bớt dòng (mục lục theo quyền, quyết định 122): dòng giữ đúng số của nó.
        <li key={index} value={block.ordered ? block.numbers?.[index] : undefined} style={{ marginBottom: 4 }}>
          <GuideBlocks blocks={item} compact />
        </li>
      ))
      return block.ordered ? (
        <ol start={block.start} style={{ paddingInlineStart: 24, marginBottom: 16 }}>
          {items}
        </ol>
      ) : (
        <ul style={{ paddingInlineStart: 24, marginBottom: 16 }}>{items}</ul>
      )
    }
    case 'table':
      return (
        <div style={{ overflowX: 'auto', marginBottom: 16 }}>
          <table style={{ borderCollapse: 'collapse', width: '100%' }}>
            <thead>
              <tr>
                {block.header.map((cell, index) => (
                  <th key={index} style={{ ...cellStyle, background: '#f6f8f9' }}>
                    <Inlines inlines={cell} />
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {block.rows.map((row, rowIndex) => (
                <tr key={rowIndex}>
                  {row.map((cell, index) => (
                    <td key={index} style={cellStyle}>
                      <Inlines inlines={cell} />
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )
    case 'quote':
      return (
        <blockquote style={{ margin: '0 0 16px', padding: '4px 16px', borderInlineStart: `4px solid ${BORDER}`, color: TEXT_SECONDARY }}>
          <GuideBlocks blocks={block.blocks} />
        </blockquote>
      )
    case 'code':
      return (
        <pre style={{ background: '#f6f8f9', padding: 12, borderRadius: 6, overflowX: 'auto' }}>
          <code>{block.text}</code>
        </pre>
      )
    case 'rule':
      return <Divider />
    case 'images':
      return <Images images={block.images} />
    default:
      return null
  }
}

/**
 * Hiện các khối của hướng dẫn sử dụng (quyết định 79) bằng thành phần React, không chèn HTML thô. `compact`: trong mục danh sách,
 * đoạn văn không có khoảng cách dưới.
 */
export function GuideBlocks({ blocks, compact = false }: { blocks: GuideBlock[]; compact?: boolean }) {
  return (
    <>
      {blocks.map((block, index) =>
        compact && block.kind === 'paragraph' ? (
          <div key={index} style={{ marginBottom: index < blocks.length - 1 ? 8 : 0 }}>
            <Inlines inlines={block.inlines} />
          </div>
        ) : (
          <Block key={index} block={block} />
        ),
      )}
    </>
  )
}
