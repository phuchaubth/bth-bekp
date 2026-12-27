import { SmileOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Modal, Typography } from 'antd'
import { useState } from 'react'
import type { CurrentUser } from '../../api/auth'
import { avatarsApi, avatarsKey, useAvatars } from '../../api/avatars'
import { AvatarArt } from '../../components/AvatarArt'
import { AVATAR_GROUPS } from '../../components/avatars'
import { PersonAvatar } from '../../components/PersonAvatar'
import { errorMessage } from '../../utils/formErrors'

/** Thẻ "Hình đại diện" ở trang Tài khoản (quyết định 157): chỉ chọn hình vẽ sẵn, không tải ảnh, không chụp ảnh người thật. */
export function AvatarCard({ user }: { user: CurrentUser }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const avatars = useAvatars()
  const current = avatars.data?.[user.id]
  const [open, setOpen] = useState(false)
  const save = useMutation({
    mutationFn: (code: string | null) => avatarsApi.saveMine(code),
    onSuccess: async (_, code) => {
      await queryClient.invalidateQueries({ queryKey: avatarsKey })
      message.success(code ? 'Đã đổi hình đại diện.' : 'Đã trở về chữ viết tắt.')
      setOpen(false)
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  return (
    <Flex vertical gap={12}>
      <Flex align="center" gap={16}>
        <PersonAvatar userId={user.id} name={user.fullName} size={72} />
        <Typography.Text type="secondary" style={{ flex: 1 }}>
          Chọn một hình vẽ vui để đồng nghiệp dễ nhận ra bạn. Không bắt buộc.
        </Typography.Text>
      </Flex>
      {avatars.isError && <Alert type="error" showIcon title={errorMessage(avatars.error)} />}
      <Flex gap={8} wrap>
        <Button type="primary" icon={<SmileOutlined />} onClick={() => setOpen(true)}>
          {current ? 'Đổi hình' : 'Chọn hình'}
        </Button>
        {current && (
          <Button loading={save.isPending} onClick={() => save.mutate(null)}>
            Dùng chữ viết tắt
          </Button>
        )}
      </Flex>
      <Modal open={open} title="Chọn hình đại diện" footer={null} width={560} onCancel={() => setOpen(false)}>
        <Typography.Text type="secondary">Bấm vào hình để chọn, phần mềm lưu ngay.</Typography.Text>
        {AVATAR_GROUPS.map((group) => (
          <section key={group.title} aria-label={group.title}>
            <Typography.Title level={5} style={{ margin: '16px 0 8px' }}>
              {group.title}
            </Typography.Title>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(68px, 1fr))', gap: 10 }}>
              {group.items.map((a) => (
                <button
                  key={a.code}
                  type="button"
                  title={a.label}
                  aria-label={a.label}
                  aria-pressed={current === a.code}
                  disabled={save.isPending}
                  onClick={() => save.mutate(a.code)}
                  style={{
                    padding: 0,
                    width: 68,
                    height: 68,
                    justifySelf: 'center',
                    borderRadius: '50%',
                    overflow: 'hidden',
                    cursor: 'pointer',
                    background: 'none',
                    border: `3px solid ${current === a.code ? '#0d7c74' : 'transparent'}`,
                  }}
                >
                  <AvatarArt avatar={a} />
                </button>
              ))}
            </div>
          </section>
        ))}
      </Modal>
    </Flex>
  )
}
