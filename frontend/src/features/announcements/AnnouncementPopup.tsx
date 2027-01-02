import { CloseOutlined } from '@ant-design/icons'
import { useQueryClient } from '@tanstack/react-query'
import { Button, Flex, Modal, Typography } from 'antd'
import { useState } from 'react'
import { announcementKeys, announcementsApi, useActiveAnnouncements, type ActiveAnnouncement } from '../../api/announcements'
import { useAuth } from '../../auth/authContext'
import { STAFF_ACCESS } from '../../auth/permissions'
import { AnnouncementBody, AnnouncementHeader } from './AnnouncementView'
import { useQuietMoment } from './quietMoment'

/**
 * Hộp thông báo toàn hệ thống (quyết định 144) trên các trang có menu: hiện từng thông báo chưa đọc. "Đã hiểu" thì không hiện lại; "Để
 * sau" thì hiện lại lần mở phần mềm sau. Kiosk, màn hình treo, trang ký của người bệnh không có khung này nên không hiện.
 */
export function AnnouncementPopup() {
  const { user, hasPermission } = useAuth()
  const queryClient = useQueryClient()
  const { data } = useActiveAnnouncements(user?.id, hasPermission(STAFF_ACCESS))
  /** Đã bấm "Để sau" hoặc "Đã hiểu" trong lần mở này; đăng lại thì có thời điểm đăng mới nên hiện lại. */
  const [closed, setClosed] = useState<string[]>([])
  const keyOf = (a: ActiveAnnouncement) => `${a.id} ${a.publishedAtUtc}`
  const waiting = (data ?? []).filter((a) => !closed.includes(keyOf(a)))
  const current = waiting[0]
  const open = useQuietMoment(current !== undefined)

  if (!current) return null

  const close = () => setClosed((keys) => [...keys, keyOf(current)])
  const acknowledge = () => {
    close()
    // Ghi nhận chạy nền: mất mạng thì lần sau thông báo hiện lại, không chặn người dùng.
    announcementsApi.read(current.id).then(
      () =>
        queryClient.setQueryData<ActiveAnnouncement[]>(announcementKeys.active(user?.id), (items) => items?.filter((a) => a.id !== current.id)),
      () => undefined,
    )
  }

  return (
    <Modal
      open={open}
      centered
      width={620}
      onCancel={close}
      mask={{ closable: false }}
      title={<AnnouncementHeader content={current} />}
      closeIcon={<CloseOutlined style={{ color: '#fff', fontSize: 16 }} />}
      styles={{
        container: { padding: 0, overflow: 'hidden' },
        header: { margin: 0, padding: 0 },
        body: { padding: '16px 20px', maxHeight: 'min(60vh, 560px)', overflowY: 'auto' },
        footer: { margin: 0, padding: '12px 20px', borderTop: '1px solid #f0f0f0' },
      }}
      footer={
        <Flex justify="space-between" align="center" gap={8} wrap>
          <Typography.Text type="secondary">{waiting.length > 1 ? `Còn ${waiting.length - 1} thông báo nữa` : ''}</Typography.Text>
          <Flex gap={8} style={{ marginInlineStart: 'auto' }}>
            <Button onClick={close}>Để sau</Button>
            <Button type="primary" onClick={acknowledge}>
              Đã hiểu
            </Button>
          </Flex>
        </Flex>
      }
    >
      <AnnouncementBody key={current.id} blocks={current.blocks} />
    </Modal>
  )
}
