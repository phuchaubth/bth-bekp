import {
  AlignCenterOutlined,
  AlignLeftOutlined,
  BoldOutlined,
  ClearOutlined,
  FontColorsOutlined,
  FontSizeOutlined,
  ItalicOutlined,
  PictureOutlined,
  SmileOutlined,
  UnderlineOutlined,
  UnorderedListOutlined,
} from '@ant-design/icons'
import { useQueryClient } from '@tanstack/react-query'
import { App, Button, Dropdown, Flex, Popover, Segmented, Tooltip, type MenuProps } from 'antd'
import { useEffect, useRef, useState, type ClipboardEvent, type ReactNode } from 'react'
import { announcementKeys, announcementsApi, type AnnouncementBlock, type ImageWidth, type TextColor, type TextSize } from '../../api/announcements'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { IMAGE_WIDTHS, TEXT_COLORS, TEXT_SIZES } from './announcementStyles'
import { imageElement, readBlocks, writeBlocks } from './editorContent'
import { EmojiPicker } from './EmojiPicker'
import { IMAGE_ACCEPT, prepareImage } from './imageFile'
import './announcements.css'

const BLACK = '#1f1f1f'

/**
 * Khung soạn nội dung thông báo (quyết định 144): đậm, nghiêng, gạch chân, màu, cỡ chữ, tiêu đề nhỏ, gạch đầu dòng, canh giữa, biểu
 * tượng, hình. Dùng lệnh soạn thảo có sẵn của trình duyệt nên hoàn tác (Ctrl+Z), phím tắt chạy như thường và không cần thư viện. Dán
 * vào chỉ lấy chữ. `initial` chỉ dùng lúc mở; muốn thay nội dung thì đổi `key`.
 */
