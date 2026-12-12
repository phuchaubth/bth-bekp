import { BellOutlined, DeleteOutlined, SendOutlined } from '@ant-design/icons'
import { useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Checkbox, Space, Spin, Tag, Typography } from 'antd'
import { useCallback, useEffect, useState } from 'react'
import { ApiError } from '../../api/http'
import {
  PUSH_TOPICS,
  currentSubscription,
  disablePush,
  enablePush,
  isIos,
  isStandalone,
  pushApi,
  pushKeys,
  pushSupported,
  usePushStatus,
  type PushTopic,
} from '../../api/push'
import { BORDER } from '../../app/theme'
import { formatDateTime } from '../../utils/format'

const ALL_TOPICS = PUSH_TOPICS.map((t) => t.value)

/** Kết quả nguy cấp luôn có trong danh sách loại đã chọn. */
function withCritical(topics: PushTopic[]): PushTopic[] {
  return ALL_TOPICS.filter((t) => t === 'critical' || topics.includes(t))
}

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Không bật được thông báo. Thử lại sau.'
}

/**
 * Thông báo trên điện thoại (quyết định 98): bật trên máy đang dùng, chọn loại thông báo (kết quả nguy cấp luôn nhận), gửi thử, tắt;
 * danh sách các máy đã bật của tài khoản. Trên iPhone phải cài phần mềm lên màn hình chính rồi mở từ biểu tượng mới bật được.
 */
