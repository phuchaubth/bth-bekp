import { AlertOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Form, Input, Radio } from 'antd'
import { useRef, useState } from 'react'
import { chatApi, chatKeys, EMERGENCY_PLACE_MAX, type ChatEmergencyTeam } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { newClientId } from './chatHelpers'

/** Gọi nhóm cấp cứu (quyết định 152): chọn nhóm, ghi nơi cần hỗ trợ, bấm hai bước để không gọi nhầm. */
export function EmergencyCall({ teams, onCalled }: { teams: ChatEmergencyTeam[]; onCalled: (id: string, name: string) => void }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [chosen, setChosen] = useState<string | null>(teams.length === 1 ? teams[0].id : null)
  const [place, setPlace] = useState('')
  const [confirming, setConfirming] = useState(false)
  // Một lần gọi một mã: mất mạng bấm lại thì máy chủ không gọi hai lần.
  const clientId = useRef(newClientId())
  const team = teams.find((t) => t.id === chosen)
  const call = useMutation({
    mutationFn: (t: ChatEmergencyTeam) => chatApi.callEmergency(t.id, { clientId: clientId.current, place: place.trim() }),
    onSuccess: ({ id }, t) => {
      void queryClient.invalidateQueries({ queryKey: chatKeys.conversations })
      onCalled(id, t.name)
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const cancel = () => {
    // Có thể sửa nơi cần hỗ trợ rồi gọi lại: đó là lần gọi khác.
    clientId.current = newClientId()
    setConfirming(false)
  }
  return (
    <Flex vertical gap={12} style={{ padding: 16, overflowY: 'auto' }}>
      <Alert type="warning" showIcon title="Vẫn gọi điện thoại, báo động theo quy trình của bệnh viện. Tin nhắn chỉ báo thêm, máy tắt hoặc mất mạng thì không nhận được." />
      <Form layout="vertical">
        <Form.Item label="Nhóm cần gọi">
          <Radio.Group value={chosen} disabled={confirming} onChange={(e) => setChosen(e.target.value as string)}>
            <Flex vertical gap={8}>
              {teams.map((t) => (
                <Radio key={t.id} value={t.id}>
                  {t.name} ({t.memberCount} người)
                </Radio>
              ))}
            </Flex>
          </Radio.Group>
        </Form.Item>
        <Form.Item label="Nơi cần hỗ trợ" htmlFor="chat-emergency-place" extra="Khoa, phòng, giường. Không ghi tên người bệnh.">
          <Input id="chat-emergency-place" value={place} maxLength={EMERGENCY_PLACE_MAX} disabled={confirming} onChange={(e) => setPlace(e.target.value)} />
        </Form.Item>
      </Form>
      {confirming && team ? (
        <Alert
          type="error"
          title={`Gọi ${team.name} đến ${place.trim()}?`}
          description={
            <Flex gap={8}>
              <Button danger type="primary" icon={<AlertOutlined />} loading={call.isPending} onClick={() => call.mutate(team)}>
                Gọi ngay
              </Button>
              <Button disabled={call.isPending} onClick={cancel}>
                Không gọi
              </Button>
            </Flex>
          }
        />
      ) : (
        <Button danger type="primary" size="large" icon={<AlertOutlined />} disabled={!team || !place.trim()} onClick={() => setConfirming(true)}>
          Gọi nhóm cấp cứu
        </Button>
      )}
    </Flex>
  )
}
