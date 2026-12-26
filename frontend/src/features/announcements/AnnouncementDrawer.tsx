import { SmileOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App, Button, Checkbox, Col, DatePicker, Drawer, Flex, Form, Input, Popconfirm, Popover, Radio, Row, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  announcementKeys,
  announcementsApi,
  type Announcement,
  type AnnouncementBlock,
  type AnnouncementContent,
  type AnnouncementKind,
  type AnnouncementTheme,
} from '../../api/announcements'
import { ApiError } from '../../api/http'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { AnnouncementEditor } from './AnnouncementEditor'
import { THEMES } from './announcementStyles'
import { AnnouncementBody, AnnouncementHeader } from './AnnouncementView'
import { EmojiPicker } from './EmojiPicker'

/** Thông báo mới hiện trong bấy nhiêu ngày nếu người soạn không đổi. */
const DEFAULT_DAYS = 7

export interface DrawerStart {
  /** Thông báo đã lưu (sửa); không có thì là thông báo mới. */
  existing?: Announcement
  kind: AnnouncementKind
  content: AnnouncementContent
  releaseThrough: number | null
}

interface Values {
  title: string
  range: [Dayjs, Dayjs]
}

/** Soạn hoặc sửa một thông báo, xem trước đúng như người dùng sẽ thấy. */
export function AnnouncementDrawer({ start, onClose }: { start: DrawerStart; onClose: () => void }) {
  const { existing } = start
  const [form] = Form.useForm<Values>()
  const title = Form.useWatch('title', form) ?? start.content.title
  const [icon, setIcon] = useState(start.content.icon)
  const [theme, setTheme] = useState<AnnouncementTheme>(start.content.theme)
  const [blocks, setBlocks] = useState<AnnouncementBlock[]>(start.content.blocks)
  const [showAgain, setShowAgain] = useState(false)
  const [picking, setPicking] = useState(false)
  const [contentError, setContentError] = useState<string | null>(null)
  /** Bản nháp đã lưu trong lần mở này: đăng bị lỗi rồi bấm lại thì sửa bản đó, không tạo thêm bản nữa. */
  const [savedId, setSavedId] = useState(existing?.id)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const published = Boolean(existing?.publishedAtUtc)

  const save = useMutation({
    mutationFn: async ({ values, publish }: { values: Values; publish: boolean }) => {
      const input = {
        kind: start.kind,
        title: values.title,
        icon,
        theme,
        blocks,
        startsAtUtc: values.range[0].toISOString(),
        endsAtUtc: values.range[1].toISOString(),
        releaseThrough: start.releaseThrough,
        showAgain,
      }
      const saved = await (savedId ? announcementsApi.update(savedId, input) : announcementsApi.create(input))
      setSavedId(saved.id)
      if (publish) await announcementsApi.publish(saved.id)
    },
    onSuccess: (_, { publish }) => {
      message.success(publish ? 'Đã đăng. Nhân viên đang mở phần mềm sẽ thấy trong khoảng 2 phút.' : 'Đã lưu.')
      onClose()
    },
    onError: (e) => {
      const errors = e instanceof ApiError ? e.fieldErrors : undefined
      if (errors?.title) form.setFields([{ name: 'title', errors: errors.title }])
      const range = errors?.endsAtUtc ?? errors?.startsAtUtc
      if (range) form.setFields([{ name: 'range', errors: range }])
      if (errors?.blocks) setContentError(errors.blocks.join(' '))
      message.error(errorMessageWithDetails(e))
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: announcementKeys.all }),
  })

  const submit = async (publish: boolean) => {
    const empty = blocks.length === 0
    setContentError(empty ? 'Nhập nội dung thông báo.' : null)
    const values = await form.validateFields().catch(() => null)
    if (values && !empty) save.mutate({ values, publish })
  }

  return (
    <Drawer
      open
      onClose={onClose}
      mask={{ closable: false }}
      size="min(1120px, 100vw)"
      title={existing ? 'Sửa thông báo' : start.kind === 'Update' ? 'Thông báo cập nhật phần mềm' : 'Soạn thông báo'}
      footer={
        <Flex justify="end" gap={8} wrap>
          <Button onClick={onClose}>Đóng</Button>
          <Button type={published ? 'primary' : 'default'} loading={save.isPending} onClick={() => void submit(false)}>
            {published ? 'Lưu thay đổi' : 'Lưu nháp'}
          </Button>
          {!published && (
            <Popconfirm
              title="Đăng thông báo này?"
              description="Mọi nhân viên đang dùng phần mềm sẽ thấy."
              okText="Đăng"
              cancelText="Xem lại"
              onConfirm={() => void submit(true)}
            >
              <Button type="primary" loading={save.isPending}>
                Lưu và đăng
              </Button>
            </Popconfirm>
          )}
        </Flex>
      }
    >
      <Row gutter={[24, 24]}>
        <Col xs={24} lg={13}>
          <Form<Values>
            form={form}
            layout="vertical"
            initialValues={{
              title: start.content.title,
              range: existing ? [dayjs(existing.startsAtUtc), dayjs(existing.endsAtUtc)] : [dayjs(), dayjs().add(DEFAULT_DAYS, 'day').endOf('day')],
            }}
          >
            <Form.Item name="title" label="Tiêu đề" rules={[{ required: true, whitespace: true, message: 'Nhập tiêu đề thông báo.' }]}>
              <Input maxLength={150} showCount placeholder="Ví dụ: Lịch trực Tết" />
            </Form.Item>
            <Flex gap="0 24px" wrap>
              <Form.Item label="Biểu tượng">
                <Flex gap={8} align="center">
                  <Popover
                    trigger="click"
                    open={picking}
                    onOpenChange={setPicking}
                    content={
                      <EmojiPicker
                        onPick={(emoji) => {
                          setIcon(emoji)
                          setPicking(false)
                        }}
                      />
                    }
                  >
                    <Button aria-label="Chọn biểu tượng ở đầu thông báo" style={{ fontSize: 20, width: 52 }}>
                      {icon ?? <SmileOutlined />}
                    </Button>
                  </Popover>
                  {icon && (
                    <Button size="small" type="link" onClick={() => setIcon(null)}>
                      Bỏ
                    </Button>
                  )}
                </Flex>
              </Form.Item>
              <Form.Item label="Màu">
                <Radio.Group value={theme} onChange={(e) => setTheme(e.target.value as AnnouncementTheme)}>
                  {(Object.keys(THEMES) as AnnouncementTheme[]).map((key) => (
                    <Radio key={key} value={key} style={{ color: THEMES[key].solid }}>
                      {THEMES[key].label}
                    </Radio>
                  ))}
                </Radio.Group>
              </Form.Item>
            </Flex>
            <Form.Item label="Nội dung" required validateStatus={contentError ? 'error' : undefined} help={contentError ?? undefined}>
              <AnnouncementEditor
                label="Nội dung thông báo"
                initial={start.content.blocks}
                onChange={(next) => {
                  setBlocks(next)
                  setContentError(null)
                }}
              />
            </Form.Item>
            <Form.Item
              name="range"
              label="Thời gian hiện"
              rules={[{ required: true, message: 'Chọn thời gian hiện thông báo.' }]}
              extra="Chỉ người chưa bấm Đã hiểu mới thấy, trong khoảng thời gian này."
            >
              <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" allowClear={false} style={{ width: '100%' }} />
            </Form.Item>
            {published && (
              <Checkbox checked={showAgain} onChange={(e) => setShowAgain(e.target.checked)}>
                Hiện lại cho cả những người đã bấm Đã hiểu ({existing?.readCount ?? 0} người)
              </Checkbox>
            )}
          </Form>
        </Col>
        <Col xs={24} lg={11}>
          <Typography.Text type="secondary">Xem trước</Typography.Text>
          <div
            role="region"
            aria-label="Xem trước"
            style={{ marginTop: 8, border: '1px solid #e5e7eb', borderRadius: 8, overflow: 'hidden', boxShadow: '0 4px 16px rgb(0 0 0 / 8%)' }}
          >
            <AnnouncementHeader content={{ title, icon, theme, blocks }} />
            <div style={{ padding: '16px 20px' }}>
              <AnnouncementBody blocks={blocks} />
            </div>
          </div>
        </Col>
      </Row>
    </Drawer>
  )
}