export function PushSettings() {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const status = usePushStatus()
  const [endpoint, setEndpoint] = useState<string | null | undefined>(undefined)
  const [chosen, setChosen] = useState<PushTopic[]>(ALL_TOPICS)
  const [busy, setBusy] = useState<'enable' | 'disable' | 'test' | 'topics' | null>(null)
  const [denied, setDenied] = useState(() => pushSupported() && Notification.permission === 'denied')

  useEffect(() => {
    let active = true
    currentSubscription()
      .then((s) => active && setEndpoint(s?.endpoint ?? null))
      .catch(() => active && setEndpoint(null))
    return () => {
      active = false
    }
  }, [])

  const devices = status.data?.devices ?? []
  const thisDevice = endpoint ? devices.find((d) => d.endpoint === endpoint) : undefined
  const topics = thisDevice ? withCritical(thisDevice.topics) : chosen
  const refresh = useCallback(() => queryClient.invalidateQueries({ queryKey: pushKeys.status }), [queryClient])

  if (status.isPending) return <Spin />
  if (status.isError) return <Alert type="error" showIcon title="Không tải được cài đặt thông báo." />
  if (!status.data.enabled || !status.data.publicKey) {
    return (
      <Alert
        type="info"
        showIcon
        title="Máy chủ chưa bật thông báo đẩy"
        description="Quản trị hệ thống cần tạo khóa thông báo và cho máy chủ ra Internet (tài liệu triển khai, mục 5.46)."
      />
    )
  }
  const publicKey = status.data.publicKey

  const enable = async () => {
    setBusy('enable')
    try {
      const result = await enablePush(publicKey, withCritical(chosen))
      if (result.ok) {
        setEndpoint(result.device.endpoint)
        message.success('Đã bật thông báo trên máy này. Bấm "Gửi thử" để nghe chuông.')
        await refresh()
      } else if (result.reason === 'denied') {
        setDenied(true)
      } else if (result.reason === 'dismissed') {
        message.info('Chưa cho phép thông báo. Bấm "Bật thông báo" và chọn Cho phép.')
      }
    } catch (error) {
      message.error(errorText(error))
    } finally {
      setBusy(null)
    }
  }

  const disable = async () => {
    setBusy('disable')
    try {
      await disablePush()
      setEndpoint(null)
      message.success('Đã tắt thông báo trên máy này.')
      await refresh()
    } catch (error) {
      message.error(errorText(error))
    } finally {
      setBusy(null)
    }
  }

  const changeTopics = async (values: PushTopic[]) => {
    const next = withCritical(values)
    if (!thisDevice) {
      setChosen(next)
      return
    }
    setBusy('topics')
    try {
      await pushApi.topics(thisDevice.endpoint, next)
      await refresh()
    } catch (error) {
      message.error(errorText(error))
    } finally {
      setBusy(null)
    }
  }

  const test = async () => {
    if (!thisDevice) return
    setBusy('test')
    try {
      const result = await pushApi.test(thisDevice.endpoint)
      if (result.status === 'sent') {
        message.success('Đã gửi. Điện thoại sẽ kêu chuông trong ít giây.')
      } else if (result.status === 'gone') {
        setEndpoint(null)
        message.warning('Điện thoại này không còn nhận thông báo. Bấm "Bật thông báo" lại.')
        await refresh()
      } else {
        message.error('Chưa gửi được: máy chủ chưa ra được Internet hoặc dịch vụ thông báo đang bận. Báo quản trị hệ thống.')
      }
    } catch (error) {
      message.error(errorText(error))
    } finally {
      setBusy(null)
    }
  }

  const removeOther = async (other: string) => {
    try {
      await pushApi.remove(other)
      await refresh()
    } catch (error) {
      message.error(errorText(error))
    }
  }

  const iosNotInstalled = isIos() && !isStandalone()
  const supported = pushSupported()

  return (
    <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
      {!supported &&
        (iosNotInstalled ? (
          <Alert
            type="warning"
            showIcon
            title="iPhone, iPad: cài phần mềm lên màn hình chính trước"
            description="Mở bằng Safari, bấm nút Chia sẻ, chọn Thêm vào MH chính. Mở phần mềm từ biểu tượng mới trên màn hình chính, vào lại Tài khoản của tôi để bật thông báo (cần iOS 16.4 trở lên)."
          />
        ) : (
          <Alert type="warning" showIcon title="Trình duyệt này không nhận được thông báo. Dùng Chrome, Edge, Safari hoặc Firefox bản mới." />
        ))}
      {supported && denied && (
        <Alert
          type="warning"
          showIcon
          title="Trình duyệt đang chặn thông báo của phần mềm"
          description="Mở cài đặt trang (biểu tượng ổ khóa cạnh địa chỉ) hoặc Cài đặt điện thoại → Thông báo, cho phép thông báo của phần mềm rồi bấm Bật thông báo."
        />
      )}

      <div>
        <Typography.Text strong>Loại thông báo nhận trên máy này</Typography.Text>
        <Checkbox.Group
          style={{ display: 'flex', flexDirection: 'column', gap: 8, marginTop: 8 }}
          value={topics}
          disabled={busy !== null}
          onChange={(values) => void changeTopics(values as PushTopic[])}
        >
          {PUSH_TOPICS.map((topic) => (
            <Checkbox key={topic.value} value={topic.value} disabled={topic.value === 'critical'}>
              {topic.label}
              <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
                {topic.hint}
              </Typography.Text>
            </Checkbox>
          ))}
        </Checkbox.Group>
      </div>

      {supported && (
        <Space wrap>
          {thisDevice ? (
            <>
              <Tag color="green" icon={<BellOutlined />}>
                Đang bật trên máy này
              </Tag>
              <Button icon={<SendOutlined />} loading={busy === 'test'} disabled={busy !== null} onClick={() => void test()}>
                Gửi thử
              </Button>
              <Button danger loading={busy === 'disable'} disabled={busy !== null} onClick={() => void disable()}>
                Tắt trên máy này
              </Button>
            </>
          ) : (
            <Button
              type="primary"
              icon={<BellOutlined />}
              loading={busy === 'enable'}
              disabled={busy !== null || endpoint === undefined}
              onClick={() => void enable()}
            >
              Bật thông báo trên máy này
            </Button>
          )}
        </Space>
      )}

      <Typography.Paragraph type="secondary" style={{ marginBottom: 0, fontSize: 13 }}>
        Thông báo kêu chuông và rung theo âm thanh thông báo của điện thoại: tắt chế độ im lặng, Không làm phiền để nghe được. Kết quả
        nguy cấp rung dài và nằm lại trên màn hình đến khi bấm. Đang mở phần mềm thì phần mềm cũng kêu chuông. Thông báo không có tên, mã
        người bệnh.
      </Typography.Paragraph>

      {devices.length > 0 && (
        <div>
          <Typography.Text strong>Các máy đã bật ({devices.length})</Typography.Text>
          {devices.map((device) => (
            <div
              key={device.endpoint}
              style={{ display: 'flex', alignItems: 'center', gap: 8, padding: '8px 0', borderBottom: `1px solid ${BORDER}` }}
            >
              <div style={{ flex: 1, minWidth: 0 }}>
                <div>{device.deviceName}</div>
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  Bật lúc {formatDateTime(device.updatedAtUtc)}
                </Typography.Text>
              </div>
              {device.endpoint === endpoint ? (
                <Tag>Máy này</Tag>
              ) : (
                <Button
                  size="small"
                  type="text"
                  danger
                  icon={<DeleteOutlined />}
                  aria-label={`Gỡ ${device.deviceName}`}
                  onClick={() => void removeOther(device.endpoint)}
                />
              )}
            </div>
          ))}
        </div>
      )}
    </Space>
  )
}
