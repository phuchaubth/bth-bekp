import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Form, Modal, Popconfirm, Select, Space, Table, Tag, TreeSelect, Typography, type TableColumnsType } from 'antd'
import { useMemo, useState } from 'react'
import { Link } from 'react-router'
import {
  buildEmrFolderTree,
  emrApi,
  emrFolderLabel,
  emrKeys,
  useEmrCatalog,
  useTemplateEmrMappings,
  type SetTemplateEmrMappingInput,
  type TemplateEmrMapping,
} from '../../api/emr'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'

/** Đường dẫn trang chọn nơi lưu PDF trong EMR theo mẫu phiếu (quyết định 101). */
export const EMR_MAPPINGS_PATH = '/mau-phieu/luu-tru-emr'

/**
 * Quyết định 101: mỗi mẫu phiếu chọn một loại tài liệu và một nút cây thư mục EMR (hồ sơ ngoại trú) của HIS. PDF phiếu đã ký
 * được gửi vào đúng chỗ đó; mẫu chưa chọn thì phiếu chưa gửi được vào EMR.
 */
export function EmrMappingsPage() {
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.TemplatesManage)
  const { data, isPending, isError, error } = useTemplateEmrMappings()
  const [editing, setEditing] = useState<TemplateEmrMapping | null>(null)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const clear = useMutation({
    mutationFn: (templateId: string) => emrApi.clear(templateId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: emrKeys.mappings() })
      message.success('Đã bỏ nơi lưu EMR của mẫu phiếu.')
    },
    onError: (e) => message.error(errorMessage(e)),
  })
  const missing = data?.filter((m) => m.templateIsActive && !m.target).length ?? 0

  const columns: TableColumnsType<TemplateEmrMapping> = [
    {
      title: 'Mẫu phiếu',
      key: 'template',
      render: (_, m) => (
        <Space orientation="vertical" size={0}>
          <Link to={`/mau-phieu/${m.templateId}`}>
            <Typography.Text strong>{m.templateCode}</Typography.Text> – {m.templateName}
          </Link>
          {!m.templateIsActive && <Tag>Ngừng sử dụng</Tag>}
        </Space>
      ),
    },
    {
      title: 'Loại tài liệu EMR',
      key: 'documentType',
      width: 240,
      render: (_, m) =>
        m.target ? (
          <>
            <Typography.Text strong>{m.target.documentTypeCode}</Typography.Text> – {m.target.documentTypeName}
          </>
        ) : (
          <Tag color="orange">Chưa chọn</Tag>
        ),
    },
    {
      title: 'Nút cây EMR',
      key: 'folder',
      width: 240,
      render: (_, m) => (m.target ? emrFolderLabel({ name: m.target.folderName, groupName: m.target.folderGroupName }) : '—'),
    },
    {
      title: 'Cập nhật',
      key: 'updated',
      width: 150,
      render: (_, m) => (m.target ? formatDateTime(m.target.updatedAtUtc) : '—'),
    },
    ...(canManage
      ? [
          {
            title: '',
            key: 'actions',
            width: 190,
            render: (_: unknown, m: TemplateEmrMapping) => (
              <Space>
                <Button size="small" onClick={() => setEditing(m)}>
                  {m.target ? 'Đổi' : 'Chọn nơi lưu'}
                </Button>
                {m.target && (
                  <Popconfirm
                    title={`Bỏ nơi lưu EMR của mẫu ${m.templateCode}?`}
                    description="Phiếu của mẫu này sẽ không gửi được vào EMR cho tới khi chọn lại."
                    okText="Bỏ"
                    cancelText="Không"
                    onConfirm={() => clear.mutate(m.templateId)}
                  >
                    <Button size="small" danger>
                      Bỏ
                    </Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]
      : []),
  ]

  return (
    <>
      <PageHeader title="Lưu trữ EMR theo mẫu phiếu" />
      <Card>
        <Typography.Paragraph type="secondary">
          Chọn loại tài liệu và nút cây thư mục EMR (hồ sơ ngoại trú) của HIS cho từng mẫu phiếu. PDF phiếu đã ký được gửi vào đúng
          chỗ đã chọn; mẫu chưa chọn thì phiếu chưa gửi được vào EMR.
        </Typography.Paragraph>
        {isError && <Alert type="error" showIcon title={errorMessage(error)} style={{ marginBottom: 16 }} />}
        {missing > 0 && (
          <Alert type="warning" showIcon title={`${missing} mẫu đang dùng chưa chọn nơi lưu EMR.`} style={{ marginBottom: 16 }} />
        )}
        <Table<TemplateEmrMapping>
          rowKey="templateId"
          columns={columns}
          dataSource={data}
          loading={isPending}
          pagination={false}
          scroll={{ x: 900 }}
          locale={{ emptyText: 'Chưa có mẫu phiếu.' }}
        />
      </Card>
      {editing && <EmrTargetModal mapping={editing} onClose={() => setEditing(null)} />}
    </>
  )
}

function EmrTargetModal({ mapping, onClose }: { mapping: TemplateEmrMapping; onClose: () => void }) {
  const [form] = Form.useForm<SetTemplateEmrMappingInput>()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const catalog = useEmrCatalog(true)
  const tree = useMemo(() => buildEmrFolderTree(catalog.data?.folders ?? []), [catalog.data])
  const save = useMutation({
    mutationFn: (input: SetTemplateEmrMappingInput) => emrApi.set(mapping.templateId, input),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: emrKeys.mappings() })
      message.success(`Đã lưu nơi lưu EMR của mẫu ${mapping.templateCode}.`)
      onClose()
    },
    onError: (e) => message.error(errorMessage(e)),
  })

  return (
    <Modal
      open
      title={`Nơi lưu EMR: ${mapping.templateCode} – ${mapping.templateName}`}
      okText="Lưu"
      cancelText="Hủy"
      onOk={() => form.submit()}
      onCancel={onClose}
      confirmLoading={save.isPending}
      okButtonProps={{ disabled: !catalog.data }}
    >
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
      <Form<SetTemplateEmrMappingInput>
        form={form}
        layout="vertical"
        onFinish={(values) => save.mutate(values)}
        initialValues={mapping.target ? { documentTypeId: mapping.target.documentTypeId, folderId: mapping.target.folderId } : undefined}
      >
        <Form.Item label="Loại tài liệu EMR" name="documentTypeId" rules={[{ required: true, message: 'Vui lòng chọn loại tài liệu.' }]}>
          <Select
            showSearch
            loading={catalog.isPending}
            optionFilterProp="label"
            placeholder="Chọn loại tài liệu"
            options={catalog.data?.documentTypes.map((t) => ({ value: t.id, label: `${t.code} – ${t.name}` }))}
          />
        </Form.Item>
        <Form.Item
          label="Nút cây thư mục EMR"
          name="folderId"
          rules={[{ required: true, message: 'Vui lòng chọn nút cây.' }]}
          extra="Cây thư mục hồ sơ ngoại trú của HIS."
        >
          <TreeSelect
            showSearch
            treeNodeFilterProp="title"
            treeDefaultExpandAll
            loading={catalog.isPending}
            placeholder="Chọn nút cây"
            treeData={tree}
          />
        </Form.Item>
      </Form>
    </Modal>
  )
}
