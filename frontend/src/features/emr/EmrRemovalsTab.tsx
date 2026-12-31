import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Grid, Popconfirm, Table, Typography, type TableColumnsType } from 'antd'
import { emrApi, emrKeys, useEmrRemovals, type EmrRemoval } from '../../api/emr'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'
import { EmrFormLink, EmrPatientCell, EmrPlaceCell } from './EmrFormCells'

const causes: Record<EmrRemoval['cause'], string> = {
  Revoked: 'Phiếu đã thu hồi',
  Reopened: 'Phiếu đang mở lại',
  SignedAgain: 'Đã ký lại bản mới',
}

const small = { fontSize: 12 }

/**
 * Các file đã lên HIS mà phiếu đã thu hồi, mở lại hoặc ký lại (quyết định 206). Phần mềm không gỡ được file trên HIS: người phụ trách gỡ trên HIS
 * rồi đánh dấu ở đây.
 */
export function EmrRemovalsTab() {
  const removals = useEmrRemovals()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const phone = !Grid.useBreakpoint().md
  const mark = useMutation({
    mutationFn: (removal: EmrRemoval) => emrApi.markRemoved(removal.submissionId),
    // `void`: trả về câu báo thì phải chờ nó tắt (3 giây) danh sách mới tải lại.
    onSuccess: (_, { formNo }) => void message.success(`Đã ghi nhận: file của phiếu ${formNo} đã gỡ trên HIS.`),
    onError: (error) => void message.error(errorMessage(error)),
    // Tải lại cả khi lỗi: có thể người khác vừa đánh dấu xong.
    onSettled: () => queryClient.invalidateQueries({ queryKey: emrKeys.forms }),
  })

  // Các cột cần để tìm đúng file trên HIS đứng trước, màn hình 1366 px thấy đủ mà không phải kéo ngang.
  const columns: TableColumnsType<EmrRemoval> = [
    { title: 'Số phiếu', key: 'formNo', width: 160, render: (_, removal) => <EmrFormLink form={removal} /> },
    { title: 'Người bệnh', key: 'patient', width: 190, render: (_, removal) => <EmrPatientCell form={removal} /> },
    { title: 'Lượt tiếp nhận', dataIndex: 'encounterNo', width: 130, render: (value: string | null) => value ?? '—' },
    { title: 'Nơi lưu trên HIS', key: 'place', width: 220, render: (_, removal) => <EmrPlaceCell form={removal} /> },
    {
      title: 'Mã đối chiếu',
      dataIndex: 'attachmentId',
      width: 170,
      render: (attachmentId: string) => (
        <Typography.Text copyable style={{ ...small, wordBreak: 'break-all' }}>
          {attachmentId}
        </Typography.Text>
      ),
    },
    {
      title: 'Vì sao phải gỡ',
      key: 'cause',
      width: 220,
      render: (_, { cause, causedAtUtc, causedByName, causeNote }) => (
        <Flex vertical>
          {causes[cause]}
          <Typography.Text type="secondary" style={small}>
            {[causedAtUtc && formatDateTime(causedAtUtc), causedByName].filter(Boolean).join(' · ')}
          </Typography.Text>
          {causeNote && (
            <Typography.Text type="secondary" style={small}>
              {causeNote}
            </Typography.Text>
          )}
        </Flex>
      ),
    },
    {
      title: 'Gửi lên HIS',
      key: 'sent',
      width: 150,
      render: (_, removal) => (
        <Flex vertical>
          {formatDateTime(removal.sentAtUtc)}
          <Typography.Text type="secondary" style={small}>
            {removal.sentByName}
          </Typography.Text>
        </Flex>
      ),
    },
    {
      title: '',
      key: 'actions',
      width: 140,
      // Điện thoại không ghim: cột nút chiếm gần nửa bảng, các cột kia kéo ngang cũng không đọc trọn được.
      fixed: phone ? undefined : 'right',
      render: (_, removal) => (
        <Popconfirm
          title={`Đã gỡ file của phiếu ${removal.formNo} trên HIS?`}
          description="Chỉ bấm khi đã gỡ file này trên HIS. Phần mềm không tự gỡ được."
          okText="Đã gỡ"
          cancelText="Chưa gỡ"
          onConfirm={() => mark.mutate(removal)}
        >
          <Button size="small" loading={mark.isPending && mark.variables.submissionId === removal.submissionId}>
            Đã gỡ trên HIS
          </Button>
        </Popconfirm>
      ),
    },
  ]

  return (
    <>
      <Typography.Paragraph type="secondary">
        Các file này còn trên HIS dù phiếu đã thu hồi, mở lại hoặc ký lại: tìm file trên HIS theo mã đối chiếu và gỡ (hoặc nhờ người quản lý HIS
        gỡ), xong thì bấm “Đã gỡ trên HIS”.
      </Typography.Paragraph>
      {removals.isError && <Alert type="error" showIcon title={errorMessage(removals.error)} style={{ marginBottom: 16 }} />}
      <Table<EmrRemoval>
        rowKey="submissionId"
        size="small"
        columns={columns}
        dataSource={removals.data}
        loading={removals.isPending}
        scroll={{ x: 1380 }}
        locale={{ emptyText: 'Không có file nào cần gỡ trên HIS.' }}
        pagination={{ defaultPageSize: 50, hideOnSinglePage: true, showSizeChanger: false }}
      />
    </>
  )
}