export function AnnouncementEditor({
  initial,
  onChange,
  label,
}: {
  initial: AnnouncementBlock[]
  onChange: (blocks: AnnouncementBlock[]) => void
  label: string
}) {
  const root = useRef<HTMLDivElement>(null)
  const file = useRef<HTMLInputElement>(null)
  const caret = useRef<Range | null>(null)
  const urls = useRef<string[]>([])
  const [uploading, setUploading] = useState(false)
  const [picked, setPicked] = useState<HTMLImageElement | null>(null)
  const { message } = App.useApp()
  const queryClient = useQueryClient()

  // Dựng nội dung ban đầu một lần; hình đã lưu được tải (có xác thực) rồi gắn vào.
  useEffect(() => {
    const element = root.current
    if (!element) return
    writeBlocks(element, initial)
    let alive = true
    const created: string[] = urls.current
    element.querySelectorAll<HTMLImageElement>('img[data-image-id]').forEach((image) => {
      const id = image.dataset.imageId!
      queryClient
        .fetchQuery({ queryKey: announcementKeys.image(id), queryFn: () => announcementsApi.image(id), staleTime: Infinity })
        .then((blob) => {
          if (!alive) return
          const url = URL.createObjectURL(blob)
          created.push(url)
          image.src = url
        })
        .catch(() => undefined)
    })
    return () => {
      alive = false
      created.splice(0).forEach((url) => URL.revokeObjectURL(url))
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- `initial` chỉ dùng lúc mở.
  }, [])

  // Nhớ chỗ con trỏ để chèn hình, biểu tượng đúng chỗ sau khi bấm ra ngoài khung.
  useEffect(() => {
    const remember = () => {
      const selection = document.getSelection()
      if (selection?.rangeCount && root.current?.contains(selection.anchorNode)) caret.current = selection.getRangeAt(0).cloneRange()
    }
    document.addEventListener('selectionchange', remember)
    return () => document.removeEventListener('selectionchange', remember)
  }, [])

  const emit = () => {
    if (root.current) onChange(readBlocks(root.current))
  }
  const focus = () => {
    const element = root.current
    if (!element) return
    // Con trỏ còn trong khung thì để yên: đặt lại vùng chọn làm mất kiểu vừa bật cho chữ sắp gõ (bấm Đậm rồi chọn Màu).
    if (document.activeElement === element && element.contains(document.getSelection()?.anchorNode ?? null)) return
    element.focus()
    const range = caret.current ?? document.createRange()
    if (!caret.current) {
      range.selectNodeContents(element)
      range.collapse(false)
    }
    const selection = document.getSelection()
    selection?.removeAllRanges()
    selection?.addRange(range)
  }
  const run = (command: string, value?: string) => {
    focus()
    document.execCommand('styleWithCSS', false, 'true')
    document.execCommand(command, false, value)
    emit()
  }

  /** Chữ đang chọn về kiểu thường; không chọn chữ nào thì tắt các kiểu cho chữ sắp gõ. */
  const clearFormat = () => {
    run('removeFormat')
    if (!document.getSelection()?.isCollapsed) return
    for (const command of ['bold', 'italic', 'underline']) {
      if (document.queryCommandState(command)) run(command)
    }
    run('foreColor', BLACK)
    run('fontSize', '3')
  }

  const paste = (event: ClipboardEvent) => {
    event.preventDefault()
    const image = [...event.clipboardData.files].find((f) => f.type.startsWith('image/'))
    if (image) {
      void insertImage(image)
      return
    }
    document.execCommand('insertText', false, event.clipboardData.getData('text/plain'))
    emit()
  }

  const insertImage = async (chosen: File | undefined) => {
    if (file.current) file.current.value = ''
    if (!chosen) return
    setUploading(true)
    try {
      const { id } = await announcementsApi.uploadImage(await prepareImage(chosen))
      const url = URL.createObjectURL(chosen)
      urls.current.push(url)
      const line = document.createElement('p')
      line.style.textAlign = 'center'
      line.append(imageElement(id, 'Medium', url))
      const after = document.createElement('p')
      after.append(document.createElement('br'))
      focus()
      document.execCommand('insertHTML', false, line.outerHTML + after.outerHTML)
      emit()
    } catch (e) {
      message.error(errorMessageWithDetails(e))
    } finally {
      setUploading(false)
    }
  }

  const resize = (width: ImageWidth) => {
    if (!picked) return
    picked.dataset.width = width
    picked.style.width = IMAGE_WIDTHS[width].css
    emit()
  }
  const removeImage = () => {
    picked?.remove()
    setPicked(null)
    emit()
  }

  const colors: MenuProps['items'] = [
    ...(Object.keys(TEXT_COLORS) as TextColor[]).map((key) => ({
      key: TEXT_COLORS[key].hex,
      label: <span style={{ color: TEXT_COLORS[key].hex, fontWeight: 600 }}>{TEXT_COLORS[key].label}</span>,
    })),
    { key: BLACK, label: 'Màu thường' },
  ]
  const sizes: MenuProps['items'] = [
    ...(Object.keys(TEXT_SIZES) as TextSize[]).map((key) => ({ key: TEXT_SIZES[key].command, label: TEXT_SIZES[key].label })),
    { key: '3', label: 'Thường' },
  ]
  const tool = (name: string, icon: ReactNode, onClick?: () => void) => (
    <Tooltip title={name}>
      <Button size="small" type="text" icon={icon} aria-label={name} onClick={onClick} />
    </Tooltip>
  )

  return (
    <div className="announcement-editor">
      {/* Bấm nút không làm mất chỗ đang bôi đen trong khung. */}
      <Flex wrap gap={2} role="toolbar" aria-label="Định dạng" onMouseDown={(e) => e.preventDefault()}>
        {tool('Chữ đậm', <BoldOutlined />, () => run('bold'))}
        {tool('Chữ nghiêng', <ItalicOutlined />, () => run('italic'))}
        {tool('Gạch chân', <UnderlineOutlined />, () => run('underline'))}
        <Dropdown trigger={['click']} menu={{ items: colors, onClick: ({ key }) => run('foreColor', key) }}>
          {tool('Màu chữ', <FontColorsOutlined />)}
        </Dropdown>
        <Dropdown trigger={['click']} menu={{ items: sizes, onClick: ({ key }) => run('fontSize', key) }}>
          {tool('Cỡ chữ', <FontSizeOutlined />)}
        </Dropdown>
        {tool('Tiêu đề nhỏ', <strong>H</strong>, () => run('formatBlock', document.queryCommandValue('formatBlock') === 'h3' ? 'p' : 'h3'))}
        {tool('Gạch đầu dòng', <UnorderedListOutlined />, () => run('insertUnorderedList'))}
        {tool('Canh trái', <AlignLeftOutlined />, () => run('justifyLeft'))}
        {tool('Canh giữa', <AlignCenterOutlined />, () => run('justifyCenter'))}
        <Popover trigger="click" content={<EmojiPicker onPick={(emoji) => run('insertText', emoji)} />}>
          {tool('Chèn biểu tượng', <SmileOutlined />)}
        </Popover>
        <Button size="small" type="text" icon={<PictureOutlined />} loading={uploading} onClick={() => file.current?.click()}>
          Chèn hình
        </Button>
        {tool('Xóa định dạng', <ClearOutlined />, clearFormat)}
      </Flex>
      {picked && (
        <Flex wrap gap={8} align="center" style={{ padding: 6, background: '#f0f5ff' }}>
          <span>Cỡ hình đang chọn:</span>
          <Segmented
            size="small"
            value={(picked.dataset.width as ImageWidth | undefined) ?? 'Full'}
            options={(Object.keys(IMAGE_WIDTHS) as ImageWidth[]).map((value) => ({ value, label: IMAGE_WIDTHS[value].label }))}
            onChange={(value) => {
              resize(value)
              // Vẽ lại nút đang chọn (hình là phần tử DOM, React không theo dõi).
              setPicked(null)
              queueMicrotask(() => setPicked(picked))
            }}
          />
          <Button size="small" danger onClick={removeImage}>
            Xóa hình
          </Button>
        </Flex>
      )}
      <input ref={file} type="file" accept={IMAGE_ACCEPT} style={{ display: 'none' }} aria-label="Chọn hình" onChange={(e) => void insertImage(e.target.files?.[0])} />
      <div
        ref={root}
        role="textbox"
        aria-multiline
        aria-label={label}
        className="announcement-content announcement-editor-input"
        contentEditable
        suppressContentEditableWarning
        onFocus={() => document.execCommand?.('defaultParagraphSeparator', false, 'p')}
        onInput={emit}
        onPaste={paste}
        onDrop={(e) => e.preventDefault()}
        onClick={(e) => setPicked(e.target instanceof HTMLImageElement ? e.target : null)}
      />
    </div>
  )
}
