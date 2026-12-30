import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Form, Modal, Popconfirm, Select, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { emrApi, emrKeys, useEmrCatalog, useEmrPlaces, type EmrTemplatePlace } from '../../api/emr'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'

interface PlaceValues {
  documentTypeId: string
  folderId: string
}

/**
 * Quyết định 196: mỗi mẫu phiếu chọn một loại tài liệu và một thư mục trên cây bệnh án ngoại trú của HIS; PDF đã ký vào đúng chỗ đó.
 * Mẫu chưa chọn thì phiếu chưa đẩy lên HIS được.
 */
export function EmrPlacesPage() {
  const places = useEmrPlaces()
  const [editing, setEditing] = useState<EmrTemplatePlace | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const clear = useMutation({
    mutationFn: (row: EmrTemplatePlace) => emrApi.clearPlace(row.kind, row.templateCode),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: emrKeys.places })
      message.success('Đã bỏ nơi lưu trên HIS.')
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  const missing = places.data?.filter((row) => row.isActive && !row.place).length ?? 0

  const columns: TableColumnsType<EmrTemplatePlace> = [
    {
      title: 'Mẫu phiếu',
      key: 'template',
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <span>
            <Typography.Text strong>{row.templateCode}</Typography.Text> – {row.templateName}
          </span>
          {!row.isActive && <Tag>Ngừng sử dụng</Tag>}
        </Space>
      ),
    },
    {
      title: 'Loại tài liệu trên HIS',
      key: 'documentType',
      width: 260,
      render: (_, row) =>
        row.place ? `${row.place.documentTypeCode} – ${row.place.documentTypeName}` : <Tag color="orange">Chưa chọn</Tag>,
    },
    { title: 'Thư mục trên HIS', key: 'folder', width: 240, render: (_, row) => row.place?.folderName ?? '—' },
    { title: 'Cập nhật', key: 'updated', width: 150, render: (_, row) => (row.place ? formatDateTime(row.place.updatedAtUtc) : '—') },
    {
      title: '',
      key: 'actions',
      width: 180,
      render: (_, row) => (
        <Flex gap={8}>
          <Button size="small" aria-label={`Chọn nơi lưu của mẫu ${row.templateCode}`} onClick={() => setEditing(row)}>
            {row.place ? 'Đổi' : 'Chọn nơi lưu'}
          </Button>
          {row.place && (
            <Popconfirm
              title={`Bỏ nơi lưu của mẫu ${row.templateCode}?`}
              description="Phiếu của mẫu này không đẩy lên HIS được cho tới khi chọn lại."
              okText="Bỏ"
              cancelText="Không"
              onConfirm={() => clear.mutate(row)}
            >
              <Button size="small" danger aria-label={`Bỏ nơi lưu của mẫu ${row.templateCode}`}>
                Bỏ
              </Button>
            </Popconfirm>
          )}
        </Flex>
      ),
    },
  ]

  return (
    <>
      <PageHeader title="Nơi lưu trên HIS" />
      <Card>
        <Typography.Paragraph type="secondary">
          Chọn loại tài liệu và thư mục trên cây bệnh án ngoại trú của HIS cho từng mẫu phiếu. Danh sách loại tài liệu, thư mục đọc từ HIS.
          Phiếu đã lên HIS rồi không bị chuyển chỗ khi đổi nơi lưu.
        </Typography.Paragraph>
        {places.isError && <Alert type="error" showIcon title={errorMessage(places.error)} style={{ marginBottom: 16 }} />}
        {missing > 0 && (
          <Alert
            type="warning"
            showIcon
            title={`${missing} mẫu đang dùng chưa chọn nơi lưu: phiếu của các mẫu này chưa đẩy lên HIS được.`}
            style={{ marginBottom: 16 }}
          />
        )}
        <Table<EmrTemplatePlace>
          rowKey={(row) => `${row.kind}:${row.templateCode}`}
          columns={columns}
          dataSource={places.data}
          loading={places.isPending}
          pagination={false}
          scroll={{ x: 1000 }}
        />
      </Card>
      {editing && <PlaceModal row={editing} onClose={() => setEditing(null)} />}
    </>
  )
}

function PlaceModal({ row, onClose }: { row: EmrTemplatePlace; onClose: () => void }) {
  const [form] = Form.useForm<PlaceValues>()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const catalog = useEmrCatalog()
  const save = useMutation({
    mutationFn: (values: PlaceValues) => emrApi.setPlace({ kind: row.kind, templateCode: row.templateCode, ...values }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: emrKeys.places })
      message.success(`Đã lưu nơi lưu của mẫu ${row.templateCode}.`)
      onClose()
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  return (
    <Modal
      open
      title={`Nơi lưu trên HIS: ${row.templateCode}`}
      okText="Lưu"
      cancelText="Hủy"
      onOk={() => form.submit()}
      onCancel={onClose}
      confirmLoading={save.isPending}
      okButtonProps={{ disabled: !catalog.data }}
    >
      <Typography.Paragraph>{row.templateName}</Typography.Paragraph>
      {catalog.isError && (
        <Alert
          type="error"
          showIcon
          title={errorMessage(catalog.error)}
          action={
            <Button size="small" onClick={() => void catalog.refetch()}>
              Thử lại
            </Button>
          }
          style={{ marginBottom: 16 }}
        />
      )}
      {catalog.data && (
        <Form<PlaceValues>
          form={form}
          layout="vertical"
          onFinish={(values) => save.mutate(values)}
          // Loại tài liệu, thư mục đã chọn mà HIS không còn thì để trống cho người dùng chọn lại.
          initialValues={{
            documentTypeId: catalog.data.documentTypes.find((d) => d.id === row.place?.documentTypeId)?.id,
            folderId: catalog.data.folders.find((f) => f.id === row.place?.folderId)?.id,
          }}
        >
          <Form.Item label="Loại tài liệu" name="documentTypeId" rules={[{ required: true, message: 'Vui lòng chọn loại tài liệu.' }]}>
            <Select
              showSearch
              optionFilterProp="label"
              placeholder="Chọn loại tài liệu"
              options={catalog.data.documentTypes.map((d) => ({ value: d.id, label: `${d.code} – ${d.name}` }))}
            />
          </Form.Item>
          <Form.Item label="Thư mục" name="folderId" rules={[{ required: true, message: 'Vui lòng chọn thư mục.' }]}>
            <Select
              showSearch
              optionFilterProp="label"
              placeholder="Chọn thư mục"
              options={catalog.data.folders.map((f) => ({ value: f.id, label: f.groupName ? `${f.name} (${f.groupName})` : f.name }))}
            />
          </Form.Item>
        </Form>
      )}
    </Modal>
  )
}
