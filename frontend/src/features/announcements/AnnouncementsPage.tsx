import { PlusOutlined, RocketOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Popconfirm, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { announcementKeys, announcementsApi, useAnnouncements, type Announcement } from '../../api/announcements'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage, errorMessageWithDetails } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { webVersion } from '../admin/maintenance/appVersion'
import { AnnouncementDrawer, type DrawerStart } from './AnnouncementDrawer'
import { STATUS_TAGS } from './announcementStyles'
import { composeUpdate, newNotes } from './releaseNotes'

/** Soạn, đăng, dừng thông báo hiện cho toàn hệ thống (quyết định 144). */
export function AnnouncementsPage() {
  const list = useAnnouncements()
  const [editing, setEditing] = useState<DrawerStart | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()

  const change = useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'publish' | 'stop' | 'remove' }) => announcementsApi[action](id) as Promise<unknown>,
    onSuccess: (_, { action }) => {
      message.success({ publish: 'Đã đăng thông báo.', stop: 'Đã dừng thông báo.', remove: 'Đã xóa bản nháp.' }[action])
    },
    onError: (e) => {
      message.error(errorMessageWithDetails(e))
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: announcementKeys.all }),
  })

  const items = list.data ?? []
  const announced = items.filter((a) => a.publishedAtUtc).map((a) => a.releaseThrough ?? 0)
  const announcedThrough = Math.max(0, ...announced) || null
  const notes = newNotes(announcedThrough)
  const packageNumber = webVersion().package

  const startUpdate = () =>
    setEditing({ kind: 'Update', content: composeUpdate(notes, packageNumber), releaseThrough: notes[0]?.id ?? announcedThrough })

  const columns: TableColumnsType<Announcement> = [
    {
      title: 'Thông báo',
      key: 'title',
      render: (_, a) => (
        <Flex vertical gap={2}>
          <span>
            {a.icon} {a.title}
          </span>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {a.kind === 'Update' ? 'Cập nhật phần mềm' : 'Thông báo khác'} · {a.publishedBy ? `đăng: ${a.publishedBy}` : `soạn: ${a.createdBy}`}
          </Typography.Text>
        </Flex>
      ),
    },
    { title: 'Trạng thái', key: 'status', render: (_, a) => <Tag color={STATUS_TAGS[a.status].color}>{STATUS_TAGS[a.status].label}</Tag> },
    {
      title: 'Thời gian hiện',
      key: 'time',
      render: (_, a) => `${formatDateTime(a.startsAtUtc)} – ${formatDateTime(a.endsAtUtc)}`,
    },
    { title: 'Đã đọc', key: 'reads', align: 'right', render: (_, a) => (a.publishedAtUtc ? `${a.readCount} người` : '—') },
    {
      title: '',
      key: 'actions',
      align: 'right',
      render: (_, a) => {
        const live = a.status === 'Showing' || a.status === 'Scheduled'
        return (
          <Space size={4} wrap>
            <Button size="small" onClick={() => setEditing({ existing: a, kind: a.kind, content: a, releaseThrough: a.releaseThrough })}>
              {a.publishedAtUtc ? 'Xem, sửa' : 'Sửa'}
            </Button>
            {live && (
              <Popconfirm
                title="Dừng thông báo này?"
                description="Người chưa đọc sẽ không thấy nữa."
                okText="Dừng"
                cancelText="Không"
                onConfirm={() => change.mutate({ id: a.id, action: 'stop' })}
              >
                <Button size="small" danger>
                  Dừng
                </Button>
              </Popconfirm>
            )}
            {(a.status === 'Draft' || a.status === 'Stopped') && (
              <Popconfirm
                title={a.status === 'Draft' ? 'Đăng thông báo này?' : 'Đăng lại thông báo này?'}
                description="Mọi nhân viên đang dùng phần mềm sẽ thấy."
                okText="Đăng"
                cancelText="Không"
                onConfirm={() => change.mutate({ id: a.id, action: 'publish' })}
              >
                <Button size="small" type="primary">
                  {a.status === 'Draft' ? 'Đăng' : 'Đăng lại'}
                </Button>
              </Popconfirm>
            )}
            {a.status === 'Draft' && (
              <Popconfirm title="Xóa bản nháp này?" okText="Xóa" cancelText="Không" onConfirm={() => change.mutate({ id: a.id, action: 'remove' })}>
                <Button size="small" danger type="text">
                  Xóa
                </Button>
              </Popconfirm>
            )}
          </Space>
        )
      },
    },
  ]

  return (
    <>
      <PageHeader
        title="Thông báo hệ thống"
        extra={
          <Flex gap={8} wrap>
            <Button icon={<RocketOutlined />} disabled={!list.isSuccess} onClick={startUpdate}>
              Tạo thông báo cập nhật
            </Button>
            <Button
              type="primary"
              icon={<PlusOutlined />}
              onClick={() =>
                setEditing({ kind: 'General', content: { title: '', icon: '📢', theme: 'blue', blocks: [] }, releaseThrough: null })
              }
            >
              Soạn thông báo
            </Button>
          </Flex>
        }
      />
      {list.isError ? (
        <Alert type="error" showIcon title="Không tải được danh sách thông báo." description={errorMessage(list.error)} />
      ) : (
        <Flex vertical gap={16}>
          {list.isSuccess && notes.length > 0 && (
            <Alert
              type="info"
              showIcon
              title={`Có ${notes.length} nội dung cập nhật chưa thông báo cho nhân viên${packageNumber === null ? '' : ` (đang chạy gói ${packageNumber})`}.`}
              description={notes.map((note) => note.title).join(' · ')}
            />
          )}
          <Card size="small">
            <Table
              size="small"
              rowKey="id"
              loading={list.isPending || change.isPending}
              pagination={{ pageSize: 20, hideOnSinglePage: true }}
              dataSource={items}
              columns={columns}
              scroll={{ x: 'max-content' }}
              locale={{ emptyText: 'Chưa có thông báo. Bấm "Soạn thông báo".' }}
            />
          </Card>
        </Flex>
      )}
      {editing && <AnnouncementDrawer start={editing} onClose={() => setEditing(null)} />}
    </>
  )
}
