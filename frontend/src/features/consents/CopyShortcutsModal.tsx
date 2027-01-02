import { Alert, Button, Flex, Modal, Typography } from 'antd'
import { useEffect, useState } from 'react'
import type { CopyGroup } from './copyFields'
import { assignKey, isUsableKey, keyName, type CopySettings } from './copySettings'

interface CopyShortcutsModalProps {
  open: boolean
  /** Các khối, ô của phiếu đang mở: mỗi khối, mỗi ô đặt được một phím. */
  groups: CopyGroup[]
  keys: CopySettings['keys']
  onChange: (keys: CopySettings['keys']) => void
  onClose: () => void
}

/** Đặt phím tắt cho khung chép thông tin (quyết định 197): bấm vào ô phím rồi nhấn phím muốn dùng, đổi là dùng được ngay. */
export function CopyShortcutsModal({ open, groups, keys, onChange, onClose }: CopyShortcutsModalProps) {
  const [waiting, setWaiting] = useState<string | null>(null)
  const [note, setNote] = useState<{ type: 'info' | 'warning'; text: string } | null>(null)

  const sections = [
    {
      title: 'Chung',
      actions: [
        { id: 'next', label: 'Chép tiếp' },
        { id: 'all', label: 'Chép cả phiếu' },
      ],
    },
    ...groups.map((group) => ({
      title: group.title,
      actions: [
        { id: `group:${group.id}`, label: 'Chép cả khối' },
        ...group.fields.flatMap((field) => [field, ...(field.parts ?? [])]).map((field) => ({ id: `field:${field.id}`, label: field.label })),
      ],
    })),
  ]
  const nameOf = (action: string) => {
    const section = sections.find((item) => item.actions.some((entry) => entry.id === action))
    const entry = section?.actions.find((item) => item.id === action)
    return entry ? (action.startsWith('group:') ? `${entry.label} ${section!.title}` : entry.label) : 'một ô của mẫu phiếu khác'
  }

  // Đang chờ phím thì phím đó không được làm việc khác (đóng hộp, cuộn trang, phím tắt của trình duyệt).
  useEffect(() => {
    if (!waiting) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      const name = keyName(event)
      event.preventDefault()
      event.stopPropagation()
      if (!name || event.repeat) {
        return
      }
      if (name === 'Escape') {
        setWaiting(null)
        return
      }
      if (!isUsableKey(name)) {
        setNote({ type: 'warning', text: `Không đặt được phím ${name}: trình duyệt, Windows hoặc khung chép đang dùng. Nhấn phím khác, hoặc Esc để thôi.` })
        return
      }
      const before = Object.entries(keys).find(([action, key]) => key === name && action !== waiting)?.[0]
      setNote(before ? { type: 'info', text: `Phím ${name} chuyển từ “${nameOf(before)}” sang “${nameOf(waiting)}”.` } : null)
      onChange(assignKey(keys, waiting, name))
      setWaiting(null)
    }
    window.addEventListener('keydown', onKeyDown, true)
    return () => window.removeEventListener('keydown', onKeyDown, true)
  })

  const close = () => {
    setWaiting(null)
    setNote(null)
    onClose()
  }

  return (
    <Modal
      open={open}
      title="Phím tắt của khung chép"
      onCancel={close}
      destroyOnHidden
      // Đóng hộp thì khung chép tự chọn lại nút "Chép tiếp".
      focusable={{ focusTriggerAfterClose: false }}
      footer={[
        <Button key="clear" disabled={Object.keys(keys).length === 0} onClick={() => onChange({})}>
          Bỏ hết phím đã đặt
        </Button>,
        <Button key="done" type="primary" onClick={close}>
          Xong
        </Button>,
      ]}
    >
      <Typography.Paragraph>
        Bấm vào ô phím rồi nhấn phím muốn dùng: F1 đến F10 (trừ F5), chữ, số, phím số bên phải; giữ thêm được Alt hoặc Shift. Enter luôn là
        Chép tiếp, ↑ ↓ đổi ô, Esc đóng khung ở trang.
      </Typography.Paragraph>
      <Typography.Paragraph type="secondary">
        Phím chỉ chạy khi khung chép đang mở và đang đứng ở trang này hoặc ở cửa sổ nhỏ; đang đứng ở phần mềm khác thì phần mềm đó nhận
        phím. Phím được nhớ theo tài khoản của bạn trên máy này.
      </Typography.Paragraph>
      {note && <Alert type={note.type} showIcon title={note.text} style={{ marginBottom: 12 }} />}
      <div style={{ maxHeight: '50vh', overflowY: 'auto', paddingRight: 8 }}>
        {sections.map((section) => (
          <section key={section.title} aria-label={section.title}>
            <Typography.Title level={5} style={{ margin: '12px 0 4px' }}>
              {section.title}
            </Typography.Title>
            {section.actions.map(({ id, label }) => (
              <Flex key={id} align="center" gap={8} style={{ padding: '3px 0' }}>
                <span style={{ flex: 1 }}>{label}</span>
                {keys[id] && waiting !== id && (
                  <Button type="link" size="small" aria-label={`Bỏ phím của ${nameOf(id)}`} onClick={() => onChange(assignKey(keys, id, null))}>
                    Bỏ
                  </Button>
                )}
                <Button
                  size="small"
                  type={waiting === id ? 'primary' : 'default'}
                  aria-label={`Phím của ${nameOf(id)}: ${waiting === id ? 'nhấn phím muốn dùng' : (keys[id] ?? 'chưa đặt')}`}
                  style={{ minWidth: 110 }}
                  onClick={() => {
                    setNote(null)
                    setWaiting(waiting === id ? null : id)
                  }}
                >
                  {waiting === id ? 'Nhấn phím…' : (keys[id] ?? 'Đặt phím')}
                </Button>
              </Flex>
            ))}
          </section>
        ))}
      </div>
    </Modal>
  )
}
