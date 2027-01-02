import { AudioMutedOutlined, AudioOutlined } from '@ant-design/icons'
import { App, Button, Tooltip } from 'antd'
import { useCallback, useEffect, useRef, useState } from 'react'
import { useDictationEnabled } from '../../api/features'
import {
  checkDictation,
  DICTATION_REASONS,
  insertDictatedText,
  isDictationField,
  speechRecognizerClass,
  type DictationField,
  type DictationStatus,
  type SpeechRecognizer,
} from './dictation'

/** Khoảng cách từ đáy cửa sổ tới đáy phần đang nhìn thấy (bàn phím điện thoại che phần dưới). */
function keyboardInset(): number {
  const viewport = window.visualViewport
  return viewport ? Math.max(0, window.innerHeight - viewport.offsetTop - viewport.height) : 0
}

/**
 * Nút micro nổi (quyết định 136): hiện khi con trỏ đang ở một ô nhập chữ; bấm để đọc tiếng Việt vào ô đó, bấm lần nữa để dừng.
 * Phần mềm tự kiểm tra máy: không có micro, bị chặn quyền, trình duyệt không hỗ trợ thì nút bị khóa kèm lý do. Chỉ có khi quản
 * trị đã bật ở Cấu hình hệ thống.
 */
export function DictationButton() {
  const enabled = useDictationEnabled()
  const { message } = App.useApp()
  const [field, setField] = useState<DictationField | null>(null)
  const [status, setStatus] = useState<DictationStatus | null>(null)
  const [listening, setListening] = useState(false)
  const [inset, setInset] = useState(0)
  const recognizer = useRef<SpeechRecognizer | null>(null)
  const wanted = useRef(false)

  const stop = useCallback(() => {
    wanted.current = false
    recognizer.current?.stop()
    setListening(false)
  }, [])

  // Tự kiểm tra micro lúc mở trang và mỗi khi cắm, rút thiết bị âm thanh.
  useEffect(() => {
    if (!enabled) return
    let alive = true
    const check = () => void checkDictation().then((next) => alive && setStatus(next))
    check()
    const media = navigator.mediaDevices
    media?.addEventListener?.('devicechange', check)
    return () => {
      alive = false
      media?.removeEventListener?.('devicechange', check)
    }
  }, [enabled])

  // Theo dõi ô đang nhập; rời ô thì dừng nghe.
  useEffect(() => {
    if (!enabled) return
    const onFocusIn = (event: FocusEvent) => {
      const target = event.target as Element | null
      if (isDictationField(target)) setField(target)
    }
    const onFocusOut = (event: FocusEvent) => {
      if (event.target === field) {
        stop()
        setField(null)
      }
    }
    document.addEventListener('focusin', onFocusIn)
    document.addEventListener('focusout', onFocusOut)
    return () => {
      document.removeEventListener('focusin', onFocusIn)
      document.removeEventListener('focusout', onFocusOut)
    }
  }, [enabled, field, stop])

  useEffect(() => {
    const viewport = window.visualViewport
    if (!enabled || !viewport) return
    const update = () => setInset(keyboardInset())
    update()
    viewport.addEventListener('resize', update)
    viewport.addEventListener('scroll', update)
    return () => {
      viewport.removeEventListener('resize', update)
      viewport.removeEventListener('scroll', update)
    }
  }, [enabled])

  useEffect(() => () => recognizer.current?.abort(), [])

  if (!enabled || !field || !status) return null

  const start = () => {
    const Recognizer = speechRecognizerClass()
    if (!Recognizer) return
    const target = field
    const session = new Recognizer()
    session.lang = 'vi-VN'
    session.continuous = false
    session.interimResults = false
    session.onresult = (event) => {
      for (let i = event.resultIndex; i < event.results.length; i++) {
        if (event.results[i].isFinal && target.isConnected) insertDictatedText(target, event.results[i][0].transcript)
      }
    }
    session.onerror = (event) => {
      wanted.current = false
      if (event.error === 'not-allowed' || event.error === 'service-not-allowed') setStatus('denied')
      else if (event.error === 'audio-capture') setStatus('no-microphone')
      else if (event.error === 'network') void message.error('Không kết nối được dịch vụ nhận giọng nói của trình duyệt. Kiểm tra mạng Internet.')
      else if (event.error === 'language-not-supported') void message.error('Trình duyệt này chưa nhận tiếng Việt.')
    }
    session.onend = () => {
      // Hết một câu: nghe tiếp cho tới khi bấm dừng, rời ô, hoặc không nghe thấy gì.
      if (wanted.current && target.isConnected && document.activeElement === target) {
        try {
          session.start()
          return
        } catch {
          // Không nghe tiếp được: dừng.
        }
      }
      wanted.current = false
      setListening(false)
    }
    recognizer.current = session
    wanted.current = true
    try {
      session.start()
      setListening(true)
    } catch {
      wanted.current = false
    }
  }

  const reason = status === 'ready' ? null : DICTATION_REASONS[status]
  const label = reason
    ? `Nhập bằng giọng nói không dùng được: ${reason}`
    : listening
      ? 'Dừng nhập bằng giọng nói'
      : 'Nhập bằng giọng nói (tiếng Việt)'
  return (
    <div
      // Giữ con trỏ ở ô đang nhập khi bấm nút.
      onPointerDown={(event) => event.preventDefault()}
      onMouseDown={(event) => event.preventDefault()}
      data-dictation-button=""
      style={{ position: 'fixed', right: 16, bottom: 16 + inset, zIndex: 1200 }}
    >
      <Tooltip title={reason ?? (listening ? 'Đang nghe… bấm để dừng' : 'Bấm rồi đọc tiếng Việt vào ô đang nhập')} placement="left">
        <Button
          type="primary"
          danger={listening}
          shape="circle"
          size="large"
          disabled={!!reason}
          aria-label={label}
          aria-pressed={listening}
          icon={reason ? <AudioMutedOutlined /> : <AudioOutlined />}
          style={{ width: 52, height: 52, boxShadow: '0 4px 12px rgba(0,0,0,0.25)' }}
          onClick={() => (listening ? stop() : start())}
        />
      </Tooltip>
    </div>
  )
}
