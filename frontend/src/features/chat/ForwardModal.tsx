import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Modal, Radio, Tabs, Typography } from 'antd'
import { useState } from 'react'
import { chatApi, chatKeys, useChatConversations, type ChatMessage, type ChatPerson } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { PeopleSearch } from './ChatPeople'
import { newClientId } from './chatHelpers'

/** Chuyển tiếp một tin sang cuộc trò chuyện có sẵn hoặc cho một nhân viên. Người nhận không thấy tin gốc của ai. */
export function ForwardModal({ conversationId, message: source, onClose }: { conversationId: string; message: ChatMessage; onClose: () => void }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const conversations = useChatConversations()
  const [clientId] = useState(newClientId)
  const [target, setTarget] = useState<string>()
  const [person, setPerson] = useState<ChatPerson>()
  const [tab, setTab] = useState('recent')
  const forward = useMutation({
    mutationFn: async () => {
      const targetId = tab === 'person' ? (await chatApi.openDirect(person!.id)).id : target!
      await chatApi.forward(conversationId, source.id, { clientId, targetId })
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: chatKeys.all })
      message.success('Đã chuyển tiếp.')
      onClose()
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  return (
    <Modal
      open
      centered
      title="Chuyển tiếp tin nhắn"
      okText="Chuyển tiếp"
      cancelText="Hủy"
      okButtonProps={{ disabled: tab === 'person' ? !person : !target }}
      confirmLoading={forward.isPending}
      onOk={() => forward.mutate()}
      onCancel={onClose}
    >
      <Typography.Paragraph className="chat-clip" type="secondary">
        {source.text ?? '[Hình ảnh]'}
      </Typography.Paragraph>
      <Tabs
        activeKey={tab}
        onChange={setTab}
        items={[
          {
            key: 'recent',
            label: 'Cuộc trò chuyện',
            children: (
              <div style={{ maxHeight: 300, overflowY: 'auto' }}>
                {conversations.isError && <Alert type="error" showIcon title={errorMessage(conversations.error)} />}
                <Radio.Group
                  vertical
                  value={target}
                  onChange={(e) => setTarget(e.target.value as string)}
                  options={(conversations.data ?? []).filter((c) => c.id !== conversationId).map((c) => ({ value: c.id, label: c.title }))}
                />
              </div>
            ),
          },
          {
            key: 'person',
            label: 'Người khác',
            children: (
              <div style={{ height: 300, display: 'flex' }}>
                <PeopleSearch onPick={setPerson} mark={(p) => (p.id === person?.id ? <strong>Đã chọn</strong> : null)} />
              </div>
            ),
          },
        ]}
      />
    </Modal>
  )
}
